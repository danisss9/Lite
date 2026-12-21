using Lite.Extensions;
using Lite.Models;
using SkiaSharp;

namespace Lite.Layout;

internal static partial class BoxEngine
{
    /// <summary>
    /// Walks the tree and resolves position:absolute and position:fixed boxes.
    /// containingBox is the padding-box of the nearest positioned ancestor.
    /// viewportBox is the full viewport rect (for position:fixed).
    /// </summary>
    private static void LayoutPositioned(LayoutNode node,
        BoxDimensions containingBox,
        float viewportWidth, float viewportHeight)
    {
        var viewportBox = new BoxDimensions
        {
            ContentBox = new SKRect(0, 0, viewportWidth, viewportHeight)
        };

        foreach (var child in node.Children)
        {
            var pos = child.GetPosition();

            if (pos == PositionType.Absolute || pos == PositionType.Fixed)
            {
                // A box hoisted out of a positioned inline (§9.2.1.1) — e.g. a block made
                // absolute again after a static toggle split it out — is still contained by
                // that inline (§10.1), which sits nearer than any box above its block container.
                var cb = pos == PositionType.Fixed ? viewportBox
                    : PositionedSplitInline(child) is { } splitCb
                      && SplitInlineContainingBlock(splitCb, child) is { } splitBox ? splitBox
                    : containingBox;
                ResolveAbsoluteBox(child, cb, viewportWidth, viewportHeight);
                // Recurse using this child as the new containing block
                LayoutPositioned(child, child.Box, viewportWidth, viewportHeight);
            }
            else
            {
                // Pass down nearest positioned ancestor as containing block. For an INLINE
                // positioned box the Box field is not its geometry (ApplyInlineItem leaves inline
                // wrappers boxless — their painted geometry is their fragments), so §10.1's
                // inline containing block is computed from those fragments instead.
                // A block hoisted out of a positioned inline (§9.2.1.1) hands its descendants the
                // inline's §10.1 box, unless it is positioned in its own right
                // (abspos-in-block-in-inline-in-relpos-inline: 100px, not the 800px page).
                var nextCb = child.IsPositioned() && !child.PositionFromSplitInline ? ContainingBlockOf(child)
                    : PositionedSplitInline(child) is { } splitInline
                      && SplitInlineContainingBlock(splitInline, child) is { } splitBox ? splitBox
                    : containingBox;
                LayoutPositioned(child, nextCb, viewportWidth, viewportHeight);
            }
        }
    }

    /// <summary>Records the static position (§10.3.7 / §10.6.4) of a table's absolutely or fixed
    /// positioned children. §9.7 blockifies such a child ('table-column-group', 'table-caption',
    /// … compute to 'block'), so it takes no part in the table's structure (§17.2.1 anonymous
    /// boxes, column widths, rows); the hypothetical static box sits at the start of the table
    /// box's content area — its top, and its left edge (its right edge under 'direction: rtl',
    /// the edge <see cref="ResolveAbsoluteBox"/> anchors an rtl static position at). Without it
    /// the box fell to its containing block's corner whenever an offset was left 'auto'
    /// (top-applies-to-005: 'top: 0' with 'left: auto' landed at x 0 instead of the table's 8).
    /// Block, inline and flex containers record their own children's static positions.</summary>
    internal static void RecordTableStaticPositions(LayoutNode table, float contentX, float contentY, float contentW)
    {
        var rtl = table.GetDirection() == "rtl";
        foreach (var c in table.Children)
        {
            if (c.TagName.Length > 0 && c.TagName[0] == '#') continue;
            var pos = c.GetPosition();
            if (pos is not (PositionType.Absolute or PositionType.Fixed)) continue;
            c.StaticX = rtl ? contentX + contentW : contentX;
            c.StaticY = contentY;
        }
    }

    /// <summary>The containing block a positioned descendant sees through this box (§10.1). A
    /// block-level positioned box is its own Box. An inline positioned box contributes "the
    /// bounding box around the padding boxes of the first and the last inline boxes generated for
    /// that element": the START edge of the first line fragment's padding box and the END edge of
    /// the last one's (each under the box's own 'direction'), between the first fragment's top and
    /// the last fragment's bottom. A join edge is not an edge of the element, so a full first line
    /// must not reach past the last fragment's end (containing-block-017's corner squares sat
    /// 60px left and 209px right of the controls they have to cover).</summary>
    private static BoxDimensions ContainingBlockOf(LayoutNode node)
    {
        if (node.GetDisplay() is not DisplayType.Inline) return node.Box;
        if (node.InlineFragmentBoxes is { Count: > 0 } fragments)
        {
            var first = fragments[0].PaddingBox;
            var last = fragments[^1].PaddingBox;
            return new BoxDimensions
            {
                // ContentBox carries the PADDING-box extent with zero Padding/Border edges so
                // ResolveAbsoluteBox's cb.PaddingBox reads exactly §10.1's bounding box.
                ContentBox = node.GetDirection() == "rtl"
                    ? new SKRect(last.Left, first.Top, first.Right, last.Bottom)
                    : new SKRect(first.Left, first.Top, last.Right, last.Bottom),
            };
        }
        var rect = InlineExtent(node);
        var pad = node.GetPadding(0, 0, node.GetFontSize());
        if (rect.Width <= 0f && rect.Height <= 0f)
        {
            // An inline box whose only content is out of flow (collapsible white space around an
            // absolutely positioned child) generates no line fragment, yet it is still an inline
            // box at a point of its line (§9.2.2, §10.1): where its out-of-flow child was laid
            // down, nothing in flow coming before it. Its containing block is that point
            // (toogle-abspos-on-relpos-inline-child: 'top: -50px; left: -50px' from the empty
            // span at the div's content corner, not from the page origin).
            if (EmptyInlinePoint(node) is not { } at) return node.Box;
            return new BoxDimensions
            {
                ContentBox = new SKRect(at.X - pad.Left, at.Y - pad.Top, at.X + pad.Right, at.Y + pad.Bottom),
            };
        }
        return new BoxDimensions
        {
            // ContentBox carries the PADDING-box extent with zero Padding/Border edges so
            // ResolveAbsoluteBox's cb.PaddingBox reads exactly §10.1's bounding box.
            ContentBox = new SKRect(
                rect.Left - pad.Left, rect.Top - pad.Top,
                rect.Right + pad.Right, rect.Bottom + pad.Bottom),
        };
    }

