using Lite.Extensions;
using Lite.Models;
using SkiaSharp;

namespace Lite.Layout;

/// <summary>
/// Computes CSS intrinsic widths — the <c>min-content</c> and <c>max-content</c> sizes of a box —
/// so auto-width boxes can be sized by shrink-to-fit (CSS 2.1 §10.3.5 / §10.3.7) rather than the
/// old "widest explicit child" approximation.
///
/// <para><b>max-content</b> is the width the box would take if it never wrapped: text laid out on a
/// single line, inline siblings summed across the line, forced breaks (<c>&lt;br&gt;</c>) starting a
/// fresh line and the widest line winning. <b>min-content</b> is the narrowest the box can get by
/// taking every allowed soft-wrap opportunity: the widest single unbreakable unit (a word, a
/// replaced element, an atomic inline).</para>
///
/// <para>Percentages resolve against an as-yet-unknown containing block during intrinsic sizing, so
/// they compute to their indefinite basis (0 for padding/margin, ignored for min/max-width) — the
/// same convention <see cref="TableEngine"/> uses. All widths returned are content-box widths unless
/// the method name says <c>Outer</c>, which folds in the node's own horizontal margin+border+padding.</para>
/// </summary>
internal static class IntrinsicSizer
{
    /// <summary>
    /// Shrink-to-fit content width (CSS 2.1 §10.3.5): <c>min(max(min-content, available), max-content)</c>.
    /// <paramref name="availableWidth"/> is the space left for content after the box's own margin,
    /// border and padding have been removed from the containing block.
    /// </summary>
    public static float ShrinkToFit(LayoutNode node, float availableWidth, float viewportHeight)
    {
        var (min, max) = ContentMinMax(node, viewportHeight);
        // §11.1.1: an 'overflow: scroll' box always generates both scrollbars, and the vertical
        // bar's gutter is part of the width the box shrink-wraps to — the bar stands beside the
        // content, inside the box's own width (absolute-non-replaced-width-028 and its in-flow
        // twins inline-block-non-replaced-width-005 / float-non-replaced-width-013: a 460px image
        // in an 'overflow: scroll' shrink-to-fit box gives a 468px box with this engine's 8px
        // gutter; Edge gives 440px for a 425px image with its 15px classic bars). The root and
        // body hand their scrolling to the viewport, so they own no gutter here.
        if (node.GetOverflow() == OverflowType.Scroll && node.TagName is not ("HTML" or "BODY"))
        {
            min += BoxEngine.ScrollGutter;
            max += BoxEngine.ScrollGutter;
        }
        return Math.Min(Math.Max(min, availableWidth), max);
    }

