using Lite.Extensions;
using Lite.Models;
using SkiaSharp;

namespace Lite.Layout;

internal static partial class BoxEngine
{
    // -------------------------------------------------------------------------
    // Block layout
    // -------------------------------------------------------------------------

    /// <summary>
    /// Lays out a block-level node at the given position.
    /// Returns the total margin-box height consumed (for the parent's y-cursor).
    /// </summary>
    /// <summary>Lays out a block-level node. Returns its total margin-box height and its
    /// effective bottom margin (after any last-child collapse-through).</summary>
    private static (float Height, MarginChain BottomMargin) LayoutBlock(
        LayoutNode node,
        float x, float y,
        float availableWidth,
        float viewportWidth, float viewportHeight,
        float parentContentHeight = 0,
        List<ActiveFloat>? bfcFloats = null)
        => LayoutBlockCore(node, x, y, availableWidth, viewportWidth, viewportHeight, parentContentHeight, bfcFloats);

    private static (float Height, MarginChain BottomMargin) LayoutBlockCore(
        LayoutNode node,
        float x, float y,
        float availableWidth,
        float viewportWidth, float viewportHeight,
        float parentContentHeight = 0,
        List<ActiveFloat>? bfcFloats = null)
    {
        if (node.GetDisplay() == DisplayType.None)
        {
            node.Box = default;
            return (0f, MarginChain.Empty);
        }

        var fontSize = node.GetFontSize();
        var margin = node.GetMargin(availableWidth, viewportHeight, fontSize);
        // Auto horizontal margins are solved after the used width is known. Treating them as
        // lengths here can shrink an auto-width block to its font size before max-width applies.
        if (node.IsAutoMarginLeft()) margin.Left = 0f;
        if (node.IsAutoMarginRight()) margin.Right = 0f;
        // §10.6.3: an in-flow block's 'auto' top and bottom margins are 0. GetMargin's generic
        // 'auto' centres in the viewport, which sank a 'margin: auto 2px' block to mid-page
        // (inline-formatting-context-023-ref).
        if (node.IsAutoMarginTop()) margin.Top = 0f;
        if (node.IsAutoMarginBottom()) margin.Bottom = 0f;
        var padding = node.GetPadding(availableWidth, viewportHeight, fontSize);
        var border = node.GetBorderWidth();
        // §17.6.2: "in this model, a table does not have padding" — the collapsed frame's
        // half-borders span the outer cells and the table's 'padding' is ignored (the
        // table-backgrounds bc table rendered 13px/11px wider and taller than its reference).
        if (node.GetDisplay() is DisplayType.Table or DisplayType.InlineTable && TableEngine.IsBorderCollapse(node))
            padding = default;

        // Explicit width or fill available (pass size=0 so unset width returns 0, not fontSize).
        // "Specified" is IsAutoWidth, not "> 0": 'width: 0' is a used width of zero, and reading it
        // as auto made a zero-width box fill its container instead.
        var hasExplicitW = !node.IsAutoWidth();
        var explicitW = hasExplicitW ? node.GetWidth(availableWidth) : 0f;
        // A block-level replaced box is sized from the image (§10.3.4 defers to §10.3.2's rules),
        // so its used width behaves like an explicit one for centering and box-sizing purposes.
        var replaced = TryResolveReplacedSize(node, availableWidth, parentContentHeight, viewportHeight);
        var hasUsedW = replaced.HasValue || hasExplicitW;
        var usedW = replaced?.Width ?? explicitW;
        // A native control is a replaced box too: 'display: block' neither stretches it across its
        // container nor leaves it without a height (replaced-elements-001). A flex container and
        // absolute positioning size their items themselves.
        var control = node.GetDisplay() == DisplayType.Block && node.GetPosition() is not (PositionType.Absolute or PositionType.Fixed) &&
                      node.Parent?.GetDisplay() is not (DisplayType.Flex or DisplayType.InlineFlex)
            ? FormLayout.IntrinsicSize(node) : null;
        if (control is { } native && !hasUsedW)
        {
            hasUsedW = true;
            usedW = native.Width + (node.Style.GetPropertyValueSafe("box-sizing") == "border-box"
                ? border.Left + border.Right + padding.Left + padding.Right : 0f);
        }
        var boxWidth = hasUsedW ? usedW : availableWidth - margin.Left - margin.Right;

        // box-sizing: with content-box (the default), an explicit `width` IS the content width —
        // padding/border are added outside it. Only border-box (and the auto/fill case) subtracts
        // padding+border from the box width. (Height already honors this below.)
        // A HTML TABLE element is the exception (§17.5.2): its width spans its borders and cell
        // spacing — "the sum of the column widths (plus cell spacing or borders)" — so an
        // explicit width is a border-box one (fixed-table-layout-002a's 23+19+382+19+262+19+34
        // = 758). Chromium's UA sheet gives exactly the table element box-sizing: border-box;
        // a generic display:table box (background-position-applies-to-001's div) stays
        // content-box, so the tag — not the display — decides.
        var isHtmlTable = node.TagName == "TABLE";
        var isBorderBoxW = node.Style.GetPropertyValueSafe("box-sizing") == "border-box" || isHtmlTable;
        var contentW = replaced.HasValue || (hasUsedW && !isBorderBoxW)
            ? Math.Max(0f, usedW)
            : Math.Max(0f, boxWidth - border.Left - border.Right - padding.Left - padding.Right);

        // CSS 2.1 §10.4: clamp the tentative used width to max-width, then min-width (min wins),
        // and re-run the width rules with the clamped value. Only the absolutely-positioned path
        // did this, so 'min-width' and 'max-width' had no effect at all on an in-flow block.
        // A percentage that cannot be resolved (no containing-block width) computes to 'none'/0.
        var clampedW = contentW;
        var maxW = node.GetMaxWidth(availableWidth, fontSize);
        if (maxW < float.PositiveInfinity && !(IsPercentValue(node, "max-width") && availableWidth <= 0f))
        {
            var maxContent = isBorderBoxW
                ? Math.Max(0f, maxW - border.Left - border.Right - padding.Left - padding.Right) : maxW;
            if (clampedW > maxContent) clampedW = maxContent;
        }
        var minW = node.GetMinWidth(availableWidth, fontSize);
        if (minW > 0f && !(IsPercentValue(node, "min-width") && availableWidth <= 0f))
        {
            var minContent = isBorderBoxW
                ? Math.Max(0f, minW - border.Left - border.Right - padding.Left - padding.Right) : minW;
            if (clampedW < minContent) clampedW = minContent;
        }
        // An auto-width table is shrink-wrapped. Resolve that width before auto margins so
        // a centered table can divide the remaining space between its two margins.
        if (!hasExplicitW && node.GetDisplay() == DisplayType.Table)
            clampedW = TableEngine.MeasureTableWidth(node, clampedW, viewportWidth, viewportHeight);
        // §17.5.2.1 / §17.5.2.2: a table 'width' narrower than its columns (plus spacing) or its
        // captions need is overridden by that minimum (separated-border-model-004c/d).
        else if (hasExplicitW && node.GetDisplay() == DisplayType.Table)
            clampedW = Math.Max(clampedW, TableEngine.MinimumContentWidth(node, availableWidth, viewportHeight));
        // A clamped box has a known width, so auto margins centre it like an explicit one does.
        var widthIsKnown = hasUsedW || clampedW != contentW;
        contentW = clampedW;

        // CSS 2.1 §10.3.3: auto horizontal margins resolve against the containing block's
        // leftover once the used width, borders, padding and the SPECIFIED opposite margin
        // are taken out. Under the containing block's 'direction', an auto on the START side
        // never goes negative — it resolves to 0 and the over-constraint is dropped on the
        // END side, which may go negative; both auto with room to spare split it equally
        // (centering). Both auto with an overflow ('width: 200px' in a 100px container) is
        // 0/-100 under 'ltr', not clamped to 0, and 'margin-left: auto' beside a specified
        // 'margin-right: -125px' is 175px (margin-auto-on-block-box,
        // auto-margins-used-values-with-floats).
        if (widthIsKnown)
        {
            var leftAuto = node.IsAutoMarginLeft();
            var rightAuto = node.IsAutoMarginRight();
            if (leftAuto || rightAuto)
            {
                var rtl = (node.Parent ?? node).GetDirection() == "rtl";
                bool startAuto, endAuto;
                float startSpecified, endSpecified;
                if (rtl) { startAuto = rightAuto; endAuto = leftAuto; startSpecified = margin.Right; endSpecified = margin.Left; }
                else { startAuto = leftAuto; endAuto = rightAuto; startSpecified = margin.Left; endSpecified = margin.Right; }
                var slack = availableWidth - contentW - border.Left - border.Right - padding.Left - padding.Right;
                float start, end;
                if (startAuto && endAuto)
                {
                    if (slack >= 0) start = end = slack / 2f;
                    else { start = 0f; end = slack; }
                }
                else if (startAuto) { start = MathF.Max(0f, slack - endSpecified); end = endSpecified; }
                else { start = startSpecified; end = slack - startSpecified; }
                if (rtl) { margin.Right = start; margin.Left = end; }
                else { margin.Left = start; margin.Right = end; }
            }
        }

        var contentX = x + margin.Left + border.Left + padding.Left;
        // §10.3.3: with a known width and non-auto margins, the difference between the box's
        // outer sum and the containing-block width goes to the ignored margin — under the
        // CONTAINING BLOCK's 'direction: rtl' the 'margin-left' value is ignored and solved so
        // the box anchors at its right edge (the padding-right reftests pull an inner border
        // over an outer one with a negative right margin, which only lines up when this box
        // anchors right; block-non-replaced-width-004's solved margin-left is -50px). The solve
        // must feed the margin itself: deriving only the content edge dropped the box's left
        // border and padding from the position.
        // An 'auto' width the space cannot hold is over-constrained the same way: it clamps at 0
        // (§10.3.3) while the margins keep their values, and the difference goes to the ignored
        // margin too. A 2px-bordered auto block with 'margin-left: 22px' in a 16px rtl band beside
        // a right float anchors at the float's edge, margin-left solved to 14px (floats-wrap-bfc-
        // with-margin-003); placed from its 22px margin it sat inside the float.
        var autoWidthClamped = !hasUsedW && contentW <= 0f && boxWidth - border.Left - border.Right - padding.Left - padding.Right < 0f;
        if ((widthIsKnown || autoWidthClamped) && !node.IsAutoMarginLeft() && !node.IsAutoMarginRight() &&
            (node.Parent ?? node).GetDirection() == "rtl")
        {
            var fillTarget = availableWidth - margin.Left - margin.Right
                             - border.Left - border.Right - padding.Left - padding.Right;
            if (Math.Abs(contentW - fillTarget) > 0.5f)
            {
                margin.Left = availableWidth - margin.Right - border.Left - border.Right
                              - padding.Left - padding.Right - contentW;
                contentX = x + margin.Left + border.Left + padding.Left;
            }
        }
        var contentY = y + margin.Top + border.Top + padding.Top;

        // Resolve this node's explicit height using parentContentHeight for % and viewportHeight for vh/vw.
        // height:auto is content-based — GetHeight returns the containing-block height for auto (the
        // width-style "fill" behaviour of GetSize), which must NOT be treated as an explicit height.
        var isBorderBox = node.Style.GetPropertyValueSafe("box-sizing") == "border-box";
        // §10.5: a percentage height resolves against the containing block's height only when that
        // height is specified explicitly; otherwise "the value computes to 'auto'". Reading it as
        // 0 gave a 'height: 100%' child of an auto-height box a zero height (its bottom margin then
        // collapsed past it: child-bottom-margin-in-unresolvable-percentage-height). The document
        // root's containing block is the initial containing block, whose height is the viewport's
        // (§10.1), so the root's percentage DOES resolve (height-percentage-003a).
        var percentHeight = IsPercentValue(node, "height");
        var heightBasis = IsRootBox(node) ? viewportHeight : parentContentHeight;
        var hasExplicitH = !node.IsAutoHeight() && !(percentHeight && heightBasis <= 0f);
        var explicitH = hasExplicitH ? node.GetHeight(heightBasis, 0, viewportHeight) : 0f;
        var knownContentH = hasExplicitH
            ? (isBorderBox ? Math.Max(0f, explicitH - border.Top - border.Bottom - padding.Top - padding.Bottom) : explicitH)
            : 0f;

        var nodeDisplay = node.GetDisplay();
        var establishesBfc = EstablishesBlockFormattingContext(node);
        // CSS 2.1 §11.1.1: "Any space taken up by the scrollbars should be taken out of
        // (subtracted from the dimensions of) the containing block formed by the element with
        // the scrollbars." 'overflow: scroll' always shows both bars, so its flow content lays
        // out in the width left beside the vertical bar's gutter (the box's own border box is
        // unchanged). The root and body hand their scrolling to the viewport.
        var alwaysScrollbars = node.GetOverflow() == OverflowType.Scroll && node.TagName is not ("HTML" or "BODY");
        var flowW = alwaysScrollbars ? Math.Max(0f, contentW - ScrollGutter) : contentW;
        float contentH;
        float trailingMargin = 0f; // last in-flow block child's bottom margin (collapse-through candidate)
        var trailingChain = MarginChain.Empty; // the trailing chain's (maxPositive, minNegative) form
        var chainHasCommittedContent = true; // whether the trailing chain contains committed boxes
        if (nodeDisplay is DisplayType.Flex or DisplayType.InlineFlex)
            contentH = FlexEngine.LayoutFlex(node, contentX, contentY, contentW, knownContentH, viewportWidth, viewportHeight);
        else if (nodeDisplay == DisplayType.Table)
            contentH = TableEngine.LayoutTable(node, contentX, contentY, contentW, viewportWidth, viewportHeight,
                percentHeight ? heightBasis : 0f); // §10.5: the table's percentage height basis
        else
        {
            // §9.5: a line box too small for a word beside a float moves below it, and the lines
            // after it follow. Only the line-box path can do that.
            if (!establishesBfc && node.Children.Count == 0 && bfcFloats is { Count: > 0 } beside &&
                HasTooNarrowBand(node, beside, contentX, contentY, flowW))
                Parser.MoveOwnTextIntoChild(node);
            // Float context: a BFC-establishing block (or the root, when no ambient context was
            // passed) owns a fresh list; a normal block threads its ancestor BFC's list so floats
            // declared inside it escape into that context rather than being contained here.
            var ownsFloatContext = establishesBfc || bfcFloats is null;
            // The root's initial containing block has the viewport height even when the root's
            // own height is auto. Its percentage-height children (notably body) need that size.
            var childContainingH = IsRootBox(node) && !hasExplicitH ? viewportHeight : knownContentH;
            // The document root is a block-formatting-context boundary: a top margin on BODY
            // (or any first child) must push the content down the canvas, not collapse through
            // the root and escape above the viewport.
            var childBfc = establishesBfc || IsRootBox(node);
            // §11.1.1 for 'auto': the vertical bar appears only once the content overflows the
            // fixed height; the content is then laid out again beside the bar's gutter (as
            // browsers do), so it neither paints under the bar nor reads as a sideways overflow.
            var mayGrowVerticalBar = node.GetOverflow() == OverflowType.Auto && hasExplicitH &&
                node.TagName is not ("HTML" or "BODY") && contentW > ScrollGutter;
            for (var pass = 0; ; pass++)
            {
                var floatCtx = ownsFloatContext ? new List<ActiveFloat>() : bfcFloats!;
                contentH = LayoutChildrenImpl(node.Children, contentX, contentY, flowW, viewportWidth, viewportHeight,
                    childContainingH, border.Top + padding.Top, childBfc, floatCtx, ownsFloatContext,
                    out trailingMargin, out trailingChain, out chainHasCommittedContent,
                    nodeDisplay == DisplayType.ListItem ? node.InsideMarkerIndent() : 0f);
                if (pass > 0 || !mayGrowVerticalBar || !ownsFloatContext) break;
                var extent = ScrollableExtent(node);
                var naturalRight = extent?.Right ?? contentX;
                var naturalBottom = extent?.Bottom ?? contentY;
                var sideways = naturalRight - contentX > contentW;
                if (MathF.Max(contentH, naturalBottom - contentY) <= knownContentH - (sideways ? ScrollGutter : 0f)) break;
                flowW = contentW - ScrollGutter;
            }
        }

        // Block elements with no children but own text (e.g. <label>, <p>, <h1>):
        node.OwnTextWidth = 0f;
        if (contentH == 0 && !string.IsNullOrEmpty(node.DisplayText))
        {
            using var font = TextMeasure.CreateFont(node);
            var ws = node.GetWhiteSpace();
            var lh = node.GetLineHeight(node.GetFontSize());
            // An 'inside' list marker consumes first-line width the wrap must respect, or the
            // laid-out line count diverges from what the painter draws (§12.5.1).
            var markerIndent = nodeDisplay == DisplayType.ListItem ? node.InsideMarkerIndent() : 0f;
            // §9.5: a block's own text flows around the floats of its formatting context like
            // any line box — each line takes the band the floats leave it. Wrapping at the full
            // width put 'X X' on a line a right float narrowed to 2em (inline-formatting-
            // context-009). The painter reads the same bands from LineBands.
            List<(float X, float Width)>? textBands = null;
            if (!establishesBfc && bfcFloats is { Count: > 0 } textFloats && markerIndent == 0f)
            {
                var (bx, bw) = AvailableBand(textFloats, contentY, Math.Max(lh, 1f), contentX, flowW);
                textBands = LineBandsFor(textFloats, bx, contentY, lh, contentX, flowW, bw);
            }
            // §16.1: the first line is 'text-indent' narrower (wider, when negative); the
            // painter shifts it by the same amount. A huge negative indent therefore holds the
            // whole paragraph on one line, off to the left (text-indent-010..014). Under
            // 'direction: rtl' the indent is taken from the right (start) edge: the band keeps
            // its left edge and loses the indent at its right, which is where the painter's
            // start-aligned rtl line ends (text-indent-rtl-001/002).
            var ownIndent = node.GetTextIndent(flowW, node.GetFontSize());
            if (ownIndent != 0f && markerIndent == 0f)
            {
                textBands ??= [(contentX, flowW), (contentX, flowW)];
                textBands[0] = (textBands[0].X, Math.Max(0f, textBands[0].Width - ownIndent));
            }
            node.LineBands = textBands?.Select(b => (b.X - contentX, b.Width)).ToList();
            // A ::first-line 'text-transform' re-breaks the first line (uppercase is wider).
            var lines = TextMeasure.WrapTextWithFirstLine(node.RenderedText(), FirstLineTransform(node), node.GetLanguage(),
                Math.Max(flowW - markerIndent, 1f), font, ws, lh, textBands?.Select(b => b.Width).ToList(), node);
            contentH = lines.Sum(l => l.Height);
            node.OwnTextWidth = lines.Count == 0 ? 0f : lines.Max(l => l.Width) + markerIndent;
            // §5.12.1: a ::first-line background paints the first line's band. This own-text path
            // never runs LayoutInlineRun, which is where that band's edges are normally recorded,
            // so a block whose content is folded own text (no element children — c25-pseudo-elmnt-
            // 000's <p>s) painted its first-line colour but no background (white on white). Record
            // the edges here with the same semantics: the band the first line wrapped against and
            // the line's inline content extent. Scoped to nodes a ::first-line rule actually
            // targets, so list-marker placement (FirstLineBand reads FirstLineEdges before
            // LineBands) is untouched for every other own-text block.
            if (lines.Count > 0 && node.FirstLineStyles is { Count: > 0 })
            {
                var bandLeft = textBands is { Count: > 0 } firstBand ? firstBand[0].X - contentX : 0f;
                var bandRight = textBands is { Count: > 0 } secondBand ? secondBand[0].X - contentX + secondBand[0].Width : flowW;
                var contentLeft = bandLeft + markerIndent + ownIndent;
                // The band is the first line's inline CONTENT AREA — §5.12.1 treats ::first-line
                // like an inline box around the line's text (c25's reference paints a span
                // background) — not the line box: with a line-height above the font's content
                // area, a line-box band paints fringes outside the text, which the red-counting
                // diagnostics read as failure red (first-line-pseudo-014/015). The vertical
                // geometry mirrors InlineContentArea exactly (content area centred in the line
                // box by half the leading), so the band rasterizes like the reference span's
                // fragment. BoxTop carries the band top because PaintFirstLineBackground reads
                // the rect top from BoxTop; Top stays the line top for marker placement.
                var lineNode = FirstLineTextNode(node) ?? node;
                var (ascent, descent) = ContentAreaMetrics(lineNode);
                var bandHeight = ascent + descent;
                var bandTop = (lines[0].Height - bandHeight) / 2f;
                node.FirstLineEdges = new LineEdges(bandLeft, bandRight, contentLeft,
                    contentLeft + lines[0].Width, 0f, bandHeight, lines[0].Ascent, bandTop);
            }
        }

        // Parent–last-child margin collapse-through (CSS 2.1 §8.3.1): when this block has no
        // bottom border/padding, an auto height, and is not a block formatting context, the last
        // in-flow child's bottom margin collapses with this block's own bottom margin (propagating
        // out) rather than adding to the content height. Otherwise it stays inside the content.
        // The decision is final only once min/max-height have run (below): a candidate whose
        // height they change keeps the margin inside.
        // The candidate test reads the CHAIN, not its value: a chain whose members cancel out
        // (1em with -1em) still carries both members to collapse with this box's own bottom
        // margin and onward (§8.3.1: the collapsed margin is max(positives) + min(negatives) over
        // ALL the adjoining margins) — dropping it at value 0 left the -1em out of the outer
        // chain (margin-collapse-128/135: a bordered box of empty children grew 1em tall).
        var collapseThroughCandidate = trailingChain != MarginChain.Empty && padding.Bottom == 0f && border.Bottom == 0f
            && node.IsAutoHeight() && !establishesBfc
            // §8.3.1: the root element's margins do not collapse, so the body's bottom margin is
            // part of the root's height — a negative one shortens it (background-bg-pos-205).
            && !IsRootBox(node);
        // When the whole content self-collapsed into one chain (§8.3.1) and that chain escaped
        // through this box's TOP (no top border/padding, not a BFC: the first child's margins
        // adjoin this box's top margin), it is already spent above the box and must not open a
        // second gap inside it. Behind a top boundary the chain stays inside and is part of
        // the content height (§10.6.3/§10.6.7: "the bottom edge of the bottom (possibly
        // collapsed) margin of its last in-flow child"): an 'overflow: hidden' box holding only
        // empty blocks with 100px margins is 100px tall (margin-collapse-through-percentage-
        // height-block). A bordered box whose empty children's margins collapse to 1em + -1em
        // still renders its borders alone (margin-collapse-128).
        var chainStayedInside = chainHasCommittedContent || border.Top + padding.Top != 0f ||
                                establishesBfc || IsRootBox(node);
        if (!collapseThroughCandidate && chainStayedInside)
            // §10.6.3: the auto height reaches the bottom edge of the last child's (possibly
            // collapsed) bottom margin — and a height is never negative: a net-negative chain
            // inside a bordered box (an empty child with 'margin-bottom: -10em') leaves the box
            // with a zero content height, its borders touching (height-114).
            contentH = MathF.Max(0f, contentH + trailingMargin);

        // Explicit height overrides — respect box-sizing: border-box.
        // NOT for a CSS table box: §17.5.3 makes the specified height a MINIMUM the row stretch
        // inside LayoutTable already applies, and the caption (§17.4, in the wrapper) adds on
        // top — clamping to the explicit height cut the caption band out of the wrapper's flow
        // height and pulled following content up over the table (fixed-table-layout-002a).
        // Natural horizontal content extent (§11.1.1 overflow): the widest laid-out child box
        // against the constrained width. A nowrap text line's own overflow is not tracked here —
        // the corpus's scroll cases scroll laid-out block children.
        var naturalW = 0f;
        var scrollContentH = contentH;
        if (node.GetOverflow() is OverflowType.Scroll or OverflowType.Auto or OverflowType.Hidden && ScrollableExtent(node) is var (extentR, extentB))
        {
            // A scroll container's scrollable area spans its descendants as painted —
            // relatively positioned ones included (position-relative-034: a span shifted
            // 'left: 200px' out of an 'overflow: auto' box must be scrollable into view).
            naturalW = extentR - contentX;
            scrollContentH = MathF.Max(contentH, extentB - contentY);
        }
        else
            foreach (var child in node.Children)
            {
                // §11.1.1's clip exception runs both ways: a box whose containing block is an
                // ancestor of this one (an abspos child of a scroll box, abspos-overflow-001..009)
                // escapes the clip and does not scroll with it, so it widens no scrollable area —
                // the same out-of-flow rule ScrollableExtent applies. Its box may still carry the
                // previous pass's geometry here, so the read would not even be consistent.
                if (child.GetPosition() is PositionType.Absolute or PositionType.Fixed) continue;
                naturalW = MathF.Max(naturalW, child.Box.MarginBox.Right - contentX);
            }
        if (naturalW <= 0f) naturalW = contentW;

        // §17.5.3: a table's specified height is a MINIMUM. LayoutTable stretches its rows to
        // it, but a table whose only content is its own text has no rows to stretch: the
        // height was dropped, so a 'display: table; height: 2em' box with one nbsp was one
        // line tall (inline-table-zorder-001-ref).
        if (hasExplicitH && node.GetDisplay() is DisplayType.Table or DisplayType.InlineTable &&
            !node.Children.Any(c => !c.TagName.StartsWith('#')) &&
            !(RawStyle(node, "height")?.Trim().EndsWith('%') ?? false))
        {
            var minTableH = isBorderBox
                ? Math.Max(0f, explicitH - border.Top - border.Bottom - padding.Top - padding.Bottom)
                : explicitH;
            contentH = Math.Max(contentH, minTableH);
        }

        if (hasExplicitH && node.GetDisplay() is not (DisplayType.Table or DisplayType.InlineTable))
        {
            var clampedH = isBorderBox
                ? Math.Max(0f, explicitH - border.Top - border.Bottom - padding.Top - padding.Bottom)
                : explicitH;

            // Per-element overflow scroll: track natural content vs. constrained extent on
            // both axes (the vertical axis was the only one tracked; the background-attachment
            // scroll corpus scrolls horizontally too). 'hidden' is programmatically scrollable
            // via scrollTop/scrollLeft without displaying scrollbars (§11.1.1 / CSSOM View).
            var overflow = node.GetOverflow();
            // The scrollport is the content area minus each shown bar's gutter (§11.1.1), so
            // scrolling to the end brings the content's far edge out from under the bars.
            var (portW, portH) = Scrollport(overflow, alwaysScrollbars, contentW, clampedH, naturalW, scrollContentH, flowW);
            if ((overflow is OverflowType.Scroll or OverflowType.Auto or OverflowType.Hidden) && (scrollContentH > portH || naturalW > portW))
            {
                var ss = node.ScrollState ?? new ElementScrollState();
                ss.ContentHeight = scrollContentH;
                ss.ContainerHeight = portH;
                ss.ContentWidth = naturalW;
                ss.ContainerWidth = portW;
                node.ScrollState = ss;
            }
            else
            {
                node.ScrollState = null;
            }

            contentH = clampedH;
        }
        else
        {
            // aspect-ratio: derive height from width when no explicit height
            var ar = node.GetAspectRatio();
            if (ar > 0)
                contentH = contentW / ar;

            // Horizontal-only overflow with an auto height: the box's height grows to fit the
            // content, so only the width axis can overflow.
            var overflow = node.GetOverflow();
            var portW = alwaysScrollbars ? flowW : contentW;
            var sideways = (overflow is OverflowType.Scroll or OverflowType.Auto or OverflowType.Hidden) && naturalW > portW;
            if (sideways)
            {
                var ss = node.ScrollState ?? new ElementScrollState();
                ss.ContentWidth = naturalW;
                ss.ContainerWidth = portW;
                node.ScrollState = ss;
            }
            else
            {
                node.ScrollState = null;
            }
            // A shown horizontal bar takes its gutter from the height (§11.1.1); with an auto
            // height the box grows to keep its content clear of it (max-height-107's reference
            // reserves exactly that: a 200px box plus its bar). 'scroll' always shows the bar.
            if ((alwaysScrollbars || sideways && overflow == OverflowType.Auto) && node.TagName is not ("HTML" or "BODY"))
                contentH += ScrollGutter;
        }

        // A replaced box's height is the image's (or the ratio-derived) one — it has no in-flow
        // content to measure, so the child/text-derived height above does not apply to it.
        if (replaced.HasValue) contentH = replaced.Value.Height;
        else if (control is { } sized && !hasExplicitH && (node.TagName != "BUTTON" || node.Children.Count == 0)) contentH = sized.Height;
        else if (DefaultObjectHeight(node, heightBasis, viewportWidth) is { } frameH) contentH = frameH;

        // CSS 2.1 §10.7: clamp the resolved height to min-height/max-height. Percentages resolve
        // against the containing block height; when that is auto (parentContentHeight == 0) an
        // unresolvable percentage max-height computes to 'none' and min-height to 0.
        var unclampedH = contentH;
        var maxH = node.GetMaxHeight(heightBasis, fontSize);
        if (maxH < float.PositiveInfinity && !(IsPercentValue(node, "max-height") && heightBasis <= 0f))
        {
            var maxContent = isBorderBox
                ? Math.Max(0f, maxH - border.Top - border.Bottom - padding.Top - padding.Bottom) : maxH;
            if (contentH > maxContent) contentH = maxContent;
        }
        var minH = node.GetMinHeight(heightBasis, fontSize);
        if (minH > 0f && !(IsPercentValue(node, "min-height") && heightBasis <= 0f))
        {
            var minContent = isBorderBox
                ? Math.Max(0f, minH - border.Top - border.Bottom - padding.Top - padding.Bottom) : minH;
            if (contentH < minContent) contentH = minContent;
        }

        // A max-height cut on an auto-height scroll container leaves the natural content
        // taller than the clamped box — vertical overflow the auto-height branch above could
        // not know about (its height grew to fit, so it tracks only the width axis). The clamp
        // runs after that branch, so the vertical scroll state is computed here against the
        // clamped height (§11.1.1): the box scrolls to its natural content extent, with the
        // same Scrollport the explicit-height branch uses. The width tracking (or the null the
        // non-sideways branch set) stays as the auto-height branch left it.
        var clampedOverflow = node.GetOverflow();
        if (clampedOverflow is OverflowType.Scroll or OverflowType.Auto or OverflowType.Hidden
            && scrollContentH > contentH)
        {
            var (_, portH2) = Scrollport(clampedOverflow, alwaysScrollbars, contentW, contentH, naturalW, scrollContentH, flowW);
            var ss = node.ScrollState ?? new ElementScrollState();
            ss.ContentHeight = scrollContentH;
            ss.ContainerHeight = portH2;
            node.ScrollState = ss;
        }

        // §8.3.1 (CSS 2.2 "Collapsing margins", change s.8.3.1c): a non-zero computed
        // 'min-height' that RAISES the auto height separates the last in-flow child's bottom
        // margin from this box's: the bottom border edge is no longer at the content's end, so
        // the child's margin stays inside — neither escaping below the box nor growing it past
        // the clamped height (min-height-separates-margin, margin-collapse-min-height-001: a
        // 550px margin under 'min-height: 100px' leaves the box 100px tall and the following
        // box directly below it).
        // 'max-height' does NOT: §8.3.1 asks only for an 'auto' COMPUTED height, which a
        // max-height cut leaves in place, so the child's bottom margin still collapses through
        // the capped box (margin-collapse-038: a 300px child with a 100px bottom margin under
        // 'max-height: 99px' gives a 199px-tall bordered grandparent). Chrome and Firefox
        // separate here as well (WPT max-height-separates-margin) — that test and -038 are
        // mutually exclusive, and the CSS 2.1 text sides with -038.
        var effectiveBottomChain = MarginChain.Of(margin.Bottom);
        if (collapseThroughCandidate && contentH <= unclampedH + 0.01f)
            effectiveBottomChain += trailingChain;
        var effectiveBottomMargin = effectiveBottomChain.Value;

        margin.Bottom = effectiveBottomMargin;
        node.CollapseShiftApplied = 0; // a fresh Box invalidates any prior self-collapse anchoring
        node.Box = new BoxDimensions
        {
            ContentBox = new SKRect(contentX, contentY, contentX + contentW, contentY + contentH),
            Padding = padding,
            Border = border,
            Margin = margin,
        };

        var totalH = margin.Top + border.Top + padding.Top
                   + contentH
                   + padding.Bottom + border.Bottom + effectiveBottomMargin;
        return (totalH, effectiveBottomChain);
    }