    /// <summary>The line position of an inline box that holds nothing in flow: the static position
    /// recorded for its first out-of-flow child (abs/fixed boxes record the pen where they were
    /// met), provided only collapsible white space comes before that child. Null otherwise.</summary>
    private static SKPoint? EmptyInlinePoint(LayoutNode node)
    {
        foreach (var c in node.Children)
        {
            if (c.TagName == "#text")
            {
                if (string.IsNullOrWhiteSpace(c.DisplayText)) continue;
                return null;
            }
            if (c.TagName is "#comment" or "#pi" || c.GetDisplay() == DisplayType.None) continue;
            if (c.GetPosition() is PositionType.Absolute or PositionType.Fixed)
                return c.StaticX is { } x && c.StaticY is { } y ? new SKPoint(x, y) : null;
            return null;
        }
        return null;
    }

    /// <summary>Bounding box of an inline box's line fragments when the line layout recorded no
    /// fragment boxes for it: the node's own fragments plus, in flow, the fragments/atomic boxes
    /// of its inline descendants, around their padding. Block-level and out-of-flow descendants
    /// are not part of the inline box's extent.</summary>
    private static SKRect InlineExtent(LayoutNode node)
    {
        var has = false;
        var rect = SKRect.Empty;
        void Add(SKRect r)
        {
            if (r.Width <= 0f && r.Height <= 0f) return;
            rect = has ? SKRect.Union(rect, r) : r;
            has = true;
        }
        foreach (var f in node.InlineFragments ?? [])
            Add(f.Rect);
        foreach (var c in node.Children)
        {
            if (c.GetDisplay() == DisplayType.None) continue;
            var pos = c.GetPosition();
            if (pos == PositionType.Absolute || pos == PositionType.Fixed) continue;
            var d = c.GetDisplay();
            if (d is DisplayType.Block or DisplayType.ListItem or DisplayType.Table
                or DisplayType.TableRow or DisplayType.TableRowGroup or DisplayType.TableCell
                or DisplayType.Flex) continue;
            // An atomic inline (inline-block/table/flex or an image) owns a real Box; a plain
            // inline wrapper's extent lives in its fragments.
            if (d is DisplayType.InlineBlock or DisplayType.InlineTable or DisplayType.InlineFlex
                || BoxEngine.IsReplacedImage(c))
                Add(c.Box.ContentBox);
            else
                Add(InlineExtent(c));
        }
        return has ? rect : SKRect.Empty;
    }