    /// <summary>
    /// The node's intrinsic content-box (min, max) widths. Honors an explicit <c>width</c> (which
    /// fixes both), replaced-element intrinsic width, and otherwise derives them from the flow of the
    /// node's children/text. Does NOT include the node's own margin/border/padding.
    /// </summary>
    public static (float Min, float Max) ContentMinMax(LayoutNode node, float viewportHeight)
    {
        if (FormLayout.IntrinsicWidth(node) is { } controlWidth)
        {
            var width = node.IsAutoWidth() ? controlWidth : node.GetWidth(0);
            return (width, width);
        }

        // Replaced element (image / object with a decoded bitmap): intrinsic pixel width.
        // §10.3.2: with 'width: auto' a specified height scales by the intrinsic ratio, also when
        // the height is a percentage of a definite containing-block height (§10.5) — a
        // 'height: 100%' 10x10 canvas in a 100px-tall inline-block is 100px wide, so the
        // inline-block shrink-wraps to 100px (intrinsic-size-with-anonymous-block). A percentage
        // width has no basis here and reads as auto, as before.
        if (BoxEngine.IsReplacedImage(node))
        {
            var iw = node.IntrinsicWidth > 0 ? node.IntrinsicWidth : node.Image?.Width ?? 0;
            var explicitImg = node.GetWidth(0);
            var w = explicitImg > 0 ? explicitImg : iw;
            if ((explicitImg <= 0f || node.Style.GetPropertyValueSafe("box-sizing") == "border-box") &&
                BoxEngine.TryResolveReplacedSize(node, 0f,
                    BoxEngine.InlineContainingHeight(node, viewportHeight), viewportHeight) is { Width: > 0f } sized)
                w = sized.Width;
            return (w, w);
        }

        // An explicit (non-auto, non-percent) width fixes both intrinsic sizes to the content width.
        var explicitW = node.GetWidth(0);
        if (explicitW > 0)
        {
            var fs = node.GetFontSize();
            var isBorderBox = node.Style.GetPropertyValueSafe("box-sizing") == "border-box";
            var contentW = explicitW;
            if (isBorderBox)
            {
                var pad = BoxPadding(node, viewportHeight, fs);
                var bord = node.GetBorderWidth();
                contentW = Math.Max(0f, explicitW - pad.Left - pad.Right - bord.Left - bord.Right);
            }
            return (contentW, contentW);
        }

        // §16.1: 'text-indent' shifts the box's FIRST line, so its intrinsic widths carry it
        // (both positive and negative indents — text-indent-intrinsic-001..004). A negative
        // indent can shrink the first line's contribution (clamped at 0) while subsequent lines
        // and later soft-wrap units keep their own widths, and max-content stays >= min-content.
        var indent = node.GetDirection() != "rtl" ? node.GetTextIndent(0f, node.GetFontSize()) : 0f;

        // Leaf text: measure directly.
        if (node.Children.Count == 0 && !string.IsNullOrEmpty(node.DisplayText))
        {
            var (tMin, tMax) = TextMinMax(node, indent);
            return (tMin, tMax);
        }

        // A table is sized by its COLUMNS, not by a line of inline content. Its rows and row
        // groups are neither block-level nor inline, so the generic walk below collected them
        // into an empty inline run and returned zero — which then shrink-to-fit a table inside a
        // float or an abs-pos box down to nothing.
        var nodeDisplay = node.GetDisplay();
        if (nodeDisplay is DisplayType.Table or DisplayType.InlineTable
            or DisplayType.TableRowGroup or DisplayType.TableRow)
            return TableMinMax(node, viewportHeight);

        // Container: block children stack (widest wins); consecutive inline children flow into a run
        // (min = widest atomic unit, max = widest line). Mirrors BoxEngine.LayoutChildrenImpl grouping.
        float min = 0f, max = 0f;
        var children = node.Children;
        var i = 0;
        var firstLinePending = indent != 0f;
        while (i < children.Count)
        {
            var child = children[i];
            var display = child.GetDisplay();
            if (display == DisplayType.None) { i++; continue; }

            var pos = child.GetPosition();
            if (pos == PositionType.Absolute || pos == PositionType.Fixed) { i++; continue; }

            var floatSide = child.TagName == "#text" ? FloatType.None : child.GetFloat();
            var isBlockLevel = floatSide == FloatType.None && display is DisplayType.Block or DisplayType.ListItem
                            or DisplayType.Flex or DisplayType.Table;

            if (isBlockLevel)
            {
                // Block-level: stacked — the container must be at least as wide as each one's
                // outer intrinsic width.
                var (cMin, cMax) = OuterMinMax(child, viewportHeight);
                min = Math.Max(min, cMin);
                max = Math.Max(max, cMax);
                firstLinePending = false;
                i++;
            }
            else
            {
                // Gather a maximal inline run, then measure it as a line.
                var toks = new List<InlineTok>();
                var pendingBoundarySpace = NoSpace;
                var atLineStart = true;
                while (i < children.Count)
                {
                    var c = children[i];
                    var d = c.GetDisplay();
                    if (d == DisplayType.None) { i++; continue; }
                    // Out-of-flow children take no part in the inline formatting context (§9.2.1,
                    // §10.1): an abs-pos/fixed box blockifies to display:block, and letting the
                    // block check below break the run on it split abspos-inline-007-ref's
                    // inline-block into two "lines" — the restart re-armed the line-start rule
                    // mid-line (dropping the boundary space before the next atom) and max-content
                    // became the widest run instead of the single unwrapped line (100px against
                    // the 160px the line actually lays out, wrapping the filler spuriously).
                    if (c.GetPosition() is PositionType.Absolute or PositionType.Fixed) { i++; continue; }
                    if (c.TagName != "#text" && c.GetFloat() != FloatType.None &&
                        c.GetPosition() is not (PositionType.Absolute or PositionType.Fixed))
                    {
                        // §9.5 / §10.3.5: a float among inline content sits BESIDE the line it is
                        // met on, so the run's max-content carries its outer width next to the
                        // line's (text-indent-012: float + indent + inline-block = 200px); it is
                        // its own unit for min-content. It is no rendered predecessor for the
                        // §16.6.1 boundary space, and floats side by side sum as well. Stacking
                        // it instead shrank the box to the widest of the two and wrapped the line
                        // under the float.
                        var (fMin, fMax) = OuterMinMax(c, viewportHeight);
                        toks.Add(new InlineTok(false, fMin, fMax, IsFloat: true));
                        i++;
                        continue;
                    }
                    if (d is DisplayType.Block or DisplayType.ListItem or DisplayType.Flex or DisplayType.Table) break;
                    FlattenInline(c, viewportHeight, toks, ref pendingBoundarySpace, ref atLineStart);
                    i++;
                }
                // The block's first line opens this run: its first unit carries the indent (§16.1).
                // For min-content the first unit's indented width clamps at 0; for max-content
                // keep the signed indent so later tokens on the same first line add to it, and
                // RunMinMax ensures max >= min.
                // A float is not line content: the indent goes to the first unit the line holds,
                // and a run with no line content (whitespace and floats only) leaves the first
                // formatted line to the content after it.
                var firstTok = toks.FindIndex(t => !t.IsBreak && !t.IsFloat);
                if (firstLinePending && firstTok >= 0)
                {
                    toks[firstTok] = toks[firstTok] with
                    {
                        Min = Math.Max(0f, toks[firstTok].Min + indent),
                        Max = toks[firstTok].Max + indent
                    };
                    firstLinePending = false;
                }
                var (rMin, rMax) = RunMinMax(toks);
                min = Math.Max(min, rMin);
                max = Math.Max(max, rMax);
            }
        }
        return (min, max);
    }