    /// <summary>Measure a nested flex item's content at its available width before final placement.</summary>
    internal static float MeasureBlockHeight(LayoutNode node, float availableWidth,
        float viewportWidth, float viewportHeight)
        => LayoutBlock(node, 0f, 0f, availableWidth, viewportWidth, viewportHeight).Height;

    /// <summary>
    /// Lays out children of a block container.
    /// Consecutive inline/inline-block children are grouped into inline formatting contexts.
    /// Vertical margins between adjacent block children are collapsed (CSS 2.1 §8.3.1).
    /// Returns total content height consumed.
    /// </summary>
    /// <summary>
    /// CSS 2.1 §10.3.2 / §10.6.2 — the used content size of a REPLACED box (an <c>&lt;img&gt;</c>,
    /// or an <c>&lt;object&gt;</c> that decoded an image). An 'auto' dimension takes the intrinsic
    /// one, and when only one of width/height is specified the other is derived from the intrinsic
    /// ratio. Returns null for a non-replaced box, whose size comes from its content instead.
    /// <para>Only the inline path used to consult the intrinsic size, so a replaced box that was
    /// block-level, floated or absolutely positioned filled its container horizontally (or
    /// shrink-to-fit) and collapsed to zero height — it has no children to measure. §9.7 makes a
    /// floated or absolutely positioned image block-level, so all three paths need this.</para>
    /// </summary>
    /// <summary>A replaced box whose content is a bitmap: an IMG, a loaded OBJECT, or a
    /// ::before/::after box generated by 'content: url(...)' (§12.2) that fetched its image
    /// at parse time. A url() token inside a mixed content list is its own #pseudo-image box
    /// (§12.2's &lt;uri&gt; is a replaced inline box wherever it appears), so every #pseudo
    /// replacement takes this path. An <c>&lt;svg&gt;</c> root is replaced too (CSS 2.1 §9.2.2,
    /// §10.3.2): the parser hands it its width/height attributes as presentational hints, so
    /// both dimensions read as specified here, and an inline-level svg sits on its line like
    /// an image, its bottom margin edge on the baseline (§10.8).</summary>
    internal static bool IsReplacedImage(LayoutNode node) =>
        node.TagName == "IMG" ||
        // HTML §4.12.5: a canvas is a replaced element whose intrinsic size is its bitmap's.
        node.TagName == "CANVAS" ||
        // HTML §4.8.9: a video is a replaced element whose intrinsic size is its width/height
        // attributes' (300x150 by default).
        node.TagName == "VIDEO" ||
        node.TagName == "SVG" ||
        // §9.2.2: a frame is inline by default; it stands on the baseline like an image.
        node.TagName == "IFRAME" ||
        // An <object> whose data loaded as a bitmap, an SVG document (ruling 12, batch 7) or a page.
        (node.TagName == "OBJECT" && (node.Image != null || node.Vector != null || node.ChildPage != null)) ||
        (node.Image != null && node.TagName.StartsWith("#pseudo", StringComparison.Ordinal));