    private static void ResolveAbsoluteBox(LayoutNode node, BoxDimensions cb,
        float viewportWidth, float viewportHeight)
    {
        var cbRect = cb.PaddingBox;
        var fontSize = node.GetFontSize();
        var padding = node.GetPadding(cbRect.Width, cbRect.Height, fontSize);
        var border = node.GetBorderWidth();
        var margin = node.GetMargin(cbRect.Width, cbRect.Height, fontSize);

        var top = node.GetOffsetTop(cbRect.Height, fontSize);
        var right = node.GetOffsetRight(cbRect.Width, fontSize);
        var bottom = node.GetOffsetBottom(cbRect.Height, fontSize);
        var left = node.GetOffsetLeft(cbRect.Width, fontSize);

        // §9.3.2 + §10.1: 'left'/'top: auto' take the static position — the flow position the
        // box would have had. A fixed box's containing block is the viewport, so the paint-time
        // shifts of relatively positioned ancestors (§9.4.3) never reach it; fold them into the
        // recorded static position here (left-offset-position-fixed-001: 'left: auto' inside a
        // relative column must land on that column, under the green box, not at the page edge).
        var (fixDx, fixDy) = node.GetPosition() == PositionType.Fixed
            ? AncestorRelativeShift(node) : (0f, 0f);

        // Two 'direction's steer §10.3.7, and neither is necessarily the box's own:
        // - rule 1's static position follows "the element establishing the static-position
        //   containing block" — the parent whose flow recorded StaticX (its right edge under rtl);
        // - the over-constrained and negative-auto-margin rules follow "the 'direction' property
        //   of the containing block".
        // Reading the box's own 'direction' for both put an rtl box whose parent and containing
        // block are ltr one box-width left of its static position, off the page
        // (absolute-replaced-width-030: '#div1 { direction: rtl; position: absolute }' in an
        // ltr body).
        var staticRtl = (node.Parent ?? node).GetDirection() == "rtl";
        var isRtl = AbsoluteContainingBlockDirection(node) == "rtl";

        // §10.3.7 / §10.6.4: an 'auto' margin resolves to zero unless its axis's constraint
        // equation is over-determined (offsets AND size all given — then the leftover is
        // shared out below). GetMargin's generic 'auto' (centre in the containing block) is
        // the in-flow rule; applying it here put a top:auto abs-pos box 136px off (its auto
        // top margin "centred" it, absolute-non-replaced-height-010).
        if (float.IsNaN(top) || node.IsAutoHeight() || float.IsNaN(bottom))
        {
            if (node.IsAutoMarginTop()) margin.Top = 0f;
            if (node.IsAutoMarginBottom()) margin.Bottom = 0f;
        }
        var explicitWEarly = TryResolveReplacedSize(node, cbRect.Width, cbRect.Height, viewportHeight)?.Width
                             ?? node.GetWidth(cbRect.Width);
        if (float.IsNaN(left) || float.IsNaN(right) || explicitWEarly <= 0)
        {
            if (node.IsAutoMarginLeft()) margin.Left = 0f;
            if (node.IsAutoMarginRight()) margin.Right = 0f;
        }

        // Resolve width. An absolutely positioned replaced box takes its size from the image
        // (§10.3.7's shrink-to-fit and the children-derived height below never see it).
        var replaced = TryResolveReplacedSize(node, cbRect.Width, cbRect.Height, viewportHeight);
        var explicitW = replaced?.Width ?? node.GetWidth(cbRect.Width);
        float contentW;
        // §10.3.7: only 'width: auto' shrinks to fit — a specified 'width: 0' is a used width of
        // zero (inlines-013's 0-wide container must not grow to hold its float beside its image).
        if (explicitW > 0 || (replaced is null && !node.IsAutoWidth()))
        {
            // §17.5.2: a HTML TABLE's specified width spans its borders and spacing (border-box) —
            // the same rule the in-flow path applies (fixed-table-layout-002a). A generic
            // display:table box stays content-box.
            contentW = node.TagName == "TABLE"
                ? Math.Max(0f, explicitW - border.Left - border.Right - padding.Left - padding.Right)
                : explicitW;
        }
        else if (!float.IsNaN(left) && !float.IsNaN(right) &&
                 node.GetDisplay() is DisplayType.Table or DisplayType.InlineTable)
            // Only the table WRAPPER takes the solved width (§17.4); the table box inside keeps
            // its auto table width — content-sized, at most what the offsets leave
            // (no_red_3x3_monospace_table-ref: columns stretched across the containing block).
            contentW = IntrinsicSizer.ShrinkToFit(node, Math.Max(0, cbRect.Width - left - right - margin.Left
                - margin.Right - border.Left - border.Right - padding.Left - padding.Right), viewportHeight);
        else if (!float.IsNaN(left) && !float.IsNaN(right))
            contentW = Math.Max(0, cbRect.Width - left - right - margin.Left - margin.Right - border.Left - border.Right - padding.Left - padding.Right);
        else
        {
            // Shrink-to-fit (§10.3.7): min(max(min-content, available), max-content), where the
            // available content width is what remains of the containing block after this box's own
            // margins, border, padding and any set left/right offset are removed.
            var availW = cbRect.Width - margin.Left - margin.Right
                       - border.Left - border.Right - padding.Left - padding.Right;
            if (!float.IsNaN(left)) availW -= left;
            else if (!float.IsNaN(right)) availW -= right;
            // Both offsets auto: the box starts at its static position, so only what is left of
            // the containing block from there is available to it (§10.3.7 rule 3).
            // Under 'direction: rtl' StaticX records the hypothetical box's RIGHT edge (the box
            // grows leftward from it), so what is left lies between the containing block's left
            // edge and that point (abspos-block-level-001: the rtl green box wrapped to a third of
            // its text width).
            else if (node.StaticX is { } sx)
                availW -= staticRtl
                    ? Math.Max(0f, cbRect.Right - (sx + fixDx))
                    : Math.Max(0f, sx + fixDx - cbRect.Left);
            contentW = IntrinsicSizer.ShrinkToFit(node, Math.Max(0f, availW), viewportHeight);
        }

        // Clamp to min/max-width (§10.4) — min wins over max. (Acid2's fixed scalp uses
        // width:140%; max-width:4em to pin the head's top line to a fixed size.)
        contentW = Math.Min(contentW, node.GetMaxWidth(cbRect.Width, fontSize));
        contentW = Math.Max(contentW, node.GetMinWidth(cbRect.Width, fontSize));

        // §10.3.7: when 'left', 'width' and 'right' are all given, an auto margin absorbs the
        // space left over — two of them split it equally, which is how an absolutely positioned
        // box is centred in its containing block. Auto margins used to compute to zero, so such a
        // box sat at its 'left' offset instead.
        if (!float.IsNaN(left) && !float.IsNaN(right))
        {
            var mlAuto = node.IsAutoMarginLeft();
            var mrAuto = node.IsAutoMarginRight();
            if (mlAuto || mrAuto)
            {
                // Whatever the containing block has left after the offsets, the box and any
                // margin that is NOT auto — that remainder is what the auto margins take.
                var slack = cbRect.Width - left - right - contentW
                            - border.Left - border.Right - padding.Left - padding.Right
                            - (mlAuto ? 0f : margin.Left) - (mrAuto ? 0f : margin.Right);
                if (mlAuto && mrAuto)
                {
                    // A negative remainder is pushed entirely onto the end side (§10.3.7 rule 4).
                    if (slack >= 0f) margin.Left = margin.Right = slack / 2f;
                    else if (isRtl) { margin.Right = 0f; margin.Left = slack; }
                    else { margin.Left = 0f; margin.Right = slack; }
                }
                else if (mlAuto) margin.Left = slack;
                else margin.Right = slack;
            }
        }

        // §10.3.7 (and §10.3.8, which applies the same rules to a replaced box): with 'left',
        // 'width' and 'right' all given and no auto margin the equation is over-constrained —
        // "ignore the value for 'left' if the 'direction' property of the containing block is
        // 'ltr'; ignore the value for 'right' if 'direction' is 'rtl'". Honouring 'left'
        // unconditionally put an rtl replaced box one 'margin-left' right of the reference
        // (absolute-replaced-width-071/076).
        var overConstrained = !float.IsNaN(left) && !float.IsNaN(right) && explicitW > 0
                              && !node.IsAutoMarginLeft() && !node.IsAutoMarginRight();

        // Resolve X — §10.3.7 rule 1: with 'left' and 'right' both auto the box takes its static
        // position, which under 'direction: rtl' is measured from the RIGHT edge — the hypothetical
        // static box sits at the end of the line, so an RTL containing block puts it flush right.
        float contentX;
        if (!float.IsNaN(left) && !(overConstrained && isRtl))
            contentX = cbRect.Left + left + margin.Left + border.Left + padding.Left;
        else if (!float.IsNaN(right))
            contentX = cbRect.Right - right - margin.Right - border.Right - padding.Right - contentW;
        else if (staticRtl)
            // StaticX records the hypothetical box's band RIGHT edge under rtl (the flow point
            // where the box would have been) — the box hangs its right margin edge there, not at
            // the containing block's edge (the static position lives inside the flow, e.g. inside
            // BODY's margins when the containing block is the initial one).
            contentX = node.StaticX is { } rtlBandRight
                ? rtlBandRight + fixDx - margin.Right - border.Right - padding.Right - contentW
                : cbRect.Right - margin.Right - border.Right - padding.Right - contentW;
        else if (node.StaticX.HasValue)
            contentX = node.StaticX.Value + fixDx + margin.Left + border.Left + padding.Left;
        else
            contentX = cbRect.Left + margin.Left + border.Left + padding.Left;

        // Determine this node's explicit content height so children can resolve % heights.
        // height:auto is content-based — GetHeight returns the CB height for auto, so ignore it.
        var autoHeight = node.IsAutoHeight();
        var explicitHEarly = autoHeight ? 0f : node.GetHeight(cbRect.Height, 0, viewportHeight);
        float selfContentH;
        if (explicitHEarly > 0)
        {
            var isBBEarly = node.Style.GetPropertyValueSafe("box-sizing") == "border-box";
            selfContentH = isBBEarly
                ? Math.Max(0f, explicitHEarly - border.Top - border.Bottom - padding.Top - padding.Bottom)
                : explicitHEarly;
        }
        else if (!float.IsNaN(top) && !float.IsNaN(bottom))
            selfContentH = Math.Max(0, cbRect.Height - top - bottom - margin.Top - margin.Bottom - border.Top - border.Bottom - padding.Top - padding.Bottom);
        else
            selfContentH = 0f;
        // §10.7: when the height is definite (a specified 'height', even 0, or 'top' + 'bottom'),
        // 'min-height' / 'max-height' clamp it BEFORE the children lay out — "the tentative used
        // height is calculated … if [it] is greater than 'max-height', the rules above are applied
        // again, but this time using the value of 'max-height' as the computed value for 'height'".
        // A child's percentage height then resolves against the clamped height
        // (absolute-non-replaced-max-001: 'height: 4em; max-height: 2em' gives a 50% child 1em,
        // not 2em; -min-001: 'height: 0; min-height: 1em' gives a 100% child 1em).
        if (!autoHeight || (!float.IsNaN(top) && !float.IsNaN(bottom)))
        {
            selfContentH = Math.Min(selfContentH, node.GetMaxHeight(cbRect.Height, fontSize));
            selfContentH = Math.Max(selfContentH, node.GetMinHeight(cbRect.Height, fontSize));
        }

        // Lay out children to get content height. The formatting context is the box's OWN display,
        // exactly as LayoutBlock dispatches it: an absolutely positioned table or flex container
        // used to fall through to plain block-children layout, which flowed its rows and cells as
        // inline content — an abs-pos <table> came out as one long wrapping line of cell text.
        float LayoutAbsChildren(float originY, float knownH) => node.GetDisplay() switch
        {
            DisplayType.Flex or DisplayType.InlineFlex =>
                FlexEngine.LayoutFlex(node, contentX, originY, contentW, knownH, viewportWidth, viewportHeight),
            DisplayType.Table or DisplayType.InlineTable =>
                TableEngine.LayoutTable(node, contentX, originY, contentW, viewportWidth, viewportHeight),
            _ => LayoutChildren(node.Children, contentX, originY, contentW, viewportWidth, viewportHeight, knownH),
        };

        var contentY0 = cbRect.Top; // temp origin for children layout
        var contentH = LayoutAbsChildren(contentY0, selfContentH);
        // The children's own laid-out extent, kept before the specified height overwrites
        // contentH below: the scrollable overflow area is measured from IT, not from the box's
        // own specified size (§11.1.1 — see the scroll-state computation at the end).
        var laidOutContentH = contentH;

        if (contentH == 0 && !string.IsNullOrEmpty(node.DisplayText))
        {
            using var font = TextMeasure.CreateFont(node);
            var lh = node.GetLineHeight(node.GetFontSize());
            var lines = TextMeasure.WrapText(node.RenderedText(), Math.Max(contentW, 1f), font, node.GetWhiteSpace(), lh, node: node);
            contentH = lines.Sum(l => l.Height);
            laidOutContentH = contentH;
        }

        var explicitH = autoHeight ? 0f : node.GetHeight(cbRect.Height, 0, viewportHeight);
        if (explicitH > 0 && node.GetDisplay() is not (DisplayType.Table or DisplayType.InlineTable))
        {
            // A table's specified height is a minimum (§17.5.3) applied by the row stretch, and
            // its caption adds on top (§17.4) — the same rule as the in-flow path.
            var isBorderBox = node.Style.GetPropertyValueSafe("box-sizing") == "border-box";
            contentH = isBorderBox
                ? Math.Max(0f, explicitH - border.Top - border.Bottom - padding.Top - padding.Bottom)
                : explicitH;
        }
        else if (autoHeight && !float.IsNaN(top) && !float.IsNaN(bottom))
            contentH = Math.Max(0, cbRect.Height - top - bottom - margin.Top - margin.Bottom - border.Top - border.Bottom - padding.Top - padding.Bottom);
        if (replaced.HasValue) contentH = replaced.Value.Height;

        // Clamp to min/max-height (§10.7) — min wins over max (Acid2's scalp: min-height:1em
        // overrides max-height:2mm).
        contentH = Math.Min(contentH, node.GetMaxHeight(cbRect.Height, fontSize));
        contentH = Math.Max(contentH, node.GetMinHeight(cbRect.Height, fontSize));

        // §10.6.4: the vertical axis works the same way — with 'top', 'height' and 'bottom' all
        // given, auto margins share out what is left, centring the box vertically.
        if (!float.IsNaN(top) && !float.IsNaN(bottom))
        {
            var mtAuto = node.IsAutoMarginTop();
            var mbAuto = node.IsAutoMarginBottom();
            if (mtAuto || mbAuto)
            {
                var slack = cbRect.Height - top - bottom - contentH
                            - border.Top - border.Bottom - padding.Top - padding.Bottom
                            - (mtAuto ? 0f : margin.Top) - (mbAuto ? 0f : margin.Bottom);
                // §10.6.4 (and §10.6.5 for a replaced box): "solve the equation under the extra
                // constraint that the two margins get equal values" — with NO "unless this would
                // make them negative" clause, unlike §10.3.7. An over-tall box therefore overflows
                // both edges equally (absolute-non-replaced-height-013: a 100px box between
                // 'top: 50%' and 'bottom: 50%' of a 100px block takes −50px margins and sits at
                // 0..100, not at 50..150).
                if (mtAuto && mbAuto) margin.Top = margin.Bottom = slack / 2f;
                else if (mtAuto) margin.Top = slack;
                else margin.Bottom = slack;
            }
        }

        // Resolve Y — §4.1: use StaticY as static position when top/bottom are both auto
        float contentY;
        if (!float.IsNaN(top))
            contentY = cbRect.Top + top + margin.Top + border.Top + padding.Top;
        else if (!float.IsNaN(bottom))
            contentY = cbRect.Bottom - bottom - margin.Bottom - border.Bottom - padding.Bottom - contentH;
        else if (node.StaticY.HasValue)
            contentY = node.StaticY.Value + fixDy + margin.Top + border.Top + padding.Top;
        else
            contentY = cbRect.Top + margin.Top + border.Top + padding.Top;

        // Re-layout children at the correct absolute Y
        if (contentY != contentY0)
            laidOutContentH = LayoutAbsChildren(contentY, selfContentH);

        node.Box = new BoxDimensions
        {
            ContentBox = new SKRect(contentX, contentY, contentX + contentW, contentY + contentH),
            Padding = padding,
            Border = border,
            Margin = margin,
        };

        // Positioned scroll containers (overflow: scroll | auto | hidden) compute their scroll
        // state after node.Box is set so descendant relative-position percentage offsets resolve
        // against this box's final content dimensions (§9.4.3 / §11.1.1).
        var absOverflow = node.GetOverflow();
        if (absOverflow is OverflowType.Scroll or OverflowType.Auto or OverflowType.Hidden
            && ScrollableExtent(node) is var (absExtentR, absExtentB))
        {
            // The scrollable overflow area is the content's own painted extent (§11.1.1; CSSOM
            // scrollHeight/scrollWidth), NOT floored with the box's specified content size:
            // that size spans the always-shown bars' gutters too, so flooring with it invented
            // an overflow on both axes of every 'overflow: scroll' abspos box even when its
            // content fitted the scrollport exactly (absolute-non-replaced-width-028: content
            // 460x92 in a 460x92 scrollport must show INACTIVE bars, not active thumbs). The
            // laid-out content height is the floor, as in the in-flow block path.
            var absNaturalW = MathF.Max(0f, absExtentR - contentX);
            var absScrollH = MathF.Max(laidOutContentH, absExtentB - contentY);
            var absAlwaysBars = absOverflow == OverflowType.Scroll;
            var absFlowW = absAlwaysBars ? MathF.Max(0f, contentW - ScrollGutter) : contentW;
            var (absPortW, absPortH) = Scrollport(absOverflow, absAlwaysBars, contentW, contentH, absNaturalW, absScrollH, absFlowW);
            if (absScrollH > absPortH || absNaturalW > absPortW)
            {
                var ss = node.ScrollState ?? new ElementScrollState();
                ss.ContentHeight = absScrollH;
                ss.ContainerHeight = absPortH;
                ss.ContentWidth = absNaturalW;
                ss.ContainerWidth = absPortW;
                node.ScrollState = ss;
            }
            else
            {
                node.ScrollState = null;
            }
        }
        else
        {
            node.ScrollState = null;
        }
    }