    /// <summary>
    /// Intrinsic widths of a table box. Cells in a row sit side by side, so a row sums its cells;
    /// a table (or row group) is as wide as its widest row. The border-spacing that
    /// <see cref="TableEngine.MeasureTableWidth"/> and <see cref="TableEngine.LayoutTable"/> will
    /// consume is part of the table's intrinsic width (§17.6.1) — omitting it made every
    /// shrink-to-fit table (floats, abs-pos overlays) lay out narrower than its own max-content,
    /// wrapping cell text that fit on one line.
    /// </summary>
    private static (float Min, float Max) TableMinMax(LayoutNode node, float viewportHeight)
    {
        var display = node.GetDisplay();
        // Tables and row groups size by their COLUMNS (§17.5.2.1's preferred width): the
        // per-column max across rows, summed. Delegating to the layout side's own measure
        // keeps shrink-to-fit identical to the width the table actually gets — taking the
        // widest ROW under-measured whenever rows distribute their columns differently
        // (a lone wide cell under five narrow ones measured 276px against a 439px layout).
        if (display is DisplayType.Table or DisplayType.InlineTable or DisplayType.TableRowGroup)
        {
            var (sumMin, sumMax, cols) = TableEngine.MeasureTableContentWidths(node, 0f, viewportHeight);
            if (cols == 0) sumMin = sumMax = 0f;
            // §17.4: the captions sit in the wrapper across the table box, and the table is never
            // narrower than its widest caption's minimum (TableEngine.MeasureTableWidth's floor,
            // CSS Tables 3 CAPMIN) — a float around a table whose caption has 'margin-right:
            // 50px' shrank to the empty grid's 0px (margin-right-applies-to-015).
            if (display != DisplayType.TableRowGroup)
            {
                var captionFloor = TableEngine.CaptionContentFloor(node, 0f, viewportHeight);
                sumMin = Math.Max(sumMin, captionFloor);
                sumMax = Math.Max(sumMax, captionFloor);
            }
            return (sumMin, sumMax);
        }

        var sumsChildren = display == DisplayType.TableRow;
        var collapse = TableEngine.IsBorderCollapse(node);
        var spacing = collapse ? 0f : TableEngine.GetBorderSpacing(node).Horizontal;
        float min = 0f, max = 0f;

        foreach (var child in node.Children)
        {
            if (child.GetDisplay() == DisplayType.None) continue;
            // Whitespace between rows/cells is not content (§17.2.1 discards it).
            if (child.TagName == "#text" && string.IsNullOrWhiteSpace(child.DisplayText)) continue;

            var (cMin, cMax) = OuterMinMax(child, viewportHeight);
            if (sumsChildren) { min += cMin; max += cMax; }
            else { min = Math.Max(min, cMin); max = Math.Max(max, cMax); }
        }
        if (!sumsChildren) return (min, max);

        // A row sums its cells: the spacing around and between them is part of the row's
        // width, exactly as MeasureTableWidth's `spacing * (colCount + 1)` total.
        var rendered = 0;
        foreach (var child in node.Children)
            if (child.GetDisplay() != DisplayType.None &&
                !(child.TagName == "#text" && string.IsNullOrWhiteSpace(child.DisplayText)))
                rendered++;
        min += spacing * (rendered + 1);
        max += spacing * (rendered + 1);
        return (min, max);
    }