    /// <remarks>The result is the CONTENT size: under 'box-sizing: border-box' the borders and
    /// padding are already taken out of a specified width, height or limit.</remarks>
    internal static (float Width, float Height)? TryResolveReplacedSize(
        LayoutNode node, float cbWidth, float cbHeight, float viewportHeight)
    {
        if (!IsReplacedImage(node)) return null;

        // The width/height content attributes are captured as the intrinsic size (Parser), so this
        // covers both a real bitmap and an attribute-declared size; CSS width/height still wins.
        float iw = node.IntrinsicWidth > 0 ? node.IntrinsicWidth : node.Image?.Width ?? 0f;
        float ih = node.IntrinsicHeight > 0 ? node.IntrinsicHeight : node.Image?.Height ?? 0f;

        // HTML §4.8.9: a video shows its poster before (or instead of) a frame, and with no
        // width/height content attributes its intrinsic size is the poster's — the 300x150
        // default object size only applies when there is no poster either. The parser seeds
        // VIDEO's intrinsic size with that default, so the poster has to be preferred here.
        if (node.TagName == "VIDEO" && node.Image is not null &&
            !node.Attributes.ContainsKey("width") && !node.Attributes.ContainsKey("height"))
        {
            iw = node.Image.Width;
            ih = node.Image.Height;
        }

        // A SPECIFIED length is used as-is, 0 included: reading width:0/height:0 back as 0 conflated
        // it with 'auto' and fell through to the intrinsic size, so a 1x1 image sized to nothing
        // still painted its pixel (empty-cells-007/008). A percentage with no containing-block
        // width to resolve against computes to 'auto' (§10.3.2).
        var rawW = RawStyle(node, "width")?.Trim();
        var hasSpecW = !node.IsAutoWidth() && !(rawW?.EndsWith('%') == true && cbWidth <= 0f);
        var (edgesW, edgesH) = BorderBoxEdges(node, cbWidth);
        var specW = hasSpecW ? Math.Max(0f, node.GetWidth(cbWidth) - edgesW) : 0f;
        var rawH = RawStyle(node, "height")?.Trim();
        // §10.5: the containing block of an absolutely positioned box always has a height, 0 included.
        var hasSpecH = !node.IsAutoHeight() && !(rawH?.EndsWith('%') == true && cbHeight <= 0f &&
            node.GetPosition() is not (PositionType.Absolute or PositionType.Fixed));
        var specH = hasSpecH ? Math.Max(0f, node.GetHeight(cbHeight, 0, viewportHeight) - edgesH) : 0f;

        if (node.Image is null && node.Vector is { } vector)
            return ResolveVectorSize(node, vector.IntrinsicWidth, vector.IntrinsicHeight, vector.Ratio,
                hasSpecW, specW, hasSpecH, specH, cbWidth, cbHeight);
        // §10.3.2, §10.6.2: a nested page has no intrinsic size and no ratio.
        if (node.TagName == "IFRAME" || node is { TagName: "OBJECT", Image: null, ChildPage: not null })
            return ResolveVectorSize(node, null, null, null, hasSpecW, specW, hasSpecH, specH, cbWidth, cbHeight);
        // An inline <svg> root is the same kind of replaced element as an SVG image: its
        // intrinsic width, height and ratio come from its own width/height/viewBox attributes
        // (§10.3.2, §10.6.2; SVG 1.1 §7.12), each of which may be missing.
        if (node.TagName == "SVG" && node.Image is null)
        {
            var (svgW, svgH, svgRatio) = SvgRootIntrinsics(node);
            return ResolveVectorSize(node, svgW, svgH, svgRatio,
                hasSpecW, specW, hasSpecH, specH, cbWidth, cbHeight);
        }

        float w, h;
        if (hasSpecW && hasSpecH) (w, h) = (specW, specH);
        else if (hasSpecW) (w, h) = (specW, iw > 0 && ih > 0 ? specW * ih / iw : ih);
        else if (hasSpecH) (w, h) = (iw > 0 && ih > 0 ? specH * iw / ih : iw, specH);
        else (w, h) = (iw, ih);
        return ConstrainReplaced(node, w, h, hasSpecW && hasSpecH, cbWidth, cbHeight,
                                 iw > 0 && ih > 0 ? ih / iw : 0f);
    }

    /// <summary>What a specified width and height include besides the content: the borders and padding
    /// under 'box-sizing: border-box', otherwise nothing.</summary>
    private static (float Width, float Height) BorderBoxEdges(LayoutNode node, float cbWidth)
    {
        if (node.Style.GetPropertyValueSafe("box-sizing") != "border-box") return default;
        var border = node.GetBorderWidth();
        var padding = node.GetPadding(cbWidth, 0, node.GetFontSize());
        return (border.Left + border.Right + padding.Left + padding.Right,
                border.Top + border.Bottom + padding.Top + padding.Bottom);
    }

    /// <summary>§10.3.2 and §10.6.2 for a vector image, whose intrinsic width, height and ratio
    /// may each be missing (an SVG's absolute <c>width</c>/<c>height</c>, and the ratio of those
    /// or of its viewBox). With 'width' auto: the used height times the ratio when 'height' is
    /// specified; else the intrinsic width; else the intrinsic height times the ratio; with only a
    /// ratio, the width a non-replaced block would take in the containing block (the spec's
    /// "should" reading; 300px when that width depends on this box); else 300px. With 'height'
    /// auto: the intrinsic height when 'width' is auto too; else the used width over the ratio;
    /// else the intrinsic height; else 150px. §10.4's table keeps the ratio only for a box that
    /// has one; without it min/max clamp each axis on its own (visudet/replaced-elements-*).</summary>
    private static (float Width, float Height) ResolveVectorSize(LayoutNode node,
        float? iw, float? ih, float? intrinsicRatio,
        bool hasSpecW, float specW, bool hasSpecH, float specH, float cbWidth, float cbHeight)
    {
        var ratio = intrinsicRatio is { } r && r > 0f && float.IsFinite(r) ? r : (float?)null;
        const float defaultW = 300f, defaultH = 150f;

        float w, h;
        if (hasSpecW && hasSpecH) (w, h) = (specW, specH);
        else if (hasSpecW) (w, h) = (specW, ratio is { } r1 ? specW / r1 : ih ?? defaultH);
        else if (hasSpecH) (w, h) = (ratio is { } r2 ? specH * r2 : iw ?? defaultW, specH);
        else
        {
            if (iw is { } w0) w = w0;
            else if (ih is { } h0 && ratio is { } r3) w = h0 * r3;
            else if (ratio is not null && cbWidth > 0f)
            {
                var fs = node.GetFontSize();
                var border = node.GetBorderWidth();
                var padding = node.GetPadding(cbWidth, 0, fs);
                var outside = border.Left + border.Right + padding.Left + padding.Right
                    + (node.IsAutoMarginLeft() ? 0f : node.GetMarginLeft(total: cbWidth, size: fs))
                    + (node.IsAutoMarginRight() ? 0f : node.GetMarginRight(total: cbWidth, size: fs));
                w = Math.Max(0f, cbWidth - outside);
            }
            else w = defaultW;
            h = ih ?? (ratio is { } r4 ? w / r4 : defaultH);
        }
        return ConstrainReplaced(node, w, h, (hasSpecW && hasSpecH) || ratio is null, cbWidth, cbHeight,
                                 ratio is { } r5 ? 1f / r5 : 0f);
    }