    /// <summary>CSS 2.1 §11.1.1: "UAs must apply the 'overflow' property set on the root
    /// element to the viewport. When the root element is an HTML 'html' element … and that
    /// element has an HTML 'body' element as a child, user agents must instead apply the
    /// 'overflow' property from the first such child element to the viewport, if the value
    /// on the root element is 'visible'." <paramref name="root"/> is the HTML box or the
    /// document box above it. Reads the DECLARED value: the element it propagates from gets a
    /// used value of 'visible' (┬º11.1.1), which is what <c>GetOverflow</c> returns.</summary>
    internal static OverflowType ViewportOverflow(LayoutNode root)
    {
        var html = root.TagName == "HTML" ? root : root.Children.FirstOrDefault(c => c.TagName == "HTML");
        if (html is null) return root.DeclaredOverflow();
        var overflow = html.DeclaredOverflow();
        if (overflow == OverflowType.Visible && html.Children.FirstOrDefault(c => c.TagName == "BODY") is { } body)
            overflow = body.DeclaredOverflow();
        return overflow;
    }

    /// <summary>A 'position: relative' box's paint-time shift (§9.4.3): 'top' wins over
    /// 'bottom'; percentages resolve against the containing block. When neither 'left' nor
    /// 'right' is 'auto' the position is over-constrained: "If the 'direction' property of the
    /// containing block is 'ltr', the value of 'left' wins … If the 'direction' property of the
    /// containing block is 'rtl', 'right' wins and 'left' is ignored."</summary>
    internal static (float Dx, float Dy) RelativeOffset(LayoutNode node)
    {
        // §9.2.1.1: a block broken out of relatively positioned inlines moves with them — their
        // offsets add to its own (it has none of its own when it took its position from them).
        var (sx, sy) = SplitInlineShift(node);
        if (node.PositionFromSplitInline) return (sx, sy);
        var (ox, oy) = OwnRelativeOffset(node);
        return (ox + sx, oy + sy);
    }