    /// <summary>The box's padding for intrinsic sizing. §17.6.2: "in this model, a table does
    /// not have padding" — a collapsing-model table's 'padding' is ignored, as BoxEngine.Block
    /// already ignores it in layout; the float shrink-wrapping such a table added it back
    /// (collapsing-border-model-013/014: a 100px table measured 300px / 200px).</summary>
    private static EdgeSizes BoxPadding(LayoutNode node, float viewportHeight, float fs) =>
        node.GetDisplay() is DisplayType.Table or DisplayType.InlineTable && TableEngine.IsBorderCollapse(node)
            ? default
            : node.GetPadding(0, viewportHeight, fs);

    /// <summary>
    /// The node's intrinsic (min, max) widths including its own horizontal margin, border and
    /// padding, and clamped by an explicit <c>min-width</c>/<c>max-width</c> (percentages ignored —
    /// the containing block is indefinite here).
    /// </summary>
    public static (float Min, float Max) OuterMinMax(LayoutNode node, float viewportHeight)
    {
        if (node.GetDisplay() == DisplayType.None) return (0f, 0f);

        var (cMin, cMax) = ContentMinMax(node, viewportHeight);

        var fs = node.GetFontSize();
        // min-width / max-width clamp the content box. Skip percentage bases (indefinite CB).
        if (!IsPercent(node, "max-width"))
        {
            var maxW = node.GetMaxWidth(0, fs);
            if (maxW < float.PositiveInfinity) { cMin = Math.Min(cMin, maxW); cMax = Math.Min(cMax, maxW); }
        }
        if (!IsPercent(node, "min-width"))
        {
            var minW = node.GetMinWidth(0, fs);
            if (minW > 0f) { cMin = Math.Max(cMin, minW); cMax = Math.Max(cMax, minW); }
        }

        var pad = BoxPadding(node, viewportHeight, fs);
        var bord = node.GetBorderWidth();
        var marg = node.GetMargin(0, viewportHeight, fs);
        // The OUTER width is the margin box: a negative margin really does shrink the width the
        // parent must provide (margin-right-007's float holds an empty block with
        // 'margin-right: -2px' and a 2px border, so it shrink-to-fits to 0, not 2). 'auto' is not
        // a length here — the generic resolver centres it against a zero basis, so it must read 0
        // (margin-005 / margin-right-112's shrink-to-fit abs and float boxes).
        var margLeft = node.IsAutoMarginLeft() ? 0f : marg.Left;
        var margRight = node.IsAutoMarginRight() ? 0f : marg.Right;
        var extra = pad.Left + pad.Right + bord.Left + bord.Right + margLeft + margRight;
        return (Math.Max(0f, cMin + extra), Math.Max(0f, cMax + extra));
    }

    // ── Inline flattening ─────────────────────────────────────────────────────

    /// <summary>An atomic inline contribution (min == max for unbreakable units) or a forced break.</summary>
    private readonly record struct InlineTok(bool IsBreak, float Min, float Max, bool IsFloat = false);