    /// <summary>The intrinsic dimensions of an inline <c>&lt;svg&gt;</c> root (SVG 1.1 §7.12,
    /// "Intrinsic sizing properties of the viewport of SVG content"): an absolute 'width' or
    /// 'height' attribute is an intrinsic dimension, a percentage or a missing one is none; the
    /// ratio is the two absolute dimensions' when both are there, else the viewBox's. With none
    /// of them §10.3.2 and §10.6.2 fall back to 300x150 (absolute-replaced-width-032); with only
    /// a viewBox the width is the containing block's and the height follows the ratio
    /// (inline-svg-100-percent-in-body: 'height="100%"' of an auto-height body is 'auto').</summary>
    internal static (float? Width, float? Height, float? Ratio) SvgRootIntrinsics(LayoutNode node)
    {
        node.Attributes.TryGetValue("width", out var rawW);
        node.Attributes.TryGetValue("height", out var rawH);
        var w = SvgAbsoluteLength(rawW);
        var h = SvgAbsoluteLength(rawH);
        float? ratio = w is > 0f && h is > 0f ? w / h : null;
        if (ratio is null && node.Attributes.TryGetValue("viewBox", out var viewBox))
        {
            var parts = viewBox.Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 4
                && float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var vw)
                && float.TryParse(parts[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var vh)
                && vw > 0f && vh > 0f)
                ratio = vw / vh;
        }
        return (w, h, ratio);
    }

    /// <summary>An SVG length attribute as CSS pixels when it is absolute (a bare number or an
    /// absolute unit); null when it is missing, a percentage or unparsable.</summary>
    private static float? SvgAbsoluteLength(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        value = value.Trim();
        if (value.EndsWith('%')) return null;
        foreach (var (unit, factor) in SvgAbsoluteUnits)
            if (value.EndsWith(unit, StringComparison.OrdinalIgnoreCase))
                return float.TryParse(value[..^unit.Length], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var n) && n >= 0f ? n * factor : null;
        return float.TryParse(value, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var plain) && plain >= 0f ? plain : null;
    }

    private static readonly (string Unit, float Factor)[] SvgAbsoluteUnits =
        [("px", 1f), ("pt", 4f / 3f), ("pc", 16f), ("in", 96f), ("cm", 96f / 2.54f), ("mm", 96f / 25.4f)];

    /// <summary>The root element's box, whatever the document language calls it (an XML document's
    /// own root contains its children's margins too: background-20.xml).</summary>
    private static bool IsRootBox(LayoutNode node) => node.TagName == "HTML" || node.Parent is null && !node.TagName.StartsWith('#');

    /// <summary>§10.6.2, last rule: a replaced element with no intrinsic height and no intrinsic
    /// ratio whose 'height' computes to 'auto' is as tall as the largest 2:1 rectangle no taller
    /// than 150px and no wider than the device. An <c>&lt;iframe&gt;</c> is such an element (its
    /// nested document is not its content), and a percentage height whose containing block's
    /// height is not specified computes to 'auto' (§10.5): <c>&lt;iframe height="50%"&gt;</c> in an
    /// auto-height block is 150px tall, not the 0px of its absent in-flow content
    /// (block-replaced-height-007, float-replaced-height-007). Null when the box is not such an
    /// element or its height is specified.</summary>
    internal static float? DefaultObjectHeight(LayoutNode node, float heightBasis, float viewportWidth)
    {
        if (node.TagName != "IFRAME") return null;
        var auto = node.IsAutoHeight() || (IsPercentValue(node, "height") && heightBasis <= 0f);
        return auto ? Math.Min(150f, viewportWidth > 0f ? viewportWidth / 2f : 150f) : null;
    }

    /// <summary>§10.4's table for replaced elements: min/max-width and min/max-height constrain
    /// the tentative size, keeping the intrinsic ratio when either dimension was 'auto' (with
    /// both specified each axis clamps on its own). Replaced sizing ignored them, so
    /// 'width: 12.5em; max-width: 6.25em; height: auto' drew a 200px image instead of 100px
    /// (inline-replaced-height-010). Percentages without a containing-block size are 'none'
    /// (max) or 0 (min).</summary>
    private static (float Width, float Height) ConstrainReplaced(
        LayoutNode node, float w, float h, bool bothSpecified, float cbWidth, float cbHeight,
        float ratio = 0f)
    {
        var fs = node.GetFontSize();
        var (edgesW, edgesH) = BorderBoxEdges(node, cbWidth);
        float Limit(string prop, float basis, float none, float value, float edges) =>
            IsPercentValue(node, prop) && basis <= 0f ? none : edges > 0f ? Math.Max(0f, value - edges) : value;
        var maxW = Limit("max-width", cbWidth, float.PositiveInfinity, node.GetMaxWidth(cbWidth, fs), edgesW);
        var minW = Limit("min-width", cbWidth, 0f, node.GetMinWidth(cbWidth, fs), edgesW);
        var maxH = Limit("max-height", cbHeight, float.PositiveInfinity, node.GetMaxHeight(cbHeight, fs), edgesH);
        var minH = Limit("min-height", cbHeight, 0f, node.GetMinHeight(cbHeight, fs), edgesH);
        maxW = Math.Max(maxW, minW);
        maxH = Math.Max(maxH, minH);
        if (float.IsPositiveInfinity(maxW) && minW <= 0f && float.IsPositiveInfinity(maxH) && minH <= 0f)
            return (w, h);
        // The height:width ratio the table preserves: the tentative size's own, or — when that
        // collapsed to 0 ('width: 0; height: auto; min-width: 6.25em') — the intrinsic one, so a
        // zero-sized image grows back to its shape (inline-replaced-height-011/width-017).
        var r = w > 0f && h > 0f ? h / w : ratio;
        if (bothSpecified || r <= 0f)
            return (Math.Clamp(w, minW, maxW), Math.Clamp(h, minH, maxH));

        var wBig = w > maxW; var wSmall = w < minW;
        var hBig = h > maxH; var hSmall = h < minH;
        if (wBig && hBig)
            return maxW / w <= maxH / h
                ? (maxW, Math.Max(minH, maxW * r))
                : (Math.Max(minW, maxH / r), maxH);
        // Both too small: grow along whichever minimum needs the larger scale — the height's
        // when minH reaches past minW at this ratio (minW/w <= minH/h, also defined at 0).
        if (wSmall && hSmall)
            return minH >= minW * r
                ? (Math.Min(maxW, minH / r), minH)
                : (minW, Math.Min(maxH, minW * r));
        if (wSmall && hBig) return (minW, maxH);
        if (wBig && hSmall) return (maxW, minH);
        if (wBig) return (maxW, Math.Max(maxW * r, minH));
        if (wSmall) return (minW, Math.Min(minW * r, maxH));
        if (hBig) return (Math.Max(maxH / r, minW), maxH);
        if (hSmall) return (Math.Min(minH / r, maxW), minH);
        return (w, h);
    }

    /// <summary>Exposed for FlexEngine to lay out flex item children.</summary>
    internal static float LayoutChildrenPublic(
        List<LayoutNode> children,
        float contentX, float contentY,
        float contentW,
        float viewportWidth, float viewportHeight,
        float parentContentHeight = 0)
        => LayoutChildren(children, contentX, contentY, contentW, viewportWidth, viewportHeight, parentContentHeight);

    /// <summary>
    /// True when the node establishes a new block formatting context (CSS 2.1 §9.4.1): floats,
    /// absolutely-positioned boxes, non-block block containers (inline-block, table-cell, flex),
    /// and elements with overflow other than visible. A BFC's contents (including child margins)
    /// do not collapse with margins outside it.
    /// </summary>
    private static bool EstablishesBlockFormattingContext(LayoutNode node)
    {
        if (node.GetFloat() != FloatType.None) return true;
        var pos = node.GetPosition();
        if (pos == PositionType.Absolute || pos == PositionType.Fixed) return true;
        if (node.GetOverflow() != OverflowType.Visible) return true;
        var display = node.GetDisplay();
        if (display is DisplayType.InlineBlock or DisplayType.Flex or DisplayType.InlineFlex
            or DisplayType.TableCell or DisplayType.Table or DisplayType.InlineTable) return true;
        // display: flow-root explicitly establishes a BFC (it maps to Block in GetDisplay).
        if (RawStyle(node, "display") == "flow-root") return true;
        return false;
    }

    /// <summary>Reads a raw style value (override first, then declared) for a property.</summary>
    private static string? RawStyle(LayoutNode node, string prop)
        => node.TryResolveStyle(prop, out var ov) ? ov : node.Style.GetPropertyValueSafe(prop);

    /// <summary>True when the property's value is a percentage (e.g. "100%").</summary>
    private static bool IsPercentValue(LayoutNode node, string prop)
        => RawStyle(node, prop)?.TrimEnd().EndsWith("%") == true;

    /// <summary>
    /// The margin that collapses outward at a block's TOP edge (CSS 2.1 §8.3.1): the block's own
    /// margin-top collapsed with the effective top margins of its first in-flow block children,
    /// following the chain as long as each block has no top border/padding and establishes no block
    /// formatting context. Stops at a border/padding/BFC boundary, or when the first in-flow child
    /// is inline (non-empty text or inline-level box) — either of which contains the margin.
    /// <para>Percentage margins resolve against <paramref name="cbWidth"/> (the parent content
    /// width); descendant percentages reuse it as an approximation since the true per-level
    /// containing-block width isn't known before layout.</para>
    /// </summary>
    private static MarginChain GetEffectiveTopMarginChain(LayoutNode node, float cbWidth,
                                                          ClearanceProbe? probe = null)
    {
        var fontSize = node.GetFontSize();
        var ownTop = MarginChain.Of(node.GetMarginTop(total: cbWidth, size: fontSize));

        if (node.GetDisplay() is not (DisplayType.Block or DisplayType.ListItem)) return ownTop;
        if (EstablishesBlockFormattingContext(node)) return ownTop;
        var padding = node.GetPadding(cbWidth, 0, fontSize);
        var border = node.GetBorderWidth();
        if (padding.Top != 0f || border.Top != 0f) return ownTop;

        return ownTop + FirstInFlowSiblingChain(node, cbWidth,
            probe is { } p ? p with { Prefix = p.Prefix + ownTop } : null);
    }

    /// <summary>The first in-flow block descendant on <paramref name="node"/>'s top margin chain
    /// (§8.3.1): the first block child that continues the chain, followed while each box has no
    /// top border/padding and does not establish a BFC. Returns that box when it establishes a
    /// block formatting context, else null. Used to decide whether a wrapper's first BFC can
    /// actually fit beside the floats the chain runs into (new-fc-separates-from-float-3).</summary>
    private static LayoutNode? FirstInFlowBfcOnTopChain(LayoutNode node, float cbWidth)
    {
        var current = node;
        for (var depth = 0; depth < 64; depth++)
        {
            if (current.GetDisplay() is not (DisplayType.Block or DisplayType.ListItem)) return null;
            if (EstablishesBlockFormattingContext(current)) return current;
            var fontSize = current.GetFontSize();
            var padding = current.GetPadding(cbWidth, 0, fontSize);
            var border = current.GetBorderWidth();
            if (padding.Top != 0f || border.Top != 0f) return null;
            LayoutNode? next = null;
            foreach (var child in current.Children)
            {
                if (child.GetDisplay() == DisplayType.None) continue;
                if (child.GetPosition() is PositionType.Absolute or PositionType.Fixed) continue;
                if (child.TagName == "#text")
                {
                    if (string.IsNullOrWhiteSpace(child.DisplayText)) continue;
                    return null;
                }
                if (child.GetFloat() != FloatType.None) continue;
                if (child.GetDisplay() is not (DisplayType.Block or DisplayType.ListItem or
                                              DisplayType.Flex or DisplayType.Table)) return null;
                next = child;
                break;
            }
            if (next is null) return null;
            current = next;
        }
        return null;
    }

    /// <summary>What the chain walker needs to find a cleared descendant's §9.5.2 hypothetical
    /// position: the floats of the formatting context, the flow position the chain hangs from,
    /// the collapsed margins already above the walked box (<see cref="Prefix"/>), and the first
    /// float placed inside the current chain (<see cref="ChainFloatStart"/>). A
    /// <see cref="Blind"/> probe cannot see the position (a float not yet placed sits in the
    /// walked chain, or the chain moves with an ancestor's own clearance), so every cleared
    /// box keeps the severing reading.</summary>
    private readonly record struct ClearanceProbe(
        List<ActiveFloat> Floats, float BaseY, MarginChain Prefix, int ChainFloatStart, bool Blind = false)
    {
        public static ClearanceProbe BlindProbe => new(new List<ActiveFloat>(), 0f, MarginChain.Empty, 0, true);

        /// <summary>Whether a box with <paramref name="clear"/> whose border edge would sit at
        /// <paramref name="hypotheticalTop"/> needs no clearance: no float it names, or the
        /// position is already at or past their bottom outer edge. A float placed inside the
        /// current chain keeps the severing reading (§9.5.1 rule 4, handled at layout).</summary>
        public bool AdmitsWithoutClearance(ClearType clear, float hypotheticalTop)
        {
            if (Blind) return false;
            for (var fi = ChainFloatStart; fi < Floats.Count; fi++)
                if (Names(clear, Floats[fi].Side)) return false;
            return ClearanceBottom(clear, Floats) is not { } bottom || hypotheticalTop >= bottom - 0.01f;
        }

        private static bool Names(ClearType clear, FloatType side) =>
            clear == ClearType.Both || (clear == ClearType.Left && side == FloatType.Left) ||
            (clear == ClearType.Right && side == FloatType.Right);
    }

    /// <summary>Cleared boxes whose top margin joined their ancestors' collapsed chain in the
    /// current layout, because §9.5.2 introduced no clearance for them. The box's own layout
    /// level reads this to place it on the escaped chain rather than below its own margin.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<LayoutNode, object>
        _clearanceFreeJoin = new();

    private static bool JoinedChainWithoutClearance(LayoutNode node) =>
        _clearanceFreeJoin.TryGetValue(node, out _);

    /// <summary>The collapsed top-margin chain this element's first in-flow content opens: the
    /// first in-flow child's chain — continued through consecutive SELF-COLLAPSING siblings
    /// (§8.3.1: a box with no border/padding/in-flow content/height has its own top and bottom
    /// margins adjoining, so the chain flows THROUGH it into the next sibling's top margin —
    /// the empty div between a body and its first paragraph must not eat the paragraph's
    /// margin-top: clear-applies-to-001's reference shape).</summary>
    private static MarginChain FirstInFlowSiblingChain(LayoutNode node, float cbWidth,
                                                       ClearanceProbe? probe = null)
    {
        // §8.3: a percentage margin resolves against the containing block's WIDTH — for the
        // children below this box, its own content width, not the width this box received.
        // Reusing the inherited width resolved a '50%' margin inside a 2in wrapper against the
        // body (392px instead of 96px) and pushed the following block a whole wrapper-width
        // down (margin-bottom-103/104).
        var childCb = ContentWidthOf(node, cbWidth);
        foreach (var child in node.Children)
        {
            var d = child.GetDisplay();
            if (d == DisplayType.None) continue;
            var pos = child.GetPosition();
            if (pos == PositionType.Absolute || pos == PositionType.Fixed) continue;
            if (child.TagName == "#text")
            {
                // Whitespace-only text is skipped by the flow (inter-block artifact); real text is
                // inline content that contains the margin.
                if (string.IsNullOrWhiteSpace(child.DisplayText)) continue;
                return MarginChain.Empty;
            }
            if (child.GetFloat() != FloatType.None)
            {
                // Floats don't collapse margins, but one met in the walk is placed only when this
                // box lays out, inside the chain: §9.5.1 rule 4 then governs a later cleared box,
                // so the probe can no longer judge its position.
                if (probe is { } fp) probe = fp with { Blind = true };
                continue;
            }
            var isBlock = d is DisplayType.Block or DisplayType.ListItem or DisplayType.Flex or DisplayType.Table;
            if (!isBlock) return MarginChain.Empty; // inline-level first child contains the margin
            // A child with 'clear' set never joins the chain (§8.3.1: the top margin collapses
            // with the first child only when "the child has no clearance"): clearance severs the
            // margins above the child, so its top margin stays inside this block. When clearance
            // ends up not being introduced the child still applies its own effective top margin
            // as the gap below (see LayoutChildrenImpl), so the rendered geometry is unchanged.
            //
            // §9.5.2 decides clearance from the box's HYPOTHETICAL position, the one it would
            // have with 'clear: none' — its margin collapsed into this chain. When the walk knows
            // where the chain hangs (a probe from the level that anchors it) and that position
            // is already past every float the box names, no clearance is introduced and the
            // margin collapses as usual, through the ancestors' top edges
            // (no-clearance-due-to-large-margin: the 150px margin takes the red parent down
            // with it). The decision is recorded so the box's own level places it on the
            // escaped chain; levels without a probe follow the recorded decision.
            var clear = child.GetClear();
            if (clear != ClearType.None)
            {
                if (probe is { } p)
                {
                    var candidate = GetEffectiveTopMarginChain(child, childCb, p);
                    if (!p.AdmitsWithoutClearance(clear, p.BaseY + (p.Prefix + candidate).Value))
                    {
                        _clearanceFreeJoin.Remove(child);
                        return MarginChain.Empty;
                    }
                    _clearanceFreeJoin.AddOrUpdate(child, child);
                }
                else if (!JoinedChainWithoutClearance(child)) return MarginChain.Empty;
            }
            // First in-flow block child: its effective top margin chain collapses with this
            // block's. The (maxPositive, minNegative) pair form survives negatives across three
            // and more levels, which the old scalar nesting lost (margin-collapse-162).
            var childChain = GetEffectiveTopMarginChain(child, childCb, probe);
            // A SELF-COLLAPSING child (no in-flow content, no border/padding, not a BFC) lets the
            // chain flow through it: its own bottom margin is adjoining with the NEXT in-flow
            // sibling's top margin, which joins the same chain instead of starting below it.
            if (SelfCollapses(child, childCb))
                return childChain + SelfCollapserBottomJoin(child, childCb);
            return childChain;
        }
        return MarginChain.Empty;
    }

    /// <summary>The chain a self-collapsing box's BOTTOM margin opens into its following
    /// in-flow siblings: each empty sibling's own (collapsed-through) margins join until a
    /// content-bearing sibling's top chain lands, which terminates the join (its own bottom
    /// side is a different boundary).</summary>
    private static MarginChain SelfCollapserBottomJoin(LayoutNode empty, float cbWidth)
    {
        // Iterative over the run of consecutive self-collapsing siblings: adjoining is a simple
        // left fold, and a loop cannot overflow the stack on a long run (or hang on a cyclic
        // child list, the shape that crashed move-first-element…embolden.html before the DOM
        // move re-projected the old parent).
        var chain = MarginChain.Of(empty.GetMarginBottom(total: cbWidth, size: empty.GetFontSize()));
        var current = empty;
        // A proper tree never offers the same box twice; a corrupted/aliased child list would
        // otherwise let the fold revisit a node forever.
        var visited = new HashSet<LayoutNode>(ReferenceEqualityComparer.Instance) { empty };
        while (current.Parent is { } parent)
        {
            var started = false;
            LayoutNode? nextSelfCollapser = null;
            foreach (var sibling in parent.Children)
            {
                if (!started)
                {
                    if (ReferenceEquals(sibling, current)) started = true;
                    continue;
                }
                var d = sibling.GetDisplay();
                if (d == DisplayType.None) continue;
                var pos = sibling.GetPosition();
                if (pos == PositionType.Absolute || pos == PositionType.Fixed) continue;
                if (sibling.TagName == "#text")
                {
                    if (string.IsNullOrWhiteSpace(sibling.DisplayText)) continue;
                    return chain; // inline content terminates the chain (and contains it)
                }
                if (sibling.GetFloat() != FloatType.None) return chain;
                var isBlock = d is DisplayType.Block or DisplayType.ListItem or DisplayType.Flex or DisplayType.Table;
                if (!isBlock) return chain;
                if (sibling.GetClear() != ClearType.None) return chain;
                // A self-collapser chains through its floats (they are out of flow), but those
                // floats sit at the chain's position: a following box that establishes a new
                // block formatting context and cannot fit beside them (§9.5: its border box must
                // not overlap their margin boxes) is pushed below them, and that separates its
                // top margin from the chain the way clearance does (§9.5.2) — it must not join
                // the chain and drag the floats down with it (new-fc-separates-from-float).
                if (BfcCannotFitBesideFloats(current, sibling, cbWidth)) return chain;
                // A sibling reached through a self-collapser's bottom margin is not walked from
                // an anchoring level, so its cleared descendants keep the severing reading.
                var joined = chain + GetEffectiveTopMarginChain(sibling, cbWidth, ClearanceProbe.BlindProbe);
                // §8.3.1: adjoining is transitive. When the sibling self-collapses too, its own
                // bottom margin adjoins the NEXT in-flow sibling's top margin, so the chain runs
                // on through every consecutive self-collapsing sibling (margin-collapse-min-
                // height-001.xht: the 5em chain reaches the parent's top margin through two
                // empty divs and the float-only last child, and — that parent having a non-zero
                // 'min-height' — is spent above the parent instead of below it).
                if (!SelfCollapses(sibling, cbWidth) || !visited.Add(sibling)) return joined;
                chain = joined + MarginChain.Of(
                    sibling.GetMarginBottom(total: cbWidth, size: sibling.GetFontSize()));
                nextSelfCollapser = sibling;
                break;
            }
            if (nextSelfCollapser is null) return chain;
            current = nextSelfCollapser;
        }
        return chain;
    }

    /// <summary>Whether <paramref name="bfc"/> establishes a new block formatting context that
    /// cannot fit beside the floats <paramref name="floatHolder"/> (a self-collapser) holds:
    /// their margin boxes and its margin box together are wider than the containing block.
    /// Only definite widths decide — an auto width (a shrink-to-fit float, a BFC that narrows
    /// to the band) answers false.</summary>
    private static bool BfcCannotFitBesideFloats(LayoutNode floatHolder, LayoutNode bfc, float cbWidth)
    {
        if (!EstablishesBlockFormattingContext(bfc) || bfc.IsAutoWidth()) return false;
        // The float holder's containing block is its parent's CONTENT box, which is not
        // <paramref name="cbWidth"/> when that parent has an explicit width of its own: the
        // margin chain is computed from the grandparent's width down (the 300px red box in
        // new-fc-beside-adjoining-float, inside a 200px outer box). Reading the grandparent's
        // width made 200px float + 100px BFC look too wide for the 200px outer box and severed
        // an adjoining chain that does fit in the real 300px containing block.
        var holderCb = DefiniteContentWidthOfAncestors(floatHolder, cbWidth);
        var floatsW = 0f;
        foreach (var child in floatHolder.Children)
        {
            if (child.TagName == "#text" || child.GetFloat() == FloatType.None) continue;
            if (child.GetDisplay() == DisplayType.None) continue;
            if (child.IsAutoWidth()) return false;
            floatsW += OuterWidth(child, holderCb);
        }
        return floatsW > 0f && floatsW + OuterWidth(bfc, holderCb) > holderCb + 0.01f;

        static float OuterWidth(LayoutNode n, float cb)
        {
            var fs = n.GetFontSize();
            var pad = n.GetPadding(cb, 0, fs);
            var bord = n.GetBorderWidth();
            var w = n.GetWidth(cb);
            if (n.Style.GetPropertyValueSafe("box-sizing") != "border-box")
                w += pad.Left + pad.Right + bord.Left + bord.Right;
            return w + n.GetMarginLeft(total: cb, size: fs) + n.GetMarginRight(total: cb, size: fs);
        }
    }

    /// <summary>Whether the element's specified display makes it block-level when it is not out
    /// of flow — the hypothetical box §10.6.4/§9.7 gives an absolutely positioned element for its
    /// static position. A positioned &lt;div&gt; gets a block box; a positioned &lt;span&gt; stays
    /// inline and keeps the line's pen as its static position.</summary>
    /// <summary>Whether an inline box has a non-zero margin, border or padding on its start side
    /// (the right side under 'direction: rtl') — §9.4.2's test for an inline box that makes its
    /// line box non-empty.</summary>
    private static bool InlineStartEdgeIsNonZero(LayoutNode node)
    {
        var fontSize = node.GetFontSize();
        var rtl = node.GetDirection() == "rtl";
        var m = node.GetMargin(0, 0, fontSize);
        var b = node.GetBorderWidth();
        var p = node.GetPadding(0, 0, fontSize);
        return rtl
            ? m.Right != 0f || b.Right != 0f || p.Right != 0f
            : m.Left != 0f || b.Left != 0f || p.Left != 0f;
    }

    private static bool StaticDisplayIsBlockLevel(LayoutNode node)
    {
        var raw = RawStyle(node, "display");
        return !string.IsNullOrEmpty(raw) && raw != "none" &&
               !raw.StartsWith("inline", StringComparison.Ordinal);
    }

    /// <summary>The content-box width a block offers its in-flow children (§10.3.3): its used
    /// width when specified, otherwise the containing block minus its non-auto horizontal
    /// margins, borders and padding (auto margins use 0). Percentage margins on the way down
    /// resolve against the parent's width, exactly as they will in layout — a nested empty
    /// chain must use the width of the box it sits in, not an ancestor's
    /// (margin-bottom-103: '50%' inside a 2in wrapper is 96px, not half the body).</summary>
    private static float ContentWidthOf(LayoutNode node, float cbWidth)
    {
        var fontSize = node.GetFontSize();
        var border = node.GetBorderWidth();
        var padding = node.GetPadding(cbWidth, 0, fontSize);
        var horizontalEdges = border.Left + border.Right + padding.Left + padding.Right;
        if (!node.IsAutoWidth())
        {
            var width = node.GetWidth(cbWidth);
            return Math.Max(0f, node.Style.GetPropertyValueSafe("box-sizing") == "border-box"
                ? width - horizontalEdges : width);
        }
        var marginLeft = node.IsAutoMarginLeft() ? 0f : node.GetMarginLeft(cbWidth, fontSize);
        var marginRight = node.IsAutoMarginRight() ? 0f : node.GetMarginRight(cbWidth, fontSize);
        return Math.Max(0f, cbWidth - marginLeft - marginRight - horizontalEdges);
    }

    /// <summary>The content-box width of the nearest ancestor that has a definite one — the
    /// containing block width for a margin chain below it. An auto-width ancestor fills ITS
    /// containing block, so the walk continues upward; with none, the inherited width stands.</summary>
    private static float DefiniteContentWidthOfAncestors(LayoutNode node, float inherited)
    {
        for (var p = node.Parent; p is not null; p = p.Parent)
        {
            if (p.IsAutoWidth()) continue;
            var fs = p.GetFontSize();
            var pad = p.GetPadding(inherited, 0, fs);
            var bord = p.GetBorderWidth();
            var w = p.GetWidth(inherited);
            if (p.Style.GetPropertyValueSafe("box-sizing") == "border-box")
                w = Math.Max(0f, w - pad.Left - pad.Right - bord.Left - bord.Right);
            return w;
        }
        return inherited;
    }

    /// <summary>§9.5.2 permits two clearance amounts: the greater of the float-bottom and the
    /// hypothetical-position placements, or "alternatively" exactly the float-bottom one
    /// (negative clearance). The engine takes the alternative only for a float in the cleared
    /// box's own collapsing chain (§9.5.1 rule 4) whose chain is anchored at a BFC root's content
    /// edge or at preceding content; this predicate is the exception. It is true when the
    /// collapsing top-margin chain of <paramref name="box"/>'s content is held by an in-flow
    /// ancestor's top border or padding: the box (and each ancestor its margin collapses through)
    /// is the first in-flow content of its parent, up to a parent with a non-zero top border or
    /// padding. That edge fixes the hypothetical position, so the first reading keeps the cleared
    /// box there (margin-collapse-164: the 3em margin of the cleared aqua block inside the
    /// bordered box stands, as in the in-page control).</summary>
    private static bool TopChainHeldByAncestorEdge(LayoutNode box)
    {
        for (var c = box; c.Parent is { } p; c = p)
        {
            if (!string.IsNullOrEmpty(p.DisplayText)) return false;
            foreach (var sib in p.Children)
            {
                if (ReferenceEquals(sib, c)) break;
                if (sib.GetDisplay() == DisplayType.None) continue;
                if (sib.GetPosition() is PositionType.Absolute or PositionType.Fixed) continue;
                if (sib.GetFloat() != FloatType.None) continue;
                if (sib.TagName == "#text" && string.IsNullOrWhiteSpace(sib.DisplayText)) continue;
                if (SelfCollapses(sib, 0f)) continue;
                return false; // the chain is anchored at preceding content
            }
            var pad = p.GetPadding(0f, 0f, p.GetFontSize());
            if (pad.Top != 0f || p.GetBorderWidth().Top != 0f) return true;
            if (EstablishesBlockFormattingContext(p) || IsRootBox(p)) return false;
        }
        return false;
    }

    /// <summary>Whether <paramref name="node"/> self-collapses: no in-flow content, no
    /// border/padding on either side, auto-or-zero height, not a BFC (§8.3.1) — its own top
    /// and bottom margins are adjoining and the chain flows through it.</summary>
    private static bool SelfCollapses(LayoutNode node, float cbWidth)
    {
        if (node.GetDisplay() is not (DisplayType.Block or DisplayType.ListItem)) return false;
        if (EstablishesBlockFormattingContext(node)) return false;
        var fontSize = node.GetFontSize();
        var padding = node.GetPadding(cbWidth, 0, fontSize);
        var border = node.GetBorderWidth();
        if (padding.Top != 0f || padding.Bottom != 0f || border.Top != 0f || border.Bottom != 0f) return false;
        // A specified height (or min-height) that resolves positive keeps the box's sides apart.
        // A percentage height resolves against the containing block's HEIGHT, and computes to
        // 'auto' when that height is not specified (§10.5) — not against the width passed here.
        var heightBasis = node.Parent is { } heightParent && !heightParent.IsAutoHeight()
            ? heightParent.GetHeight(0, 0) : 0f;
        if (!node.IsAutoHeight() && node.GetHeight(heightBasis, 0, fontSize) > 0f) return false;
        // §8.3.1 requires a "zero computed 'min-height'" for the top and bottom margins to adjoin.
        if (node.GetMinHeight(heightBasis, fontSize) > 0f) return false;
        // An element holding its OWN text contains line boxes — the chain stops inside it.
        if (!string.IsNullOrEmpty(node.DisplayText)) return false;
        foreach (var child in node.Children)
        {
            if (child.GetDisplay() == DisplayType.None) continue;
            if (child.GetPosition() is PositionType.Absolute or PositionType.Fixed) continue;
            if (child.TagName == "#text")
            {
                if (!string.IsNullOrWhiteSpace(child.DisplayText)) return false;
                continue;
            }
            // §8.3.1 asks for "no in-flow children": a float is out of flow (§9.3.1), so a box
            // holding only floats still self-collapses — its margins adjoin through it, and the
            // chain it closes flows on into its own bottom margin
            // (margin-collapse-min-height-001.xht's float-only last child).
            if (child.GetFloat() != FloatType.None) continue;
            return false; // any in-flow element child is content
        }
        return true;
    }

    /// <summary>Whether a laid-out zero-height block still holds in-flow content, which keeps its
    /// top and bottom margins apart (§8.3.1: a self-collapsing box has "no in-flow children").
    /// Content is a line box that §9.4.2 does not discount (text, preserved white space, an
    /// atomic inline, a forced break, or an inline with non-zero horizontal margin, padding or
    /// border), a block-level child that is not itself empty (a non-zero border box, a BFC
    /// root, or one holding content), or any other in-flow box. Floats and absolutely
    /// positioned boxes are out of flow and do not count.</summary>
    private static bool HoldsInFlowContent(LayoutNode node)
    {
        if (!string.IsNullOrEmpty(node.DisplayText)) return true;
        foreach (var child in node.Children)
        {
            if (child.TagName is "#comment" or "#pi") continue;
            if (child.TagName == "#text")
            {
                if (!IsCollapsibleWhitespaceText(child)) return true;
                continue;
            }
            var display = child.GetDisplay();
            if (display == DisplayType.None) continue;
            if (child.GetPosition() is PositionType.Absolute or PositionType.Fixed) continue;
            if (child.GetFloat() != FloatType.None) continue;
            if (display is DisplayType.Block or DisplayType.ListItem)
            {
                if (EstablishesBlockFormattingContext(child)) return true;
                if (child.Box.BorderBox.Height > 0.01f || HoldsInFlowContent(child)) return true;
                continue;
            }
            if (display != DisplayType.Inline || child.TagName == "BR" || IsReplacedImage(child) ||
                !IsEmptyNonReplacedInline(child) && string.IsNullOrEmpty(child.DisplayText) &&
                child.Children.Count == 0)
                return true;
            if (HasOwnInlineEdges(child))
            {
                var fontSize = child.GetFontSize();
                var padding = child.GetPadding(0, 0, fontSize);
                var border = child.GetBorderWidth();
                if (padding.Left != 0f || padding.Right != 0f || border.Left != 0f || border.Right != 0f ||
                    child.GetMarginLeft(0, fontSize) != 0f || child.GetMarginRight(0, fontSize) != 0f)
                    return true;
            }
            if (HoldsInFlowContent(child)) return true;
        }
        return false;
    }

    /// <summary>
    /// The effective top margin of <paramref name="node"/>: its own top margin collapsed with the
    /// first in-flow child chain that collapses through (CSS 2.1 §8.3.1). Stops at a border/
    /// padding/BFC boundary, or when the first in-flow child is inline (non-empty text or
    /// inline-level box) — either of which contains the margin.
    /// <para>Percentage margins resolve against <paramref name="cbWidth"/> (the parent content
    /// width); descendant percentages reuse it as an approximation since the true per-level
    /// containing-block width isn't known before layout.</para>
    /// </summary>
    private static float GetEffectiveTopMargin(LayoutNode node, float cbWidth)
        => GetEffectiveTopMarginChain(node, cbWidth).Value;

    /// <summary>
    /// Collapses two adjoining vertical margins per CSS 2.1 §8.3.1: the result is the sum of
    /// the largest positive and the most-negative margin (max(positives) + min(negatives)).
    /// </summary>
    internal static float CollapseMargins(float a, float b)
    {
        var posMax = Math.Max(Math.Max(a, 0f), Math.Max(b, 0f));
        var negMin = Math.Min(Math.Min(a, 0f), Math.Min(b, 0f));
        return posMax + negMin;
    }

    /// <summary>Shifts a laid-out subtree vertically so its boxes sit <paramref name="dy"/>
    /// below their laid-out origin: every box's content box, every line fragment, and every
    /// recorded static position. Idempotent per node — a node already shifted to
    /// <paramref name="dy"/> by a nested self-collapser's fold in the same chain is skipped
    /// (each node records what it received in <see cref="LayoutNode.CollapseShiftApplied"/>).</summary>
    private static void TranslateSubtree(LayoutNode node, float dy)
    {
        var additional = dy - node.CollapseShiftApplied;
        node.CollapseShiftApplied = dy;
        if (MathF.Abs(additional) > 0.01f)
        {
            var box = node.Box;
            box.ContentBox = new SKRect(box.ContentBox.Left, box.ContentBox.Top + additional,
                box.ContentBox.Right, box.ContentBox.Bottom + additional);
            node.Box = box;
            if (node.InlineFragments is { } fragments)
                for (var i = 0; i < fragments.Count; i++)
                    fragments[i] = (new SKRect(fragments[i].Rect.Left, fragments[i].Rect.Top + additional,
                        fragments[i].Rect.Right, fragments[i].Rect.Bottom + additional), fragments[i].Text, fragments[i].WordGap);
            if (node.StaticY is { } sy) node.StaticY = sy + additional;
        }
        foreach (var child in node.Children) TranslateSubtree(child, dy);
    }

    /// <summary>Collapsing margins per CSS 2.1 §8.3.1: a chain of adjoining margins collapses
    /// to the sum of its largest positive and its most-negative member — a single running
    /// scalar loses the negative part (collapse(collapse(2,−4),14) = 12, the true chain = 10),
    /// so the chain is carried as (maxPositive, minNegative) while it accumulates.</summary>
    private readonly record struct MarginChain(float Pos, float Neg)
    {
        public static readonly MarginChain Empty = new(0f, 0f);
        public float Value => Pos + Neg;
        public static MarginChain Of(float margin) => margin >= 0f ? new(margin, 0f) : new(0f, margin);
        public static MarginChain operator +(MarginChain chain, float margin)
            => new(MathF.Max(chain.Pos, MathF.Max(margin, 0f)), MathF.Min(chain.Neg, MathF.Min(margin, 0f)));
        public static MarginChain operator +(MarginChain a, MarginChain b)
            => new(MathF.Max(a.Pos, b.Pos), MathF.Min(a.Neg, b.Neg));
    }

    /// <summary>
    /// Lays out a single floated child (shrink-to-fit width) and returns the ActiveFloat descriptor.
    /// </summary>
    /// <param name="openLineY">Top of the line box the float would join (NaN when none is open),
    /// with <paramref name="openLineUsedW"/> the width its content already occupies.</param>
    /// <summary>§10.7: clamps a used content height to 'max-height', then 'min-height' (min
    /// wins). A percentage resolves against the containing block's height; when that is not
    /// known (<paramref name="cbHeight"/> &lt;= 0) it computes to 'none' (max) or 0 (min).
    /// Under 'box-sizing: border-box' the limits bound the border box.</summary>
    internal static float ClampContentHeight(LayoutNode node, float contentH, float cbHeight,
                                            EdgeSizes border, EdgeSizes padding, float fontSize)
    {
        var borderBox = node.Style.GetPropertyValueSafe("box-sizing") == "border-box";
        var edges = border.Top + border.Bottom + padding.Top + padding.Bottom;
        var max = node.GetMaxHeight(Math.Max(cbHeight, 0f), fontSize);
        if (max < float.PositiveInfinity && !(IsPercentValue(node, "max-height") && cbHeight <= 0f))
            contentH = Math.Min(contentH, borderBox ? Math.Max(0f, max - edges) : max);
        var min = node.GetMinHeight(Math.Max(cbHeight, 0f), fontSize);
        if (min > 0f && !(IsPercentValue(node, "min-height") && cbHeight <= 0f))
            contentH = Math.Max(contentH, borderBox ? Math.Max(0f, min - edges) : min);
        return contentH;
    }

    /// <summary>Back-compat wrapper: returns content height INCLUDING any trailing child margin
    /// (used by callers that don't participate in parent–last-child margin collapsing). These
    /// callers (a float's content, an abs-pos box, a flex item) all establish a new block
    /// formatting context, so they own a fresh float context.</summary>
    private static float LayoutChildren(
        List<LayoutNode> children,
        float contentX, float contentY,
        float contentW,
        float viewportWidth, float viewportHeight,
        float parentContentHeight = 0,
        float parentBorderPaddingTop = -1f,
        bool parentEstablishesBfc = false)
    {
        var h = LayoutChildrenImpl(children, contentX, contentY, contentW, viewportWidth, viewportHeight,
            parentContentHeight, parentBorderPaddingTop, parentEstablishesBfc,
            new List<ActiveFloat>(), ownsFloatContext: true, out var trailing, out _, out _);
        return h + trailing;
    }

    /// <summary>
    /// Lays out block-container children. Returns content height EXCLUDING the trailing margin
    /// of the last in-flow block child (reported via <paramref name="trailingMargin"/>), so the
    /// parent can collapse that margin through itself per CSS 2.1 §8.3.1.
    /// <para><paramref name="floats"/> is the active-float list of the containing block formatting
    /// context. A block that establishes a BFC owns its list; a normal (non-BFC) block reuses its
    /// ancestor BFC's list so its floats escape into that context (CSS 2.1 §9.5) — floats are not
    /// contained by a non-BFC parent and interact with the BFC's other floats. Only the BFC root
    /// (<paramref name="ownsFloatContext"/>) grows its height to contain the floats.</para>
    /// </summary>
    private static float LayoutChildrenImpl(
        List<LayoutNode> children,
        float contentX, float contentY,
        float contentW,
        float viewportWidth, float viewportHeight,
        float parentContentHeight,
        float parentBorderPaddingTop,
        bool parentEstablishesBfc,
        List<ActiveFloat> floats,
        bool ownsFloatContext,
        out float trailingMargin,
        out MarginChain trailingChain,
        out bool chainHasCommittedContent,
        float firstLineIndent = 0f)
    {
        // Running-margin model (CSS 2.1 §8.3.1): runY is the committed content bottom (the border
        // bottom of the last non-collapsing box) and pendingMargin is the collapsing margin still
        // accumulating below it. The previous single cursor is equivalent to runY + pendingMargin.
        var runY = contentY;
        var pending = MarginChain.Empty;
        var firstBlockSeen = false;
        var lastPlacedWasBlock = false;
        // §8.3.1: when a self-collapsing box with clearance collapses, its collapsed margin
        // chain does NOT collapse with the parent's bottom margin — the chain stays inside the
        // parent's height. True while the LAST adjoining chain contains such a box; a committed
        // box or inline run below it ends the chain (its own trailing margin escapes normally).
        var chainSeveredByClearance = false;
        // The part of the current chain that was already spent ABOVE the flow point: the first
        // self-collapser's effective top margin when it escaped with the parent's own top margin
        // (firstChildCollapse). A sibling following the re-anchored self-collapser joins the same
        // chain and lands at the chain bottom — runY + chain − this escape — rather than
        // re-spending the chain between the siblings (margin-collapse-019/162).
        var chainSpentAbove = false;
        var chainEscapedAbove = 0f;
        // Whether any box committed height or a line box laid out: when the ENTIRE content is
        // self-collapsing (§8.3.1), the one collapsed margin chain neither extends the parent's
        // height nor paints — a bordered box with only empty children renders its borders alone,
        // with no stripe of background where the collapsed margin would sit (margin-collapse-128).
        var hasCommittedContent = false;
        // The floats placed since the last committed box/line box belong to the current
        // self-collapse chain: those that follow real collapsed margins ride the chain's
        // bottom margin edge as later margins join it (margin-collapse-162).
        var chainFloatStart = 0;
        // The line box a following float may join (§9.5.1): NaN once a block-level box has been
        // placed, since there is then no open line.
        var openLineY = float.NaN;
        var openLineUsedW = 0f;
        // Floats inherited from the containing BFC before this box's content: they are not part
        // of a chain opened here, so the chain-float ride and the clearance-pull test ignore them.
        var entryFloatCount = floats.Count;
        var i = 0;

        while (i < children.Count)
        {
            var child = children[i];
            var display = child.GetDisplay();

            if (display == DisplayType.None)
            {
                child.Box = default;
                i++;
                continue;
            }

            // Absolute/fixed elements are removed from normal flow, but the flow position they
            // WOULD have taken is their static position (§10.3.7 / §10.6.4) — the used value of
            // an 'auto' left/top. It is the current flow point: after the preceding in-flow
            // content (including the margin still collapsing below it), at the left edge of the
            // band left free by any floats there.
            var pos = child.GetPosition();
            if (pos == PositionType.Absolute || pos == PositionType.Fixed)
            {
                var staticY = runY + pending.Value - (chainSpentAbove ? chainEscapedAbove : 0f);
                var (staticBandX, staticBandW) = AvailableBand(floats, staticY, 1, contentX, contentW);
                // Under 'direction: rtl' the hypothetical box sits flush with the band's RIGHT
                // edge (§10.3.3 anchors blocks at their right edge under the containing block's
                // rtl, and §10.3.7 rule 1's static position follows the hypothetical box) —
                // record the edge the RTL consumer of StaticX resolves from.
                var flowRtl = children.Count > 0 &&
                              (children[0].Parent ?? children[0]).GetDirection() == "rtl";
                child.StaticX = flowRtl ? staticBandX + staticBandW : staticBandX;
                child.StaticY = staticY;
                i++;
                continue;
            }

            // 'float' applies to elements, never to text runs. A #text node shares its parent's
            // computed style, so it would otherwise inherit a (non-inherited) float/clear from a
            // floated parent and spawn a phantom full-width float that collapses the flow band.
            var floatSide = child.TagName == "#text" ? FloatType.None : child.GetFloat();

            // 'clear' applies only to block-level boxes and floats (CSS 2.1 §9.5.2); inline-level
            // boxes ignore it. (Text nodes can carry a non-inherited 'clear' from the parent's
            // computed style — honoring it on an inline run would also stall the run collector.)
            // On a float, 'clear' is §9.5.2 constraint #10 on the float's own top outer edge
            // (applied inside LayoutFloat / PlaceInRunFloat) — the float is out of flow and never
            // advances the normal-flow cursor or retires earlier floats for subsequent in-flow content.
            var clear = child.GetClear();
            var isBlockLevel = display == DisplayType.Block || display == DisplayType.ListItem
                            || display == DisplayType.Flex || display == DisplayType.Table;

            // Handle floated elements — taken out of normal flow but affect available width
            if (floatSide != FloatType.None)
            {
                // §9.5.1 rule 4 with §8.3.1: a float met between collapsing margins is placed as
                // if an empty anonymous block took part, so it sits at the running chain's bottom.
                // When the chain's first part already escaped above this box (firstChildCollapse),
                // that bottom is `pending` MINUS the escaped share — the same flow point the
                // whitespace-only run below uses. Adding the full pending margin put the float a
                // chain-escape too low, and the ride in the fold could not recover it
                // (margin-collapse-162's .b must land on the body's top, not 10px above it).
                var floatOffset = pending.Value - (chainSpentAbove ? chainEscapedAbove : 0f);
                var af = LayoutFloat(child, floatSide, floats, contentX, runY + floatOffset, contentW,
                                     viewportWidth, viewportHeight, parentContentHeight,
                                     openLineY, openLineUsedW, floatOffset);
                floats.Add(af);
                i++;
                continue;
            }

            if (isBlockLevel)
            {
                var childFontSize = child.GetFontSize();
                // Percentage margins resolve against the containing-block WIDTH (§8.3), so the
                // collapse math must use contentW — matching what LayoutBlock's GetMargin uses.
                var childMarginTop = child.GetMarginTop(total: contentW, size: childFontSize);
                // §8.3.1: when the child has no top border/padding and isn't a BFC, its own first
                // in-flow block child's top margin collapses THROUGH and propagates outward. The
                // effective top margin — the whole collapsed first-child chain — is what collapses
                // with the running margin, so it materialises as space ABOVE the child rather than
                // being absorbed inside it. (Positioning below still uses the child's OWN margin,
                // since the propagated grandchild margins are placed by the child's own recursion.)
                // Kept as a (maxPositive, minNegative) chain: a first-child chain whose members
                // cancel (-1em with 1em) still has to carry its -1em into the running chain
                // (margin-collapse-129: the container of empty blocks stays 0 tall).

                // First in-flow child: its top margin collapses with the parent's (the child is
                // placed at the parent's content-box top) when the parent has no border/padding top
                // and does not establish a BFC (§8.3.1). Otherwise it collapses with the running
                // margin — max(positives)+min(negatives) so negative margins pull boxes together.
                // A preceding LINE BOX is in-flow content and ends adjoiningness (§8.3.1: no line
                // box may separate the two margins): the pseudo line before content-043's <p> must
                // not let the paragraph's UA top margin collapse through it and vanish.
                var firstChildCollapse = !firstBlockSeen && !hasCommittedContent &&
                    parentBorderPaddingTop == 0f && !parentEstablishesBfc;
                // A cleared first child whose margin the anchoring level let collapse through
                // this box's top (no clearance at its hypothetical position, §9.5.2) is placed as
                // an uncleared first child: the escaped chain already put this content edge there.
                if (clear != ClearType.None && firstChildCollapse && JoinedChainWithoutClearance(child))
                    clear = ClearType.None;
                // The level that anchors the chain (the child's margin does not escape upward)
                // knows the flow position the chain hangs from, so cleared descendants in the
                // child's first-child chain are tested against §9.5.2's hypothetical position.
                // A cleared child moves the chain itself, so its descendants keep the old reading.
                ClearanceProbe? probe = firstChildCollapse ? null
                    : clear != ClearType.None ? ClearanceProbe.BlindProbe
                    : new ClearanceProbe(floats, runY - (chainSpentAbove ? chainEscapedAbove : 0f), pending,
                        Math.Max(chainFloatStart, entryFloatCount));
                var childEffectiveTopChain = GetEffectiveTopMarginChain(child, contentW, probe);
                // A SELF-COLLAPSING FIRST child's chain stays open through it: the escaped part
                // of the chain (spent with the parent's own top margin) includes the join to the
                // NEXT in-flow sibling's top margin — the empty div between a body and its first
                // paragraph must not eat the paragraph's margin-top (clear-applies-to-001's
                // shape). Mid-flow self-collapsers keep the own-chain form: their bottom margin
                // folds into the running chain and the next sibling's own top collapses with it
                // there; opening the chain here too double-counted the join
                // (margin-collapse-033/034/035 red-walled).
                if (firstChildCollapse && clear == ClearType.None && SelfCollapses(child, contentW))
                    childEffectiveTopChain += SelfCollapserBottomJoin(child, contentW);
                // §9.5: a plain wrapper whose first in-flow block descendant establishes a BFC
                // that cannot fit beside the floats in the open chain must not pass that
                // descendant's margin up as its own top margin — the margin is separated like
                // clearance (§9.5.2), so the wrapper stays on the chain bottom and the BFC's own
                // level clears it below the float (new-fc-separates-from-float-3: the inner
                // overflow:hidden box's 100px margin must not carry the wrapper to 100px).
                if (!firstChildCollapse && clear == ClearType.None && !hasCommittedContent &&
                    childEffectiveTopChain.Value > childMarginTop + 0.01f)
                {
                    var bfc = FirstInFlowBfcOnTopChain(child, contentW);
                    if (bfc is not null && !ReferenceEquals(bfc, child) && !bfc.IsAutoWidth())
                    {
                        var escaped = chainSpentAbove ? chainEscapedAbove : 0f;
                        var chainBottom = runY + (pending + MarginChain.Of(childMarginTop)).Value - escaped;
                        var placedBottom = runY + (pending + childEffectiveTopChain).Value - escaped;
                        // The float may already be placed in this formatting context, or still sit
                        // unplaced inside the wrapper's own subtree (the float holder is then the
                        // wrapper itself): both decide the same width question.
                        var cannotFit = BfcCannotFitBesideFloats(child, bfc, contentW);
                        if (!cannotFit && floats.Count > 0)
                        {
                            var (fitTop, _, _, _, _, _) = FitBfcBesideFloats(
                                bfc, new List<ActiveFloat>(floats), chainBottom, contentX, contentW,
                                parentContentHeight, viewportHeight, bfc.GetFontSize());
                            cannotFit = fitTop > chainBottom + 0.5f;
                        }
                        if (cannotFit && placedBottom > chainBottom + 0.5f)
                            childEffectiveTopChain = MarginChain.Of(childMarginTop);
                    }
                }
                var childEffectiveTop = childEffectiveTopChain.Value;
                // A cleared box's effective top margin never escapes its parent (the chain stops
                // at it, see GetEffectiveTopMargin), so it applies as the gap below even when the
                // box is its parent's first — the first-child escape shortcut would drop it.
                var gap = firstChildCollapse && clear == ClearType.None
                    ? 0f : (pending + childEffectiveTopChain).Value;
                firstBlockSeen = true;

                // A sibling following a re-anchored self-collapser joins the chain already spent
                // above it: its border edge is the chain bottom (runY + chain − escape), so the
                // escape part is subtracted from the fresh gap (margin-collapse-019: the 40px
                // chain collapsed with the parent's top margin must not open a second gap below).
                // A block whose top margin joins a chain that already escaped above this box's
                // top edge sits at the chain's anchored origin (runY): every further margin that
                // joins the chain (§8.3.1 adjoining is transitive, and §9.5.1 rule 4 lets it run
                // across a float) grows the chain ABOVE that origin and moves this box's top edge
                // with it, so the box's own border edge must not descend by the growth
                // (margin-collapse-162: .c4's 50px margin must keep it on the body's top edge, not
                // 36px below; margin-collapse-019's 2em sibling alike). A cleared box severs the
                // chain (§9.5.2) and keeps the hypothetical gap.
                var borderTop = clear == ClearType.None && chainSpentAbove && chainEscapedAbove > 0.01f
                    ? runY
                    : runY + gap - (chainSpentAbove ? chainEscapedAbove : 0f);
                // §9.5.2 clearance for block-level boxes: the hypothetical border edge is where
                // this box would sit with clear:none (runY + gap). If that is not past the
                // relevant floats, clearance is introduced: the border edge goes to the float
                // bottom, and the margins ABOVE are severed — the preceding collapsed margin and
                // this box's own top margin both apply as plain spacing inside the parent
                // (§8.3.1: "clearance inhibits margin collapsing and acts as spacing above the
                // margin-top"). The space runY..borderTop then holds pendingMargin +
                // childEffectiveTop + C, with C possibly negative (down to keeping the edge at
                // the hypothetical position).
                var clearanceSevered = false;
                if (clear != ClearType.None)
                {
                    var clearedBottom = ClearanceBottom(clear, floats);
                    // §9.5.1 rule 4: "When the float occurs between two collapsing margins, the
                    // float is positioned as if it had an otherwise empty anonymous block parent
                    // taking part in the flow." A cleared box whose top margin is still in the
                    // chain the float was placed in would therefore have pulled the float down to
                    // its own hypothetical top — flush with it, so clearance IS required. With
                    // clearance the margins are severed (§9.5.2 "clearance inhibits margin
                    // collapsing"), the float keeps the chain's committed position, and the box
                    // goes just below it: the clearance is negative when the margin alone would
                    // reach past the float (§9.5.2 note; the second permitted reading, "set
                    // exactly to the amount necessary to place the border edge even with the
                    // bottom outer edge of the lowest float"). adjoining-float-before-clearance:
                    // a 400px top margin still lands the box on the float's bottom.
                    var chainClears = false;
                    for (var fi = Math.Max(chainFloatStart, entryFloatCount); fi < floats.Count; fi++)
                    {
                        var f = floats[fi];
                        if (clear == ClearType.Both ||
                            (clear == ClearType.Left && f.Side == FloatType.Left) ||
                            (clear == ClearType.Right && f.Side == FloatType.Right))
                        {
                            chainClears = true;
                            break;
                        }
                    }
                    var positiveClearance = clearedBottom is { } lower && lower > borderTop + 0.01f;
                    // Rule 4 needs the cleared box's margin to be the chain the float sits in:
                    // nothing committed above the float, and no top border/padding on the box
                    // that would keep the parent's own top margin out of that chain. With
                    // committed content above the float the suite's Microsoft-era cases assert
                    // the FIRST §9.5.2 reading instead ("the margin is collapsed with previous
                    // in-flow children. The element is then placed at the point of the resulting
                    // collapsed margin" — clear-clearance-calculation-001/003), and that reading
                    // is kept there.
                    var marginAdjoinsAboveFloat = parentBorderPaddingTop == 0f && !hasCommittedContent;
                    var negativeClearance = chainClears && marginAdjoinsAboveFloat &&
                        clearedBottom is { } upper && upper < borderTop - 0.01f &&
                        !(child.Parent is { } chainOwner && TopChainHeldByAncestorEdge(chainOwner));
                    if (positiveClearance || negativeClearance)
                    {
                        borderTop = clearedBottom!.Value;
                        pending = MarginChain.Empty;
                        clearanceSevered = true;
                        chainSeveredByClearance = true;
                        chainSpentAbove = false; // clearance severs the margins above the box
                        chainEscapedAbove = 0f;
                        // The chain below (this box's own collapsed-through margins plus
                        // following self-collapsing siblings) is adjoining from the box's top
                        // margin edge — borderTop − childEffectiveTop — not from runY: the
                        // following siblings' top margins collapse with the chain from there.
                        runY = borderTop - childEffectiveTop;
                    }
                    RetireFloats(floats, borderTop);
                }

                // §9.5: a plain in-flow block's border box OVERLAPS the floats beside it — only
                // its inline (line box) content narrows, while a table, a block-level replaced
                // element, or a block that establishes a BFC may not overlap at all. Placing every
                // block in the float's wake painted block backgrounds beside the float instead of
                // under it (floats-008/135: the red block must slide UNDER the green/blue float,
                // not out of its way).
                var (effX, effW) = (contentX, contentW);
                var avoidsFloats = floats.Count > 0 && AvoidsFloatsInBfc(child);
                var (bfcWantedW, bfcProbeH) = (0f, 1f);
                var bfcAutoWidthBand = false;
                // §9.5.2 with §9.5.1 rule 4: a BFC whose top margin is still in the open chain a
                // float sits in, and that cannot fit beside that float at the CHAIN position, must
                // separate its margin from the float the way clearance does — otherwise the
                // margin would drag the float down. The box is placed at the band's fit position
                // (the float's bottom), not at its margin-inflated hypothetical position, and the
                // margins above are severed (new-fc-separates-from-float-2: a 12345px margin in a
                // 200px BFC beside a 200x150 float must not push the green BFC below the float;
                // -3: a 100px margin on a 100px BFC under a 50x30 float).
                if (avoidsFloats && clear == ClearType.None && !hasCommittedContent &&
                    EstablishesBlockFormattingContext(child))
                {
                    var chainBottom = runY + pending.Value - (chainSpentAbove ? chainEscapedAbove : 0f);
                    // Only a margin that pushes the border box PAST the band's fit position is
                    // separated. A negative margin that leaves the box overlapping the float is
                    // already cleared by FitBfcBesideFloats from its hypothetical position, and
                    // one that lifts it entirely above the float overlaps nothing
                    // (floats-wrap-bfc-with-margin-010).
                    // Probe on a COPY: FitBfcBesideFloats retires floats it moves past, and a probe
                    // must not change the real formatting context.
                    var (fitTop, _, _, _, _, _) = FitBfcBesideFloats(
                        child, new List<ActiveFloat>(floats), chainBottom, contentX, contentW,
                        parentContentHeight, viewportHeight, childFontSize);
                    if (borderTop > fitTop + 0.5f && fitTop > chainBottom + 0.5f)
                    {
                        borderTop = fitTop;
                        pending = MarginChain.Empty;
                        clearanceSevered = true;
                        chainSeveredByClearance = true;
                        chainSpentAbove = false;
                        chainEscapedAbove = 0f;
                        runY = borderTop - childEffectiveTop;
                    }
                }
                if (avoidsFloats)
                    (borderTop, effX, effW, bfcWantedW, bfcProbeH, bfcAutoWidthBand) = FitBfcBesideFloats(
                        child, floats, borderTop, contentX, contentW, parentContentHeight, viewportHeight, childFontSize);
                // The pre-layout state of the spent-chain flag: the ride gate below must know
                // whether the CURRENT chain was opened by a re-anchored self-collapser (the box
                // about to fold would set the flag itself before the ride runs).
                var chainWasSpentAbove = chainSpentAbove;
                var (h, childBottomMargin) = LayoutBlock(child, effX, borderTop - childMarginTop, effW,
                                                         viewportWidth, viewportHeight, parentContentHeight, floats);
                var borderBoxH = h - childMarginTop - childBottomMargin.Value;
                // §9.5: when an auto-height BFC grows taller than its initial top-edge probe and
                // now overlaps a wider float starting partway down its laid-out height
                // (floats-bfc-003), re-fit over the full border-box height and re-layout.
                for (var reAttempt = 0; reAttempt < 8 && avoidsFloats && borderBoxH > bfcProbeH + 0.5f; reAttempt++)
                {
                    bfcProbeH = borderBoxH;
                    float reFitY, reFitX, reFitW;
                    if (bfcAutoWidthBand)
                    {
                        // An 'auto'-width box's band comes from its margins and the floats together:
                        // re-fit it by the same rule over the laid-out height, on a copy for the same
                        // reason as the probes above.
                        var (fitY, fitX, fitW, _, _, _) = FitBfcBesideFloats(
                            child, new List<ActiveFloat>(floats), borderTop, contentX, contentW,
                            parentContentHeight, viewportHeight, childFontSize, bfcProbeH);
                        (reFitY, reFitX, reFitW) = (fitY, fitX, fitW);
                    }
                    else
                    {
                        (reFitY, reFitX, reFitW) = FitBandBelow(floats, borderTop, bfcProbeH, bfcWantedW, contentX, contentW);
                    }
                    if (reFitY <= borderTop + 0.5f && MathF.Abs(reFitX - effX) <= 0.5f && MathF.Abs(reFitW - effW) <= 0.5f)
                        break;
                    if (reFitY > borderTop + 0.5f)
                    {
                        borderTop = reFitY;
                        RetireFloats(floats, borderTop);
                    }
                    (effX, effW) = (reFitX, reFitW);
                    (h, childBottomMargin) = LayoutBlock(child, effX, borderTop - childMarginTop, effW,
                                                         viewportWidth, viewportHeight, parentContentHeight, floats);
                    borderBoxH = h - childMarginTop - childBottomMargin.Value;
                }
                // §10.3.3 with §9.5: an 'auto' margin of a box laid out in the band beside floats
                // resolves within that band, but its used value is the distance to the containing
                // block's content edge, so a float's intrusion on that side counts in it (CSSWG
                // issue 9174; auto-margins-used-values-with-floats: 'margin: auto' on a 40px BFC
                // beside a 20px right float in 90px reads 15 / 35). Non-auto margins keep their
                // computed values.
                if (avoidsFloats && (effX > contentX + 0.5f || effX + effW < contentX + contentW - 0.5f) &&
                    (child.IsAutoMarginLeft() || child.IsAutoMarginRight()))
                {
                    var placed = child.Box;
                    var usedMargin = placed.Margin;
                    if (child.IsAutoMarginLeft()) usedMargin.Left = placed.BorderBox.Left - contentX;
                    if (child.IsAutoMarginRight()) usedMargin.Right = contentX + contentW - placed.BorderBox.Right;
                    placed.Margin = usedMargin;
                    child.Box = placed;
                }

                // Self-collapsing block (§8.3.1): no in-flow content / border / padding / height (a
                // zero border-box height already implies height is auto-or-0 with no min-height), and
                // not a BFC → its top and bottom margins are adjoining, fold together into the running
                // margin, and the box contributes no height (so neighbouring margins collapse through).
                // A zero border-box height is not enough: §8.3.1 also asks for "no in-flow
                // children", and §9.4.2 keeps a line box with text as in-flow content — the
                // 'height: 0' list item that still paints its "PASS" line must commit, so the next
                // list's margin opens a gap below it rather than collapsing through it
                // (height-applies-to-010a).
                if (borderBoxH <= 0.01f && !EstablishesBlockFormattingContext(child) &&
                    !HoldsInFlowContent(child))
                {
                    var own = childEffectiveTopChain + childBottomMargin;
                    pending = firstChildCollapse && !clearanceSevered ? own : pending + own;
                    // §8.3.1: a self-collapsing box's border box sits at the BOTTOM of its
                    // collapsed margin chain — the chain is spent above the box, so its
                    // containing block for absolutely-positioned descendants (and any paint
                    // origin) lands where the following content will (margin-collapse-137:
                    // the abs child's top:0 must coincide with the following sibling the chain
                    // flows into). The first-child escape part of the chain went ABOVE the
                    // parent instead, so it is subtracted to keep that placement unchanged.
                    // A box carrying its own text contains a line box and is NOT self-
                    // collapsing (its text paints from its own position, margin-collapse-130).
                    if (!clearanceSevered && string.IsNullOrEmpty(child.DisplayText))
                    {
                        // The escaped part of the chain is the first self-collapser's effective
                        // top margin when it collapsed with the parent's own top margin — that
                        // part already sits above the parent, spent by the parent's placement.
                        if (firstChildCollapse) chainEscapedAbove = childEffectiveTop;
                        chainSpentAbove = true;
                        var collapsedBorderTop = runY + pending.Value - chainEscapedAbove;
                        var dy = collapsedBorderTop - borderTop;
                        if (MathF.Abs(dy) > 0.01f)
                        {
                            // The whole subtree laid out at the pre-shift origin (floats place
                            // during the flow, abs static positions were recorded there), so
                            // every descendant box, fragment and static position shifts with
                            // the box — as do the floats the subtree escaped into the BFC list.
                            // Nested self-collapsers in the same chain already shifted their own
                            // subtrees by their own fold; the per-node applied marker keeps the
                            // re-shift a no-op for them (the chain collapses to ONE margin).
                            TranslateSubtree(child, dy);
                        }
                        // Chain floats that follow real collapsed margins ride the chain's
                        // bottom margin edge: later siblings' top margins join the same chain
                        // (a float out of flow does not interrupt the adjoining), and the
                        // float's static position tracks the chain's bottom (margin-collapse-
                        // 162's float lands on the following block). A float placed at a chain's
                        // START (no margins above it, placement offset zero) stays there — the
                        // following margins form a chain below it (margin-collapse-123).
                        var chainBottomOffset = pending.Value - chainEscapedAbove;
                        for (var fi = chainFloatStart; fi < floats.Count; fi++)
                        {
                            var f = floats[fi];
                            // Only a SPENT chain (a re-anchored self-collapser opened it — checked
                            // BEFORE this box's own fold set the flag) moves its floats: the
                            // float's own placement point was mid-chain, so later joins drag it
                            // down to the chain's bottom (margin-collapse-162). A plain internal
                            // chain opened by a committed box leaves the float at its placement
                            // flow point — later siblings' margins form a chain BELOW it
                            // (margin-collapse-163's float stays put; margin-collapse-123).
                            if (!chainWasSpentAbove || f.CollapseShift <= 0f) continue;
                            var additional = chainBottomOffset - f.CollapseShift;
                            if (MathF.Abs(additional) > 0.01f)
                            {
                                f.Top += additional;
                                f.Bottom += additional;
                                f.CollapseShift = chainBottomOffset;
                                if (f.Node is { } floatNode && floatNode.CollapseShiftApplied != dy)
                                {
                                    var fb = floatNode.Box;
                                    fb.ContentBox = new SKRect(fb.ContentBox.Left, fb.ContentBox.Top + additional,
                                        fb.ContentBox.Right, fb.ContentBox.Bottom + additional);
                                    floatNode.Box = fb;
                                }
                                if (f.Node is { } fn) fn.CollapseShiftApplied = chainBottomOffset;
                                floats[fi] = f;
                            }
                        }
                    }
                }
                else
                {
                    // Commit: runY advances to the child's border-box bottom; its (effective, after
                    // its own last-child collapse-through) bottom margin becomes the running margin.
                    runY = borderTop + borderBoxH;
                    pending = childBottomMargin;
                    chainSeveredByClearance = false; // a committed box ends the severed chain
                    chainSpentAbove = false; // its placement consumed the spent chain
                    chainEscapedAbove = 0f;
                    hasCommittedContent = true;
                    chainFloatStart = floats.Count; // a new chain starts after committed content
                }
                lastPlacedWasBlock = true;
                openLineY = float.NaN; // a block-level box closes any open line box
                i++;
            }
            else
            {
                // Collect consecutive inline / inline-block / BR children into a run. The current
                // child is always taken first (it is inline — blocks/floats are handled above), so
                // the run is never empty and i always advances. Subsequent block/float children end
                // the run for their own handling; 'clear' is ignored here (inline boxes don't clear).
                var run = new List<LayoutNode> { child };
                i++;
                while (i < children.Count)
                {
                    var d = children[i].GetDisplay();
                    // A display:none box renders nothing and neither joins a run nor splits one
                    // (§17.2.1's render-invisible rule, the same one the table normalizer parks
                    // its children for): skipping it keeps the inline content around it one run,
                    // so whitespace-only text beside it still builds no line box.
                    if (d == DisplayType.None) { i++; continue; }
                    // An out-of-flow box mid-run neither ends the line nor takes part in it: it
                    // stays in the run so the line it sits on is its static position, and so the
                    // inline content around it is not split onto two lines. (§9.7 blockifies it,
                    // so this test must precede the block-level one.)
                    var childPos = children[i].GetPosition();
                    var outOfFlow = childPos == PositionType.Absolute || childPos == PositionType.Fixed;
                    if (!outOfFlow)
                    {
                        // §9.5.1: a float generated while a line box is open joins that line — it
                        // stays IN the run (as an InlineItemKind.Float item handled by
                        // PlaceInRunFloat) so the line's earlier content can re-flow beside it.
                        // Splitting the run here placed the float on top of the line's content
                        // instead (floats-placement-vertical-001a, floats-006). §9.7 blockifies
                        // floated boxes for their own layout, so this test must precede the
                        // block-level one — as it does for out-of-flow boxes. A float with
                        // 'clear' keeps the block-level branch above, which owns ApplyClear and
                        // the margin-chain interaction.
                        var joinsRunAsFloat = children[i].TagName != "#text" &&
                            children[i].GetFloat() != FloatType.None;
                        if (!joinsRunAsFloat &&
                            (d == DisplayType.Block || d == DisplayType.ListItem || d == DisplayType.Flex || d == DisplayType.Table)) break;
                    }
                    run.Add(children[i]);
                    i++;
                }
                // Skip runs with no real inline content — whitespace-only #TEXT around
                // out-of-flow boxes and floats. Neither creates a line box (out-of-flow boxes
                // are removed from the line, whitespace-only text builds none, and a float is
                // out of the flow — §8.3.1 keeps the surrounding siblings' margins adjoining
                // across it), so the pending margin keeps collapsing across them (§8.3.1;
                // margin-collapse-162's absolute .a must not spend the chain;
                // clear-clearance-calculation-003's whitespace + float run between #div1 and the
                // cleared #div3 must not commit #div1's collapsed margin-bottom). The
                // out-of-flow members take their static position at the flow point, exactly as
                // the direct-child abs branch records it, and the float members lay out at the
                // flow point exactly as the direct-child float branch places them — riding the
                // pending chain (LayoutFloat's chainOffset), never committing it.
                var runHasInlineContent = run.Any(n => n.TagName == "#text"
                    ? !n.DisplayText.IsCssWhiteSpaceOnly() || n.Children.Count > 0
                    : n.GetFloat() == FloatType.None &&
                      n.GetPosition() is not (PositionType.Absolute or PositionType.Fixed));
                if (!runHasInlineContent)
                {
                    var flowPointY = runY + pending.Value - (chainSpentAbove ? chainEscapedAbove : 0f);
                    foreach (var oof in run.Where(n => n.TagName != "#text" && n.GetFloat() == FloatType.None))
                    {
                        var (staticBandX, staticBandW) = AvailableBand(floats, flowPointY, 1, contentX, contentW);
                        // Same edge convention as the direct-child branch: the band's RIGHT edge
                        // under rtl (absolute-non-replaced-width-002).
                        oof.StaticX = (oof.Parent ?? oof).GetDirection() == "rtl"
                            ? staticBandX + staticBandW : staticBandX;
                        oof.StaticY = flowPointY;
                    }
                    foreach (var f in run.Where(n => n.TagName != "#text" && n.GetFloat() != FloatType.None))
                    {
                        // The float is placed at flowPointY (a chain-escaped share already
                        // subtracted), so its chain offset is the same share, not the raw pending
                        // margin: the fold's ride compares against that offset (margin-collapse-162).
                        var floatOffset = pending.Value - (chainSpentAbove ? chainEscapedAbove : 0f);
                        var af = LayoutFloat(f, f.GetFloat(), floats, contentX, flowPointY, contentW,
                                             viewportWidth, viewportHeight, parentContentHeight,
                                             float.NaN, 0, floatOffset);
                        floats.Add(af);
                    }
                    continue;
                }

                // Inline content commits the pending block margin (margins don't collapse across a
                // line box) and lays out at the committed position — the chain bottom when a
                // re-anchored self-collapser already spent the chain's escaped part above.
                runY += pending.Value - (chainSpentAbove ? chainEscapedAbove : 0f);
                pending = MarginChain.Empty;
                chainSeveredByClearance = false; // a line box ends the severed chain
                chainSpentAbove = false;
                chainEscapedAbove = 0f;
                var opensFirstLine = !hasCommittedContent;
                hasCommittedContent = true;
                chainFloatStart = floats.Count; // a new chain starts after committed content
                // §12.5.1: an 'inside' list marker is the first inline box of the first line —
                // the run's first line starts past it (lines 2+ realign with the content edge).
                // §16.1: 'text-indent' indents the FIRST formatted line of the block container
                // (a negative value hangs it out to the left). Layout ignored it — only the
                // painter shifted the first line's ink, past where its line was measured.
                var blockIndent = 0f;
                if (opensFirstLine && run.Count > 0 && run[0].Parent is { } runContainer &&
                    runContainer.GetDirection() != "rtl")
                    blockIndent = runContainer.GetTextIndent(contentW, runContainer.GetFontSize());
                var runH = LayoutInlineRun(run, contentX, runY, contentW, viewportWidth, viewportHeight,
                                           floats, out var lastLineTop, out var lastLineWidth,
                                           opensFirstLine ? firstLineIndent + blockIndent : 0f, parentContentHeight,
                                           opensFirstLine ? runY - contentY : null);
                // Remember where the run's last line box sits: a float that comes right after it
                // belongs ON that line, not below it (§9.5.1).
                openLineY = runY + lastLineTop;
                openLineUsedW = lastLineWidth;
                runY += runH;
                // §10.6.4 / §9.7: the static position of an out-of-flow box is where its
                // HYPOTHETICAL box would have been, and for a positioned <div> (whose specified
                // display is block-level) that hypothetical box is a block-level box: it starts at
                // the containing block's content edge on the flow position after the line it
                // interrupts, not at the line's pen where the inline item recorded it. The element
                // stays in the run (it is out of flow and does not split the inline content —
                // §9.2.1.1 is about in-flow block-level boxes), so the run's bottom is used; the
                // tail case is exact (block-non-replaced-width-001: the abs 150px bar sits below
                // the inline-block, at the content's left edge).
                // The same holds for an abs box nested in an in-flow inline of the run (abspos-007:
                // the abs <div> after the text of a 'display: inline' div), so the walk descends
                // through plain inline boxes in document order.
                var contentBefore = false;
                void PlaceBlockLevelStatics(IEnumerable<LayoutNode> nodes)
                {
                    foreach (var n in nodes)
                    {
                        if (n.TagName == "#text")
                        {
                            if (!n.DisplayText.IsCssWhiteSpaceOnly()) contentBefore = true; // U+00A0 is content (§16.6.1)
                            continue;
                        }
                        if (n.GetFloat() != FloatType.None) continue;
                        if (n.GetPosition() is PositionType.Absolute or PositionType.Fixed)
                        {
                            // Before any inline content the hypothetical block sits at the line's
                            // start — the pen position already recorded — not below the line (a
                            // body-level abs square before an inline-table stays at the content top).
                            if (!StaticDisplayIsBlockLevel(n)) continue;
                            if (!contentBefore)
                            {
                                // Under 'direction: rtl' the line's start is its RIGHT edge, but the
                                // line pen recorded for a zero-width out-of-flow item sits at the
                                // left end of the (right-aligned) content after it
                                // (abspos-block-level-001's rtl green box ended at the red text's
                                // left edge, not at the content's right edge). Anchor it at the
                                // band's right edge, the edge the rtl StaticX reader expects.
                                if ((n.Parent ?? n).GetDirection() == "rtl" && n.StaticY is { } lineTop)
                                {
                                    var (rtlBandX, rtlBandW) = AvailableBand(floats, lineTop, 1, contentX, contentW);
                                    n.StaticX = rtlBandX + rtlBandW;
                                }
                                continue;
                            }
                            // The hypothetical box is an in-flow block, and in-flow blocks are
                            // laid out as if floats were not there (§9.5: only line boxes are
                            // shortened), so it starts at the content edge, not beside a float
                            // (between-float-and-text: the abs square covers the float on the
                            // line it follows).
                            n.StaticX = (n.Parent ?? n).GetDirection() == "rtl" ? contentX + contentW : contentX;
                            n.StaticY = runY;
                            continue;
                        }
                        if (n.GetDisplay() == DisplayType.Inline && !n.TagName.StartsWith('#') && !IsReplacedImage(n))
                        {
                            // §9.4.2: an inline box's non-zero start margin, border or padding is
                            // content of the line even with nothing in it yet
                            // (static-inside-inline-002: the span's 100px start border, pulled
                            // back by a -100px margin, comes before the abs <div>).
                            if (InlineStartEdgeIsNonZero(n)) contentBefore = true;
                            PlaceBlockLevelStatics(n.Children);
                        }
                        contentBefore = true;
                    }
                }
                PlaceBlockLevelStatics(run);
                lastPlacedWasBlock = false;
            }
        }

        // A block formatting context grows to contain its floats (CSS 2.1 §10.6.7); a non-BFC
        // block does not — its floats belong to an ancestor BFC and overflow this box. The last
        // in-flow block child's bottom margin can collapse through only if no float extends past
        // it, and (§8.3.1) not at all when the chain was severed by clearance: the resulting
        // collapsed margin does not collapse with the parent block's bottom margin — it stays
        // inside the parent's height (runY was set to the chain's origin when the severed box
        // folded, so runY + pendingMargin already spans the chain's full extent).
        var contentBottom = runY + pending.Value;
        var flowBottom = contentBottom;
        if (ownsFloatContext)
            foreach (var f in floats)
                contentBottom = Math.Max(contentBottom, f.Bottom);

        trailingChain = (lastPlacedWasBlock && contentBottom <= flowBottom && !chainSeveredByClearance)
            ? pending : MarginChain.Empty;
        trailingMargin = trailingChain.Value;
        chainHasCommittedContent = hasCommittedContent;
        return (contentBottom - contentY) - trailingMargin;
    }
}