    /// <summary>The summed relative offsets (§9.4.3) of the inline boxes a hoisted block or
    /// float was broken out of (§9.2.1.1), innermost to outermost; zero for any other box.</summary>
    private static (float Dx, float Dy) SplitInlineShift(LayoutNode node)
    {
        if (node.SplitFrom is not { } inline || node.GetDisplay() == DisplayType.Inline) return (0f, 0f);
        float dx = 0f, dy = 0f;
        for (var n = inline; n is not null && !n.TagName.StartsWith('#')
                             && n.GetDisplay() == DisplayType.Inline; n = n.Parent)
        {
            if (n.GetPosition() != PositionType.Relative) continue;
            var (rx, ry) = OwnRelativeOffset(n);
            dx += rx;
            dy += ry;
        }
        return (dx, dy);
    }

    /// <summary>The nearest positioned inline a hoisted box was broken out of (§9.2.1.1) — the
    /// containing block (§10.1) its absolutely positioned descendants see — or null.</summary>
    private static LayoutNode? PositionedSplitInline(LayoutNode node)
    {
        if (node.SplitFrom is not { } inline || node.GetDisplay() == DisplayType.Inline) return null;
        for (var n = inline; n is not null && !n.TagName.StartsWith('#')
                             && n.GetDisplay() == DisplayType.Inline; n = n.Parent)
            if (n.GetPosition() != PositionType.Static) return n;
        return null;
    }