    /// <summary>
    /// Flattens an inline subtree into a token stream: text words/atomic inlines become
    /// (min, max) atoms, <c>&lt;br&gt;</c> becomes a break, and an inline element's own horizontal
    /// padding/border/margin are emitted as unbreakable atoms around its content (they never wrap).
    /// <paramref name="pendingBoundarySpace"/> carries the §16.6.1 boundary rule across leaves:
    /// collapsible whitespace between two rendered atoms contributes exactly one space to
    /// max-content, whichever leaf carries it — dropping it under-measured runs that bound an
    /// atomic (an anonymous table) and wrapped abs-pos overlays that must not wrap.
    /// </summary>
    private static void FlattenInline(LayoutNode node, float viewportHeight, List<InlineTok> toks,
        ref float pendingBoundarySpace, ref bool atLineStart)
    {
        var display = node.GetDisplay();
        if (display == DisplayType.None) return;
        var pos = node.GetPosition();
        if (pos == PositionType.Absolute || pos == PositionType.Fixed) return;

        if (node.TagName == "BR") { toks.Add(new InlineTok(true, 0f, 0f)); atLineStart = true; return; }

        // Atomic inlines (inline-block, inline-flex, inline-table, images, or anything with an
        // explicit width) do not break internally — they contribute their full outer width to
        // both min and max. An inline-table MUST be measured through TableMinMax here: CollectInlineItems
        // consumes it as one atomic item sized by MeasureTableWidth (cell padding and border-spacing
        // included), so recursing into it as plain inline text under-measures the run and
        // shrink-to-fit containers (floats, abs-pos overlays) wrap their content spuriously.
        if (display is DisplayType.InlineBlock or DisplayType.InlineFlex or DisplayType.InlineTable
            || BoxEngine.IsReplacedImage(node)
            || node.GetWidth(0) > 0)
        {
            var (m, x) = OuterMinMax(node, viewportHeight);
            if (!atLineStart && pendingBoundarySpace >= 0f) { x += pendingBoundarySpace; pendingBoundarySpace = NoSpace; }
            atLineStart = false;
            toks.Add(new InlineTok(false, m, x));
            return;
        }

        if (node.Children.Count == 0 && !string.IsNullOrEmpty(node.DisplayText))
        {
            // A whitespace-only leaf emits no token — it only arms the boundary flag, so the
            // space between two rendered atoms is counted exactly once (by the atom that
            // follows, when it has a rendered predecessor). Emitting the space here AND at
            // the next atom double-counted every interior boundary and inflated the columns
            // of the infer-cells anonymous tables.
            var ws = node.GetWhiteSpace();
            var preservesLines = ws is WhiteSpace.Pre or WhiteSpace.PreWrap or WhiteSpace.PreLine;
            // §8.3/§8.4: a leaf non-replaced inline element (e.g. '<span style="margin-left:3em">X</span>')
            // contributes its own horizontal margin, border and padding to the inline run's
            // intrinsic widths, just like a wrapper inline with children below. Anonymous #text
            // nodes carry the parent's style and have no own box edges.
            float leafLeft = 0f, leafRight = 0f;
            if (!node.TagName.StartsWith('#') && display == DisplayType.Inline)
            {
                var lfs = node.GetFontSize();
                var lpad = node.GetPadding(0, viewportHeight, lfs);
                var lbord = node.GetBorderWidth();
                var lmarg = node.GetMargin(0, viewportHeight, lfs);
                leafLeft = lpad.Left + lbord.Left + Math.Max(0f, lmarg.Left);
                leafRight = lpad.Right + lbord.Right + Math.Max(0f, lmarg.Right);
            }
            if (preservesLines && node.RenderedText().Contains('\n'))
            {
                // §16.6: preserved newlines (pre / pre-wrap / pre-line) are forced line breaks
                // in intrinsic sizing too — without splitting here, lines inside <pre> summed
                // into one max-content line (text-indent-intrinsic-001..004).
                var rawLines = node.RenderedText().Split('\n');
                using var font = TextMeasure.CreateFont(node);
                var noWrap = ws == WhiteSpace.Pre;
                if (leafLeft > 0f)
                {
                    if (!atLineStart && pendingBoundarySpace >= 0f) { leafLeft += pendingBoundarySpace; pendingBoundarySpace = NoSpace; }
                    atLineStart = false;
                    toks.Add(new InlineTok(false, leafLeft, leafLeft));
                }
                for (var li = 0; li < rawLines.Length; li++)
                {
                    if (li > 0)
                    {
                        toks.Add(new InlineTok(true, 0f, 0f));
                        atLineStart = true;
                        pendingBoundarySpace = NoSpace;
                    }
                    var seg = rawLines[li];
                    if (seg.Length == 0) continue;
                    var lineText = ws is WhiteSpace.Pre or WhiteSpace.PreWrap
                        ? seg
                        : string.Join(' ', seg.Split(CssWhiteSpace, StringSplitOptions.RemoveEmptyEntries));
                    var segMax = Advance(lineText, font, node);
                    var segMin = noWrap ? segMax : 0f;
                    if (!noWrap)
                        foreach (var w in seg.Split(CssWhiteSpace, StringSplitOptions.RemoveEmptyEntries))
                            segMin = Math.Max(segMin, Advance(w, font, node));
                    if (segMax > 0f || segMin > 0f)
                    {
                        atLineStart = false;
                        toks.Add(new InlineTok(false, segMin, segMax));
                    }
                }
                if (leafRight > 0f)
                {
                    if (pendingBoundarySpace >= 0f) { leafRight += pendingBoundarySpace; pendingBoundarySpace = NoSpace; }
                    toks.Add(new InlineTok(false, leafRight, leafRight));
                }
                return;
            }
            if (node.DisplayText.IsCssWhiteSpaceOnly() && ws is not (WhiteSpace.Pre or WhiteSpace.PreWrap))
            {
                if (leafLeft + leafRight > 0f)
                {
                    var edges = leafLeft + leafRight;
                    if (!atLineStart && pendingBoundarySpace >= 0f) { edges += pendingBoundarySpace; pendingBoundarySpace = NoSpace; }
                    atLineStart = false;
                    toks.Add(new InlineTok(false, edges, edges));
                }
                ArmBoundarySpace(ref pendingBoundarySpace, node);
                return;
            }
            var (m, x) = TextMinMax(node);
            if (leafLeft > 0f || leafRight > 0f)
            {
                // Keep leading edge glued to the first word (or whole text) so min-content reflects
                // 'margin-left + X' as a single unbreakable unit (text-indent-intrinsic-001-ref).
                m += leafLeft + leafRight;
                x += leafLeft + leafRight;
            }
            AppendTextToken(node, toks, m, x, ref pendingBoundarySpace, ref atLineStart);
            return;
        }

        // Non-replaced inline element with children: its horizontal box model is unbreakable and
        // brackets the content on the same line.
        var fs = node.GetFontSize();
        var pad = node.GetPadding(0, viewportHeight, fs);
        var bord = node.GetBorderWidth();
        var marg = node.GetMargin(0, viewportHeight, fs);
        var left = pad.Left + bord.Left + Math.Max(0f, marg.Left);
        var right = pad.Right + bord.Right + Math.Max(0f, marg.Right);
        if (left > 0f)
        {
            if (!atLineStart && pendingBoundarySpace >= 0f) { left += pendingBoundarySpace; pendingBoundarySpace = NoSpace; }
            atLineStart = false;
            toks.Add(new InlineTok(false, left, left));
        }
        // §16.6.1: an inline element whose source text was only collapsible white space
        // ('<span class="normal"> </span>') had its DisplayText trimmed by the parser, yet
        // it still contributes one collapsible boundary space (white-space-mixed-002).
        if (node.Children.Count == 0 && BoxEngine.HoldsOnlyCollapsibleSpace(node))
            ArmBoundarySpace(ref pendingBoundarySpace, node);
        foreach (var child in node.Children)
            FlattenInline(child, viewportHeight, toks, ref pendingBoundarySpace, ref atLineStart);
        if (right > 0f)
        {
            if (pendingBoundarySpace >= 0f) { right += pendingBoundarySpace; pendingBoundarySpace = NoSpace; }
            toks.Add(new InlineTok(false, right, right));
        }
    }