    /// <summary>§10.1 for an inline that was broken around a block (§9.2.1.1): the original inline
    /// left the tree, so its first and last inline boxes are the first and last line fragments of
    /// its pieces (the clones whose <see cref="LayoutNode.SplitFrom"/> is it), found in document
    /// order under the block container that holds <paramref name="from"/>.</summary>
    private static BoxDimensions? SplitInlineContainingBlock(LayoutNode inline, LayoutNode from)
    {
        var container = from.Parent;
        while (container is not null && container.GetDisplay() == DisplayType.Inline) container = container.Parent;
        if (container is null) return null;
        BoxDimensions? first = null, last = null;
        void Walk(LayoutNode n)
        {
            foreach (var c in n.Children)
            {
                if (ReferenceEquals(c.SplitFrom, inline) && c.GetDisplay() == DisplayType.Inline
                    && c.InlineFragmentBoxes is { Count: > 0 } f)
                {
                    first ??= f[0];
                    last = f[^1];
                }
                Walk(c);
            }
        }
        Walk(container);
        if (first is null || last is null) return null;
        var a = first.Value.PaddingBox;
        var b = last.Value.PaddingBox;
        return new BoxDimensions
        {
            ContentBox = inline.GetDirection() == "rtl"
                ? new SKRect(b.Left, a.Top, a.Right, b.Bottom)
                : new SKRect(a.Left, a.Top, b.Right, b.Bottom),
        };
    }

    private static (float Dx, float Dy) OwnRelativeOffset(LayoutNode node)
    {
        var fontSize = node.GetFontSize();
        // Percentage offsets use the containing block, not the positioned box itself.
        var containingWidth = node.Parent?.Box.ContentBox.Width ?? node.Box.ContentBox.Width;
        var containingHeight = node.Parent?.Box.ContentBox.Height ?? node.Box.ContentBox.Height;
        var t = node.GetOffsetTop(containingHeight, fontSize);
        var l = node.GetOffsetLeft(containingWidth, fontSize);
        var r = node.GetOffsetRight(containingWidth, fontSize);
        var b = node.GetOffsetBottom(containingHeight, fontSize);
        // §9.3.2 ('top'/'bottom' percentages) with §10.5: when the containing block's height is
        // not specified explicitly (it depends on its content) and the box is not absolutely
        // positioned, a percentage computes to 'auto' (top-115: 'top: 50%' under an auto-height
        // body must not move the red box out from under the green one).
        if (!ContainingBlockHeightIsDefinite(node))
        {
            if (IsPercentValue(node, "top")) t = float.NaN;
            if (IsPercentValue(node, "bottom")) b = float.NaN;
        }
        float dx;
        if (!float.IsNaN(l) && !float.IsNaN(r))
            dx = RelativeContainingBlockDirection(node) == "rtl" ? -r : l;
        else
            dx = !float.IsNaN(l) ? l : !float.IsNaN(r) ? -r : 0f;
        var dy = !float.IsNaN(t) ? t : !float.IsNaN(b) ? -b : 0f;
        return (dx, dy);
    }

    /// <summary>Whether a relatively positioned box's containing block (the nearest block
    /// container ancestor, §10.1 item 2) has a height that does not depend on its content: a
    /// specified 'height', an absolutely positioned box with both 'top' and 'bottom', or the root
    /// element's initial containing block.</summary>
    private static bool ContainingBlockHeightIsDefinite(LayoutNode node)
    {
        for (var a = node.Parent; a is not null; a = a.Parent)
        {
            if (a.TagName.Length > 0 && a.TagName[0] == '#') continue;
            if (a.GetDisplay() is DisplayType.Inline) continue;
            if (!a.IsAutoHeight()) return true;
            return a.GetPosition() is PositionType.Absolute or PositionType.Fixed
                   && !float.IsNaN(a.GetOffsetTop(0f, a.GetFontSize()))
                   && !float.IsNaN(a.GetOffsetBottom(0f, a.GetFontSize()));
        }
        return true; // the root: its containing block is the initial containing block
    }

    /// <summary>The 'direction' of an absolutely positioned box's containing block (§10.1 items
    /// 3 and 4): the nearest positioned ancestor's, or — for a fixed box, or with no positioned
    /// ancestor — the initial containing block's, which §10.1 gives the root element's
    /// 'direction'.</summary>
    private static string AbsoluteContainingBlockDirection(LayoutNode node)
    {
        var root = node;
        var fixedBox = node.GetPosition() == PositionType.Fixed;
        for (var a = node.Parent; a is not null; a = a.Parent)
        {
            if (a.TagName.Length > 0 && a.TagName[0] == '#') continue;
            root = a;
            if (!fixedBox && a.IsPositioned()) return a.GetDirection();
        }
        return root.GetDirection();
    }

    /// <summary>The 'direction' of a relatively positioned box's containing block (§10.1 item
    /// 2): the nearest block container ancestor — an inline ancestor's own 'direction' (under
    /// 'unicode-bidi') does not count.</summary>
    private static string RelativeContainingBlockDirection(LayoutNode node)
    {
        for (var a = node.Parent; a is not null; a = a.Parent)
        {
            if (a.TagName.Length > 0 && a.TagName[0] == '#') continue;
            if (a.GetDisplay() is DisplayType.Inline) continue;
            return a.GetDirection();
        }
        return node.GetDirection();
    }

    /// <summary>The relative offsets (§9.4.3) of a fixed box's ancestors, which the box's own
    /// paint does not pick up: they are applied when the ancestor paints its content, but a
    /// fixed box anchors to the viewport (§10.1). Added to its recorded static position so
    /// 'left'/'top: auto' lands where the box would have been in the flow
    /// (left-offset-position-fixed-001). A fixed ancestor is skipped, not crossed: its own box
    /// already sits in viewport coordinates, shifts included.</summary>
    private static (float Dx, float Dy) AncestorRelativeShift(LayoutNode node)
    {
        float dx = 0f, dy = 0f;
        for (var a = node.Parent; a is not null; a = a.Parent)
        {
            if (a.GetPosition() == PositionType.Fixed) break;
            if (a.GetPosition() != PositionType.Relative) continue;
            var (rx, ry) = RelativeOffset(a);
            dx += rx;
            dy += ry;
        }
        return (dx, dy);
    }

    /// <summary>The far edges of a scroll container's in-flow content (§11.1.1): every
    /// descendant box, shifted by the relative offsets on its way down (§9.4.3: "relative
    /// positioning … may cause boxes to overlap … [and] overflow"). Absolutely positioned
    /// boxes are left out, and a descendant that clips its own overflow contributes only its
    /// own box. Returns null when nothing rendered.</summary>
    internal static (float Right, float Bottom)? ScrollableExtent(LayoutNode box) => ScrollableExtent(box, page: false);