    /// <summary>Emits a text token with the boundary-space rule applied: the space a collapsing
    /// leaf carries toward rendered content on either side counts once toward max-content. A
    /// whitespace-only leaf measures one space via TextMinMax's fallback and just propagates the
    /// boundary; a content leaf whose raw text starts (or inherits) collapsible whitespace adds
    /// the one space its measured line excluded.</summary>
    private static void AppendTextToken(LayoutNode node, List<InlineTok> toks, float min, float max,
        ref float pendingBoundarySpace, ref bool atLineStart)
    {
        var raw = node.RenderedText();
        var ws = node.GetWhiteSpace();
        var collapses = ws is not (WhiteSpace.Pre or WhiteSpace.PreWrap);
        if (collapses && !string.IsNullOrEmpty(raw))
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                ArmBoundarySpace(ref pendingBoundarySpace, node);
            }
            else
            {
                var startsWithWs = char.IsWhiteSpace(raw[0]) || node.TrimmedLeadingSpace;
                var endsWithWs = char.IsWhiteSpace(raw[^1]) || node.TrimmedTrailingSpace;
                // A space joins rendered content on either side — at a LINE START (the run
                // start, or right after a forced break) there is no rendered predecessor and a
                // collapsible space collapses (§16.6.1): a float's max-content must not count
                // it, or the shrink-to-fit box runs one space wider than the line it lays out
                // (floats-124's trailing red).
                if (!atLineStart && (pendingBoundarySpace >= 0f || startsWithWs) && max > 0f)
                    max += pendingBoundarySpace >= 0f ? pendingBoundarySpace : SpaceWidth(node);
                pendingBoundarySpace = endsWithWs ? SpaceWidth(node) : NoSpace;
                atLineStart = false;
            }
        }
        else if (!collapses && max > 0f)
        {
            // CSS 2.1 §16.6.1: a collapsible space preceding preserved (pre/pre-wrap) content —
            // including a preserved space — is NOT removed; flush any armed boundary space here
            // (white-space-mixed-002: '[<normal> </normal><pre> </pre>...]').
            if (!atLineStart && pendingBoundarySpace >= 0f)
            {
                max += pendingBoundarySpace;
                pendingBoundarySpace = NoSpace;
            }
            atLineStart = false;
        }
        toks.Add(new InlineTok(false, min, max));
    }

    /// <summary>No collapsible space is pending at the run's boundary.</summary>
    private const float NoSpace = -1f;

    /// <summary>§16.6.1: of a sequence of collapsible spaces across inline boundaries the FIRST
    /// survives, so the pending boundary space keeps the width of the box it came from — the
    /// line layout renders it in that box's font. Measuring it with the font of the atom that
    /// follows made a 'font-size: 0' float's '&lt;span&gt;X&lt;/span&gt; &lt;span&gt;X&lt;/span&gt;' one
    /// 50px space wider than its 100px line (table-vertical-align-baseline-009's red strip).</summary>
    private static void ArmBoundarySpace(ref float pendingSpace, LayoutNode node)
    {
        if (pendingSpace < 0f) pendingSpace = SpaceWidth(node);
    }

    private static float SpaceWidth(LayoutNode node)
    {
        using var font = TextMeasure.CreateFont(node);
        return Advance(" ", font, node);
    }

    /// <summary>
    /// The advance <paramref name="text"/> takes when laid out: CSS 2.1 §16.4 'letter-spacing'
    /// and 'word-spacing' widen it, and line breaking fits the spaced width
    /// (<see cref="TextMeasure.MeasureLaidOut"/>), so the intrinsic widths must count them too.
    /// Without them a shrink-to-fit box holding 'XXXXX XXXXXX' under 'word-spacing: 10em' came
    /// out 10em narrower than its own line, which then wrapped (word-spacing-applies-to-005).
    /// Unspaced text keeps the primary face's plain advance.
    /// </summary>
    internal static float Advance(string text, SKFont font, LayoutNode node)
    {
        var (ls, ws) = TextMeasure.SpacingOf(node);
        return ls == 0f && ws == 0f && !Drawer.IsSmallCaps(node)
            ? TextMeasure.MeasureRun(text, font, node)
            : TextMeasure.MeasureWithSpacing(text, font, ls, ws, node: node);
    }

    /// <summary>
    /// Reduces a flattened inline run to (min, max): min-content is the widest single atom (everything
    /// else can wrap away); max-content is the widest line, where lines are delimited by forced breaks
    /// and each atom on a line is summed.
    /// </summary>
    private static (float Min, float Max) RunMinMax(List<InlineTok> toks)
    {
        float min = 0f, maxLine = 0f, maxBest = 0f;
        foreach (var t in toks)
        {
            if (t.IsBreak) { maxBest = Math.Max(maxBest, maxLine); maxLine = 0f; continue; }
            min = Math.Max(min, t.Min);
            maxLine += t.Max;
        }
        maxBest = Math.Max(maxBest, maxLine);
        return (min, Math.Max(min, maxBest));
    }

    // ── Text ───────────────────────────────────────────────────────────────────

    /// <summary>
    /// Intrinsic widths of a text leaf. max-content is the text on one line; min-content is the widest
    /// word. When white-space forbids wrapping (nowrap/pre) the two are equal; when it preserves line
    /// breaks (pre/pre-wrap/pre-line) max-content is the widest hard line.
    /// </summary>
    /// <summary>The width of a leaf's first unbreakable unit (its first word, or the whole
    /// text when it does not wrap).</summary>
    private static float FirstUnitWidth(LayoutNode node)
    {
        var text = node.RenderedText().TrimStart();
        if (text.Length == 0) return 0f;
        using var font = TextMeasure.CreateFont(node);
        if (node.GetWhiteSpace() is WhiteSpace.NoWrap or WhiteSpace.Pre) return Advance(text, font, node);
        var end = text.IndexOfAny(CssWhiteSpace);
        return Advance(end < 0 ? text : text[..end], font, node);
    }

    /// <summary>The min/max-content widths of a node's own text (its DisplayText).</summary>
    internal static (float Min, float Max) LeafTextMinMax(LayoutNode node) => TextMinMax(node);

    private static (float Min, float Max) TextMinMax(LayoutNode node, float firstLineIndent = 0f)
    {
        // UAX #9 X9 / §5.2: explicit bidi embedding controls (RLE/LRE/RLO/LRO/PDF) occupy zero
        // advance and must not inflate shrink-to-fit widths (bidi-007b, bidi-010b). Nor do the
        // default-ignorable marks (RLM/LRM/ZWSP, Unicode §5.21), whose ink and advance
        // TextMeasure drops as well — Consolas advances a ZWSP 11px.
        var text = TextMeasure.WithoutInvisibleMarks(Bidi.WithoutExplicitFormatting(node.RenderedText()));
        if (string.IsNullOrEmpty(text)) return (0f, 0f);

        using var font = TextMeasure.CreateFont(node);
        var ws = node.GetWhiteSpace();
        var preservesLines = ws is WhiteSpace.Pre or WhiteSpace.PreWrap or WhiteSpace.PreLine;
        var noWrap = ws is WhiteSpace.NoWrap or WhiteSpace.Pre;

        // max-content: widest hard line (collapsing runs of whitespace into a single space, unless
        // pre keeps them — but pre's newlines are the only breaks that matter for width here).
        float max = 0f;
        var rawLines = preservesLines ? text.Split('\n') : [text];
        for (var li = 0; li < rawLines.Length; li++)
        {
            var raw = rawLines[li];
            var line = ws is WhiteSpace.Pre or WhiteSpace.PreWrap
                ? raw
                : string.Join(' ', raw.Split(CssWhiteSpace, StringSplitOptions.RemoveEmptyEntries));
            var lineW = Advance(line, font, node);
            if (li == 0 && firstLineIndent != 0f) lineW = Math.Max(0f, lineW + firstLineIndent);
            max = Math.Max(max, lineW);
        }
        // A CSS whitespace-only leaf still renders one collapsible space when it sits between inline
        // content (§16.6.1) — shrink-to-fit widths that exclude it under-measure the run and force
        // spurious wraps inside abs-pos/float boxes. Do not widen zero-width characters (U+200B).
        if (max <= 0f && firstLineIndent == 0f && text.IsCssWhiteSpaceOnly())
            max = Advance(" ", font, node);

        if (noWrap) return (max, max);

        float min = 0f;
        var isFirstWord = true;
        foreach (var word in text.Split(CssWhiteSpace, StringSplitOptions.RemoveEmptyEntries))
        {
            var w = Advance(word, font, node);
            if (isFirstWord && firstLineIndent != 0f) w = Math.Max(0f, w + firstLineIndent);
            isFirstWord = false;
            min = Math.Max(min, w);
        }
        return (min, Math.Max(min, max));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>The white space CSS collapses and breaks at (§16.6.1). A no-break space is
    /// content: splitting on char.IsWhiteSpace measured '&amp;nbsp;x&amp;nbsp;' as 'x' and shrank
    /// its inline-block below the text it draws (inline-block-zorder-004).</summary>
    private static readonly char[] CssWhiteSpace = [' ', '\t', '\n', '\r', '\f'];

    /// <summary>True when the property's resolved value is a percentage (indefinite here).</summary>
    private static bool IsPercent(LayoutNode node, string prop)
    {
        var raw = node.TryResolveStyle(prop, out var ov) ? ov : node.Style.GetPropertyValueSafe(prop);
        return raw?.TrimEnd().EndsWith('%') == true;
    }
}