    /// <summary>The page's scrollable extent (§11.1.1 applied to the viewport): the root's
    /// descendants as painted, absolutely positioned ones included (abspos-zero-width-001's
    /// 2000px-tall box makes the page scroll); fixed boxes stay with the viewport, and the
    /// root's and body's 'overflow' belongs to the viewport, so they never clip here.</summary>
    internal static (float Right, float Bottom) PageExtent(LayoutNode root)
    {
        var extent = ScrollableExtent(root, page: true);
        return (MathF.Max(root.Box.MarginBox.Right, extent?.Right ?? 0f), MathF.Max(root.Box.MarginBox.Bottom, extent?.Bottom ?? 0f));
    }

    private static (float Right, float Bottom)? ScrollableExtent(LayoutNode box, bool page)
    {
        float right = float.NegativeInfinity, bottom = float.NegativeInfinity;
        // A box's own text line can be wider than the box (an unbreakable word, max-height-109).
        void OwnText(LayoutNode n, float dx)
        {
            if (n.OwnTextWidth > 0f) right = MathF.Max(right, n.Box.ContentBox.Left + n.OwnTextWidth + dx);
        }
        OwnText(box, 0f);
        void Walk(LayoutNode n, float dx, float dy)
        {
            foreach (var c in n.Children)
            {
                var pos = c.GetPosition();
                if (pos is PositionType.Fixed || pos is PositionType.Absolute && !page || c.GetDisplay() == DisplayType.None) continue;
                var (rx, ry) = pos == PositionType.Relative ? RelativeOffset(c) : (0f, 0f);
                var (ox, oy) = (dx + rx, dy + ry);
                // The page's scrollable area reaches the border boxes it paints: a negative margin
                // must not pull a box that overflows the viewport back inside (c5502-mrgn-r-002).
                var mb = page ? c.Box.BorderBox : c.Box.MarginBox;
                if (mb.Width > 0f || mb.Height > 0f)
                {
                    right = MathF.Max(right, mb.Right + ox);
                    bottom = MathF.Max(bottom, mb.Bottom + oy);
                }
                if (c.GetOverflow() != OverflowType.Visible && !(page && c.TagName is "HTML" or "BODY")) continue;
                OwnText(c, ox);
                Walk(c, ox, oy);
            }
        }
        Walk(box, 0f, 0f);
        return float.IsNegativeInfinity(right) ? null : (right, bottom);
    }

    /// <summary>The scrollbars a box shows (§11.1.1): 'scroll' always both; 'auto' the bar of
    /// each axis that overflows. The root's and body's 'overflow' belongs to the viewport.</summary>
    internal static (bool Vertical, bool Horizontal) ShownScrollbars(LayoutNode node)
    {
        if (node.TagName is "HTML" or "BODY" || node.TagName.StartsWith('#')) return (false, false);
        return node.GetOverflow() switch
        {
            OverflowType.Scroll => (true, true),
            OverflowType.Auto when node.ScrollState is { } ss => (ss.NeedsScrollbar, ss.NeedsHorizontalScrollbar),
            _ => (false, false),
        };
    }

    /// <summary>The box's scrollport: its padding box less the gutter of each shown bar — the
    /// area its content is clipped to and scrolls within (the bars own their gutters).</summary>
    internal static SKRect ScrollportRect(LayoutNode node)
    {
        var pb = node.Box.PaddingBox;
        var (vertical, horizontal) = ShownScrollbars(node);
        return new SKRect(pb.Left, pb.Top,
            MathF.Max(pb.Left, pb.Right - (vertical ? ScrollGutter : 0f)),
            MathF.Max(pb.Top, pb.Bottom - (horizontal ? ScrollGutter : 0f)));
    }

    /// <summary>The inline space one scrollbar takes from its box: the bar plus its margin.</summary>
    internal const float ScrollGutter = ElementScrollState.BarWidth + ElementScrollState.BarMargin;

    /// <summary>The scrollport of a box with a fixed content area (§11.1.1): each axis loses
    /// the gutter of the bar drawn across it — the vertical bar takes width, the horizontal
    /// bar takes height. 'scroll' always draws both (its flow content already laid out beside
    /// the vertical gutter). 'auto' lays its content out before knowing whether a bar
    /// appears: a genuine horizontal overflow takes its gutter from the height (and may make
    /// the height overflow in turn), and the vertical bar takes its gutter from the width only
    /// when the content scrolls sideways anyway — content that exactly fills the box keeps the
    /// vertical bar as an overlay (taking its width would invent a horizontal overflow there;
    /// browsers re-lay such content out narrower instead).</summary>
    internal static (float Width, float Height) Scrollport(OverflowType overflow, bool alwaysScrollbars,
        float contentW, float contentH, float naturalW, float naturalH, float flowW)
    {
        if (alwaysScrollbars)
            return (Math.Max(0f, contentW - ScrollGutter), Math.Max(0f, contentH - ScrollGutter));
        if (overflow != OverflowType.Auto)
            return (contentW, contentH);
        // 'auto' content already laid out beside the vertical gutter (LayoutBlockCore's second
        // pass) has a vertical bar; its width overflows only past that narrower line.
        var besideBar = flowW < contentW;
        var horizontal = naturalW > (besideBar ? flowW : contentW);
        var vertical = besideBar || naturalH > contentH - (horizontal ? ScrollGutter : 0f);
        return (Math.Max(0f, contentW - (vertical && (besideBar || horizontal) ? ScrollGutter : 0f)),
                Math.Max(0f, contentH - (horizontal ? ScrollGutter : 0f)));
    }
}
