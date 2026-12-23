using Lite.Extensions;
using Lite.Models;
using SkiaSharp;

namespace Lite.Layout;

internal static partial class BoxEngine
{
    /// <summary>The ::first-line styles that govern <paramref name="node"/>'s first line
    /// (§5.12.1): its own, or an ancestor block's when <paramref name="node"/> sits on that
    /// ancestor's first formatted line. A preceding block child, &lt;br&gt;, or preserved newline
    /// already consumed/ended the parent's first line (first-line-pseudo-002/005,
    /// first-line-selector-010). When <paramref name="node"/> is inside an inline-block on an
    /// ancestor's first line, <paramref name="appliesToAllLines"/> is true because the entire
    /// atomic inline sits inside the ancestor's ::first-line and inherits from it
    /// (first-line-selector-011).</summary>
    internal static Dictionary<string, string>? FirstLineStylesOf(LayoutNode node) =>
        FirstLineStylesOf(node, out _);

    internal static Dictionary<string, string>? FirstLineStylesOf(LayoutNode node, out bool appliesToAllLines)
    {
        appliesToAllLines = false;
        // Line layout has settled which of its fragments are on the first line, and their style.
        if (node.FirstLineKnown) return null;
        if (node.FirstLineStyles is { } own) return own;

        var cur = node;
        var insideAtomicInline = false;
        while (cur.Parent is { } parent)
        {
            var parentDisp = parent.GetDisplay();
            var parentIsAtomic = !parent.TagName.StartsWith('#') &&
                parentDisp is DisplayType.InlineBlock or DisplayType.InlineTable or DisplayType.InlineFlex;

            // Inside an atomic inline (e.g. inline-block), every line of the atomic box inherits
            // from an ancestor's ::first-line if the atomic box itself sits on that ancestor's
            // first formatted line (§5.12.1).
            if (parentIsAtomic)
            {
                insideAtomicInline = true;
                cur = parent;
                continue;
            }

            if (!IsOnParentsFirstLine(cur, parent)) return null;

            if (parent.FirstLineStyles is { } inherited)
            {
                appliesToAllLines = insideAtomicInline ||
                    (!cur.TagName.StartsWith('#') &&
                     cur.GetDisplay() is DisplayType.InlineBlock or DisplayType.InlineTable or DisplayType.InlineFlex);
                return inherited;
            }

            // Continue climbing only through inline wrappers or first-child blocks.
            if (parentDisp is not (DisplayType.Inline or DisplayType.Block or DisplayType.ListItem))
                return null;
            cur = parent;
        }
        return null;
    }

    private static bool IsOnParentsFirstLine(LayoutNode node, LayoutNode parent)
    {
        var nodeIsBlock = !node.TagName.StartsWith('#') &&
            node.GetDisplay() is DisplayType.Block or DisplayType.ListItem or DisplayType.Flex
                or DisplayType.Table or DisplayType.TableRowGroup or DisplayType.TableRow or DisplayType.TableCell;

        foreach (var c in parent.Children)
        {
            if (ReferenceEquals(c, node)) return true;
            if (c.TagName is "#comment" or "#pi") continue;
            if (c.GetDisplay() == DisplayType.None || c.GetPosition() is PositionType.Absolute or PositionType.Fixed ||
                c.GetFloat() != FloatType.None) continue;

            if (c.TagName == "BR") return false;

            if (c.TagName.StartsWith('#'))
            {
                var ws = c.GetWhiteSpace();
                if (ws is WhiteSpace.Pre or WhiteSpace.PreWrap or WhiteSpace.PreLine && c.DisplayText.Contains('\n'))
                    return false;
                if (c.DisplayText.IsCssWhiteSpaceOnly() && ws is not (WhiteSpace.Pre or WhiteSpace.PreWrap))
                    continue;
                // Non-empty inline text precedes a block-level node → anonymous block consumed line 1.
                if (nodeIsBlock) return false;
                continue;
            }

            var d = c.GetDisplay();
            if (d is DisplayType.Block or DisplayType.ListItem or DisplayType.Flex
                or DisplayType.Table or DisplayType.TableRowGroup or DisplayType.TableRow or DisplayType.TableCell)
                return false;

            if (nodeIsBlock) return false;
        }
        return false;
    }

    /// <summary>The ::first-line 'text-transform' of <paramref name="node"/>'s first line.</summary>
    internal static TextTransform FirstLineTransform(LayoutNode node) =>
        FirstLineStylesOf(node) is { } styles && styles.TryGetValue("text-transform", out var value)
            ? value.Trim().ToLowerInvariant() switch
            {
                "uppercase" => TextTransform.Uppercase,
                "lowercase" => TextTransform.Lowercase,
                "capitalize" => TextTransform.Capitalize,
                _ => TextTransform.None,
            }
            : TextTransform.None;

    /// <summary>The ::first-line declarations that change how the first line's text is set: its
    /// font, line height, spacing and decorations (CSS 2.1 §5.12.1 lists them all).</summary>
    private static readonly string[] s_firstLineTextProperties =
    [
        "font", "font-size", "font-family", "font-weight", "font-style", "font-variant", "line-height",
        "letter-spacing", "word-spacing", "text-decoration", "text-decoration-line",
    ];

    /// <summary>
    /// CSS 2.1 §5.12.1: a block's ::first-line can set the font, 'line-height', the spacing and
    /// the decorations of its first formatted line. Returns a synthetic node carrying those
    /// declarations over the block's own, whose parent is the block (the pseudo-element inherits
    /// from it), so the font, metric and spacing helpers resolve the first line's values the same
    /// way they resolve an element's. Null when the block's own ::first-line sets none of them,
    /// or for text whose first line is not the block's own wrap: an inline or a float's content
    /// (the painter drops ::first-line there too).
    /// </summary>
    internal static LayoutNode? FirstLineTextNode(LayoutNode node)
    {
        if (node.FirstLineStyles is not { } styles || node.TagName.StartsWith('#') ||
            node.GetDisplay() is DisplayType.Inline)
            return null;
        if (!s_firstLineTextProperties.Any(styles.ContainsKey)) return null;
        for (var n = node; n is not null && n.TagName != "HTML"; n = n.Parent)
            if (n.GetFloat() != FloatType.None) return null;

        var proxy = new LayoutNode(null, "#first-line", node.DisplayText, node.Style) { Parent = node };
        // The block's own declarations hold for the first line too, except the ones a child
        // resolves against its parent: font-size, font-weight and line-height must be
        // INHERITED (as computed values) through the parent link, not re-resolved here.
        foreach (var (p, v) in node.StyleOverrides)
            if (p is not ("font-size" or "font-weight" or "line-height"))
                proxy.StyleOverrides[p] = v;
        foreach (var (p, v) in styles)
            if (p != "content") proxy.StyleOverrides[p] = v;
        return proxy;
    }

    /// <summary>The height a percentage 'height' on an inline replaced box resolves against
    /// (§10.5): the specified height of its containing block — the nearest block ancestor. When
    /// that height depends on content ('auto', or a percentage of an auto height) the percentage
    /// computes to 'auto', signalled by 0 (inline-replaced-height-008: 'height: 1%' resolved
    /// against the viewport and squashed the image to 24px). The root's containing block is the
    /// initial one, the viewport's height.</summary>
    internal static float InlineContainingHeight(LayoutNode node, float viewportHeight)
    {
        for (var a = node.Parent; a is not null; a = a.Parent)
        {
            if (a.TagName.StartsWith('#') || a.GetDisplay() is DisplayType.Inline) continue;
            if (a.TagName == "HTML" && a.IsAutoHeight()) return viewportHeight;
            if (a.IsAutoHeight() || RawStyle(a, "height")?.Trim().EndsWith('%') == true) return 0f;
            var height = Math.Max(0f, a.GetHeight(0f, 0, viewportHeight));
            // §11.1.1: "Any space taken up by the scrollbars should be taken out of (subtracted
            // from the dimensions of) the containing block formed by the element with the
            // scrollbars." An 'overflow: scroll' containing block always generates a horizontal
            // bar, so a child's percentage height resolves against the height left above that
            // bar — absolute-non-replaced-width-028: the image is 100px minus the bar's gutter,
            // and its auto width follows the intrinsic ratio from THAT height.
            if (a.GetOverflow() == OverflowType.Scroll && a.TagName is not ("HTML" or "BODY"))
                height = Math.Max(0f, height - ScrollGutter);
            return height;
        }
        return viewportHeight;
    }

    /// <summary>The size an INLINE replaced item reserves: <see cref="TryResolveReplacedSize"/>'s
    /// answer is final whenever a dimension was specified (a specified 0 is a size, not 'auto' —
    /// empty-cells-007's 0x0 image); the intrinsic fallbacks only cover the auto case where
    /// nothing is known yet (an unloaded image without width/height attributes).</summary>
    private static (float Width, float Height) InlineReplacedSize(
        LayoutNode node, float maxWidth, float viewportHeight)
    {
        var sized = TryResolveReplacedSize(node, maxWidth, InlineContainingHeight(node, viewportHeight), viewportHeight) ?? default;
        var specW = !node.IsAutoWidth() && RawStyle(node, "width")?.Trim().EndsWith('%') != true;
        var specH = !node.IsAutoHeight() && RawStyle(node, "height")?.Trim().EndsWith('%') != true;
        var w = sized.Width > 0 ? sized.Width
            : specW ? 0f
            : node.IntrinsicWidth > 0 ? (float)node.IntrinsicWidth : node.Image?.Width ?? 100f;
        var h = sized.Height > 0 ? sized.Height
            : specH ? Math.Max(0f, sized.Height)
            : node.IntrinsicHeight > 0 ? (float)node.IntrinsicHeight : node.Image?.Height ?? 100f;
        return (w, h);
    }

    // -------------------------------------------------------------------------
    // Inline formatting context
    // -------------------------------------------------------------------------

    /// <summary>
    /// Lays out a run of inline/inline-block nodes within a line box.
    /// Returns total height consumed by all line boxes.
    /// <para>CSS 2.1 §9.5: floats shorten the line boxes they are beside, and each line box gets
    /// its own band — a float that ends partway down the run stops narrowing the lines below it,
    /// which is how text flows around a float. <paramref name="floats"/> is the block formatting
    /// context's active-float list and <paramref name="originX"/>/<paramref name="maxWidth"/>
    /// the containing block's full content band; the band actually available is recomputed for
    /// every line.</para>
    /// </summary>
    /// <param name="lastLineTop">Offset from <paramref name="originY"/> to the top of the LAST line
    /// box this run produced, and <paramref name="lastLineWidth"/> the width its content used.
    /// A float that follows this run belongs on that line if it still fits (CSS 2.1 §9.5.1).</param>
    private static float LayoutInlineRun(
        List<LayoutNode> nodes,
        float originX, float originY,
        float maxWidth,
        float viewportWidth, float viewportHeight,
        List<ActiveFloat> floats,
        out float lastLineTop, out float lastLineWidth,
        float firstLineIndent = 0f, float containingBlockHeight = 0f, float? firstLineRunTop = null)
    {
        lastLineTop = 0f;
        lastLineWidth = 0f;
        // The run that holds the container's first line box records that line's edges on the
        // container (LayoutNode.FirstLineEdges); clear a record an earlier layout left behind.
        var firstLineOwner = firstLineRunTop.HasValue && nodes.Count > 0 ? nodes[0].Parent : null;
        if (firstLineOwner is not null) firstLineOwner.FirstLineEdges = null;
        var items = new List<InlineItem>();
        // Items are measured against the first line's band; a line that turns out wider re-measures
        // its text below.
        var (firstX, firstW) = AvailableBand(floats, originY, 1, originX, maxWidth);
        // CSS 2.1 §16.2 / UAX #9: a block carrying an active RTL override with edge-bearing
        // inline boxes renders its inline content in reverse visual order — the top-level child
        // sequence reverses here (keyed on the container only: an inline override further down
        // reverses its OWN content, not its siblings), and each text leaf reverses through
        // RenderedText. The legacy reversal owns the scopes whose §8.6 physical-side edges it
        // models; an edge-less scope routes to the paragraph-level pass below.
        if (nodes.Count > 0 && nodes[0].Parent is { } runBlock && runBlock.BidiReversesContentForLayout())
            nodes = nodes.AsEnumerable().Reverse().ToList();
        CollectInlineItems(nodes, items, firstW, viewportWidth, viewportHeight, containingBlockHeight);

        // §5.12.1: the run that holds the block's first line starts out in the ::first-line styles.
        var firstLineStyles = nodes.Count > 0 ? FirstLineStylesForRun(nodes[0].Parent) : null;
        var onFirstLine = firstLineStyles is not null && firstLineOwner is not null;
        if (onFirstLine) EnterFirstLine(items, nodes[0].Parent!, firstLineStyles!);

        // §16.2 / UAX #9: an RTL paragraph or an embed scope reorders its inline content
        // visually. The paragraph-level pass runs before the line loop — it engages only when
        // the composed run fits one band, because line breaking must stay on the logical order
        // (a wrapped RTL line re-evaluates the algorithm per line box). Paragraphs under an
        // active bidi-override scope keep the legacy whole-stream reversal above.
        // A WRAPPING run that carries explicit formatting characters or embed/override scopes
        // takes the per-line mode instead: levels resolve once over the whole logical stream,
        // the line loop below keeps breaking on the logical order, and each committed line box
        // reorders independently (UAX #9 §3.4 L1/L2) at emission.
        var runContainer = nodes.Count > 0 ? nodes[0].Parent : null;
        var wrappingBidi = TryBeginWrappingBidi(items, runContainer, firstW, floats.Count > 0);
        items = wrappingBidi ?? ReorderForBidi(items, runContainer, firstW) ?? items;

        if (items.Count == 0) return 0f;

        // CSS 2.1 §16.2: 'text-align' aligns the inline-level content of each LINE BOX, not just
        // text — an image, inline-block or inline-table on the line moves with it. It applies to
        // block containers and is inherited, so the value that governs this run is the containing
        // block's (an inline child may declare its own, which has no effect on the line box).
        // 'justify' is handled at paint time by Drawer.DrawWrappedText and left alone here.
        var container = runContainer;
        var lineAlign = (container ?? nodes[0]).GetTextAlign();
        // CSS Text 3 §7.2: the last line of the run and a line ended by a forced break take
        // 'text-align-last'. A §9.2.1.1 block-in-inline piece is a run of its own, so the line
        // before the block is a last line too (block-in-inline-align-last-001).
        var lastLineAlign = LastLineAlign(container ?? nodes[0], lineAlign);
        var finalLine = false;

        // The band available to the line under construction, as offsets from originX. Recomputed
        // for every line: a float only shortens the lines it is actually beside (§9.5).
        var lineY = 0f;

        // §9.5 rule 7: "if a shortened line box is too small to contain any content, it is shifted
        // downward until either it fits or there are no more floats present". Without this an
        // unbreakable word simply overflowed the narrow band beside the float.
        var firstContentW = FirstUnbreakableWidth(items);
        while (firstContentW + firstLineIndent > firstW + 0.5f)
        {
            var drop = NextFloatBottom(floats, originY + lineY);
            if (drop is not { } nextY) break;
            lineY = nextY - originY;
            (firstX, firstW) = AvailableBand(floats, originY + lineY, 1, originX, maxWidth);
        }

        var bandLeft = firstX - originX;
        var bandRight = bandLeft + firstW;
        var lineX = bandLeft + firstLineIndent;

        // Running CSS 2.1 §10.8.1 baseline-alignment accumulators for the line under construction:
        // maxAbove/maxBelow track the tallest reach above/below the shared baseline among items
        // aligned baseline/sub/super/middle; maxTopH/maxBottomH track the tallest 'top'/'bottom'
        // aligned items, which anchor to the line box's own edges instead of the baseline.
        var maxAbove = 0f;
        var maxBelow = 0f;
        // The below-baseline reach of a baseline-aligned box is SIGNED — its line-height box's
        // bottom edge, which sits ABOVE the baseline when the box's line-height is smaller than
        // the font's ascent (line-height: 0's reach is ascent − (ascent+descent)/2). maxBelow
        // keeps a 0 floor for the float-band heuristics; the committed line height takes the
        // signed max, so a line whose every box ends above the baseline is that short.
        var maxBelowSigned = float.NegativeInfinity;
        var maxTopH = 0f;
        var maxBottomH = 0f;
        // Whether anything on the current line aligns against the shared baseline. Only then does
        // maxBelow hold a real measurement rather than its 0 starting value.
        var hasBaselineItem = false;
        var lineEndsWithBreak = false;

        // §10.8.1's STRUT: every line box begins with a zero-width inline box carrying the block
        // container's own font and line-height, so a line holding nothing but a 96px image is
        // still at least as tall as the text that would have sat on its baseline. Measured once —
        // the strut's metrics come from the block, not from whatever lands on the line.
        var strutAbove = 0f;
        var strutBelow = 0f;
        if (container is not null) MeasureStrut(onFirstLine ? FirstLineBox(container, firstLineStyles!) : container);
        void MeasureStrut(LayoutNode container)
        {
            using var strutFont = TextMeasure.CreateFont(container);
            // §10.8.1's strut takes the container's line-height; under 'normal' that is the
            // font's own box INCLUDING its line gap, and the half-leading rule splits the gap
            // above and below the baseline (TextMeasure.NormalLineHeight).
            var strutLh = container.GetLineHeight(container.GetFontSize());
            strutAbove = TextMeasure.ComputeAscent(strutFont, strutLh);
            strutBelow = strutLh - strutAbove;
        }

        var placed = new List<(InlineItem item, float relX, float relY)>();
        // Which line each placed entry landed on — the §8.4/§8.6 wrapper-fragment assembly
        // groups a wrapper's edges and content per line below.
        var placedLine = new List<int>();
        var currentLine = 0;
        // The width each justified line has to spare (§16.2), shared out when its items are emitted.
        var justifySlack = new Dictionary<int, float>();
        var lineStart = 0;

        // Locals rather than the out parameters directly: C# forbids touching an 'out' parameter
        // from inside a local function.
        var committedLineTop = 0f;
        var committedLineWidth = 0f;
        // Whether any line box has committed yet: a float following the first line may join it
        // (§9.5.1 rule 6), but before any commit there is no open line to join.
        var hasCommittedLine = false;

        // §9.4.2's test for a line box that "exists": any in-flow content at all — text that is
        // not purely collapsible whitespace, a replaced box, an inline-block/flex/table, or a
        // forced break.
        bool LineHasContent()
        {
            if (lineEndsWithBreak) return true;
            for (var k = lineStart; k < placed.Count; k++)
            {
                var it = placed[k].item;
                if (it.Kind is InlineItemKind.OutOfFlow or InlineItemKind.Strut) continue;
                // An empty text segment (e.g. after splitting a trailing '\n' in white-space: pre)
                // carries no glyphs or spaces and does not give the line box height (§9.4.2;
                // white-space-mixed-001's trailing newline before </div>).
                if (it.Kind == InlineItemKind.Text && string.IsNullOrEmpty(it.Text)) continue;
                // A no-break space is content (§16.6.1 collapses only CSS white space), and so
                // is PRESERVED white space (§9.4.2): a 'white-space: pre' span holding one space
                // makes a real line (white-space-processing-046).
                if (it.Kind == InlineItemKind.Text && (it.Text ?? "").IsCssWhiteSpaceOnly() &&
                    it.Node.GetWhiteSpace() is not (WhiteSpace.Pre or WhiteSpace.PreWrap)) continue;
                return true;
            }
            return false;
        }

        // §16.6.1 (step 4 of the white-space processing model): a collapsible space at the END
        // of a line is removed, also when closing inline-box edges follow it on that line, so
        // those edges close up on the last glyph. Since leaf inline text keeps its boundary
        // spaces (CollectInlineItems), '...text </span></span>' ended the line with a space
        // the span's border then reached over (border-color-012, the block-in-inline-append
        // references). The run that is the line's very last item is handled where its line
        // width and wrapper fragments are folded.
        void TrimSpaceBeforeClosingEdges()
        {
            for (var k = placed.Count - 1; k >= lineStart; k--)
            {
                var it = placed[k].item;
                if (it.Kind is InlineItemKind.InlineEdge or InlineItemKind.OutOfFlow or
                    InlineItemKind.Float or InlineItemKind.Strut) continue;
                if (it.Kind == InlineItemKind.Text && it.Width <= 0f && (it.Text ?? "").IsCssWhiteSpaceOnly()) continue;
                if (k == placed.Count - 1 || !IsSingleLineText(it) || it.Text is not { Length: > 0 } text ||
                    !IsBreakSpace(text[^1]) || it.Node.GetWhiteSpace() is WhiteSpace.Pre or WhiteSpace.PreWrap)
                    return;
                var trimmedText = text.TrimEndCss();
                using var trimFont = TextMeasure.CreateFont(it.Look);
                var (trimLs, trimWsp) = TextMeasure.SpacingOf(it.Look);
                var trimmedW = TextMeasure.MeasureSingleLine(trimmedText, trimFont, -1f, trimLs, trimWsp, it.Look).Width;
                var delta = it.Width - trimmedW;
                if (delta <= 0f) return;
                placed[k] = (it with { Text = trimmedText, Width = trimmedW, ContentW = trimmedW,
                                       BidiRuns = SliceRuns(it, 0, trimmedText.Length) },
                             placed[k].relX, placed[k].relY);
                for (var j = k + 1; j < placed.Count; j++)
                    placed[j] = (placed[j].item, placed[j].relX - delta, placed[j].relY);
                return;
            }
        }

        void CommitLine()
        {
            TrimSpaceBeforeClosingEdges();
            // §16.6.1: a space at the end of a line is removed — the box it would have made is
            // gone from the line box, so its font's line-height box must not size the line
            // either. The removed runs still sit in `placed` (they paint nothing) but the line's
            // metrics come from the content range only: a trailing run in the block's own font
            // used to raise the line's above-reach and drop the baseline a pixel against every
            // other line (font-family-015's two zero-height lines must share one baseline).
            var lineEnd = placed.Count;
            while (lineEnd > lineStart)
            {
                var it = placed[lineEnd - 1].item;
                if (it.Kind == InlineItemKind.Text && (it.Text ?? "").IsCssWhiteSpaceOnly() &&
                    it.Node.GetWhiteSpace() is not (WhiteSpace.Pre or WhiteSpace.PreWrap))
                { lineEnd--; continue; }
                if (it.Kind is InlineItemKind.InlineEdge or InlineItemKind.OutOfFlow or
                    InlineItemKind.Float)
                { lineEnd--; continue; }
                break;
            }
            // Resolve the final line-box height: start from the baseline-aligned items' reach,
            // then grow outward (below for 'top', above for 'bottom') if those need more room.
            var (cAbove, cBelow, cBelowSigned, cTopH, cBottomH, cHasBaseline) =
                LineMetrics(placed, lineStart, lineEnd);
            var above = cAbove;
            var below = cBelow;
            // §9.4.2: a line with no content (only empty edgeless inline boxes) is zero-height.
            if (!LineHasContent()) { above = 0f; below = 0f; cTopH = 0f; cBottomH = 0f; }

            // The strut only counts on a line that actually has content. §9.4.2: a line box with
            // no text, no in-flow content and no inline box with non-zero edges is a ZERO-height
            // line box, so seeding the strut unconditionally would give every stray whitespace
            // node a line of its own.
            if (LineHasContent())
            {
                above = Math.Max(above, strutAbove);
                // §12.5.1: an 'outside' image marker stands on the first line's baseline.
                if (!hasCommittedLine && firstLineOwner?.OutsideMarkerImage is { } markerImage)
                    above = Math.Max(above, markerImage.Height);
                // The strut's own reach below the baseline can be NEGATIVE (a line-height smaller
                // than the font's ascent+descent gives negative half-leading), so it only counts
                // when nothing else has claimed room down there — clamping it to 0 would stretch a
                // `line-height: 10px` line back out to the full baseline.
                // §10.8.1: the line box's bottom edge is the LOWEST box bottom, signed — with
                // 'line-height: 0' every box (strut and text alike) ends ascent−(asc+desc)/2 above
                // the baseline, and the line box is 0 tall, not the half-ascent a 0 floor produces
                // (font-family-015's second line must share the first line's baseline). The signed
                // accumulator equals maxBelow whenever any box reaches below the baseline, so this
                // only bites on all-negative lines.
                below = cHasBaseline ? Math.Max(cBelowSigned, strutBelow) : strutBelow;
            }
            // §10.8.1: items hanging on a 'top'/'bottom' inline ancestor's baseline resolve their
            // reach from the whole line: the host's baseline sits its own reach (the tallest of
            // its hanging items, at least its strut) below the line-box edge it aligns to, and
            // every hanging item places from there. The host's reach also has to fit the line.
            var hostAbove = new Dictionary<LayoutNode, float>();
            var hostBelow = new Dictionary<LayoutNode, float>();
            if (LineHasContent())
                foreach (var (it, _, _) in placed.GetRange(lineStart, lineEnd - lineStart))
                {
                    if (it.Kind is InlineItemKind.OutOfFlow or InlineItemKind.InlineEdge) continue;
                    if (LineItemVerticalAlign(it.Node) is VerticalAlignType.Top or VerticalAlignType.Bottom) continue;
                    if (BaselineAnchorHost(it.Node, out var hVa) is not { } host) continue;
                    var abc = AboveBaselineComponent(it, LineItemVerticalAlign(it.Node));
                    if (hVa == VerticalAlignType.Top)
                    {
                        var (hAbove, _) = hostAbove.TryGetValue(host, out var a) ? (a, 0f) : InlineStrut(host);
                        hostAbove[host] = Math.Max(hAbove, abc);
                    }
                    else
                    {
                        var (_, hBelow) = hostBelow.TryGetValue(host, out var b) ? (0f, b) : InlineStrut(host);
                        hostBelow[host] = Math.Max(hBelow, it.Height - abc);
                    }
                }
            if (LineHasContent())
                foreach (var (it, _, _) in placed.GetRange(lineStart, lineEnd - lineStart))
                {
                    if (it.Kind is InlineItemKind.OutOfFlow or InlineItemKind.InlineEdge) continue;
                    if (LineItemVerticalAlign(it.Node) is VerticalAlignType.Top or VerticalAlignType.Bottom) continue;
                    if (BaselineAnchorHost(it.Node, out var hVa) is not { } host) continue;
                    var abc = AboveBaselineComponent(it, LineItemVerticalAlign(it.Node));
                    if (hVa == VerticalAlignType.Top)
                        cTopH = Math.Max(cTopH, hostAbove[host] - abc + it.Height);
                    else
                        cBottomH = Math.Max(cBottomH, hostBelow[host] + abc);
                }
            if (cTopH > above + below) below = cTopH - above;
            if (cBottomH > above + below) above = cBottomH - below;
            var thisLineHeight = above + below > 0f ? above + below : Math.Max(cTopH, cBottomH);

            // The line's used width, ignoring trailing collapsible whitespace — it is removed at
            // the end of a line (§16.6.1), so counting it would land a right-aligned line a space
            // short and would overstate how much room a following float needs.
            var lineRight = 0f;
            for (var k = placed.Count - 1; k >= lineStart; k--)
            {
                var (it, rx, _) = placed[k];
                if (it.Kind == InlineItemKind.OutOfFlow) continue;
                if (it.Kind is InlineItemKind.Text or InlineItemKind.LineBreak &&
                    string.IsNullOrWhiteSpace(it.Text)) continue;
                lineRight = rx + it.Width;
                // The last text run's own trailing collapsible spaces are removed too: a
                // right-aligned 'x ' line set its glyph one space short of the line end
                // (c5525-fltblck-000's third line).
                if (k == placed.Count - 1 && IsSingleLineText(it) &&
                    it.Text is { Length: > 0 } lastText && IsBreakSpace(lastText[^1]) &&
                    it.Node.GetWhiteSpace() is not (WhiteSpace.Pre or WhiteSpace.PreWrap))
                {
                    using var endFont = TextMeasure.CreateFont(it.Look);
                    var (endLs, endWsp) = TextMeasure.SpacingOf(it.Look);
                    lineRight = rx + TextMeasure.MeasureSingleLine(lastText.TrimEndCss(), endFont, -1f, endLs, endWsp, it.Look).Width;
                }
                break;
            }
            committedLineTop = lineY;
            // Reported to the caller as the width used WITHIN the line's band, so it can decide
            // whether a following float still fits on that line.
            committedLineWidth = Math.Max(0f, lineRight - bandLeft);

            // §16.2 horizontal alignment: shift the whole line by the space left unused in ITS
            // band (which floats may have narrowed), not in the containing block.
            var dx = 0f;
            var lineSlack = bandRight - lineRight;
            if (lineSlack < -0.01f)
            {
                // CSS Text 3 §7.1 (CSS 2.1 §16.2's alignment, made precise): content too long
                // for its line box is START-aligned and overflows the END edge, whatever
                // 'text-align' says — under 'direction: rtl' the start is the right edge, so the
                // line overflows to the left (text-align-white-space-005's underlay).
                if (container?.GetDirection() == "rtl") dx = lineSlack;
            }
            else if ((finalLine || lineEndsWithBreak ? lastLineAlign : lineAlign) is var align &&
                     align is TextAlign.Center or TextAlign.Right)
            {
                if (lineSlack > 0f) dx = align == TextAlign.Center ? lineSlack / 2f : lineSlack;
            }
            else if ((finalLine || lineEndsWithBreak ? lastLineAlign : lineAlign) == TextAlign.Justify && lineSlack > 0.01f)
                justifySlack[currentLine] = lineSlack;

            for (var k = lineStart; k < placed.Count; k++)
            {
                var (it, rx, _) = placed[k];
                var vAlign = LineItemVerticalAlign(it.Node);
                float yOffset;
                if (it.Kind != InlineItemKind.OutOfFlow && vAlign is not (VerticalAlignType.Top or VerticalAlignType.Bottom) &&
                    BaselineAnchorHost(it.Node, out var hVa) is { } host &&
                    (hVa == VerticalAlignType.Top ? hostAbove : hostBelow).TryGetValue(host, out var hReach))
                {
                    // §10.8.1: the item's baseline hangs on the host's baseline, which sits the
                    // host's own reach below the line-box edge the host aligns to.
                    yOffset = hVa == VerticalAlignType.Top
                        ? hReach - AboveBaselineComponent(it, vAlign)
                        : thisLineHeight - hReach - AboveBaselineComponent(it, vAlign);
                }
                else yOffset = it.Kind == InlineItemKind.OutOfFlow ? 0f : vAlign switch
                {
                    VerticalAlignType.Top => 0f,
                    VerticalAlignType.Bottom => thisLineHeight - it.Height,
                    _ => above - AboveBaselineComponent(it, vAlign),
                };
                placed[k] = (it, rx + dx, lineY + yOffset);
            }
            // §9.4.2 / §9.5 / §16.2: the container's first line box, for an 'outside' list
            // marker (§12.5.1) that must sit beside the band a float left it, or beside a line
            // whose content an alignment or 'direction: rtl' moved off the start edge.
            if (!hasCommittedLine && firstLineOwner is not null && LineHasContent())
            {
                var contentLeft = float.PositiveInfinity;
                for (var k = lineStart; k < lineEnd; k++)
                    if (placed[k].item.Kind is not (InlineItemKind.OutOfFlow or InlineItemKind.Float or InlineItemKind.Strut))
                        contentLeft = Math.Min(contentLeft, placed[k].relX);
                var contentRight = lineRight + dx;
                if (float.IsPositiveInfinity(contentLeft)) contentLeft = contentRight;
                // BoxTop is the LINE BOX's top (lineY); Top is the first run's top inside it, which
                // a shifted run (vertical-align: -100px) moves away from the box — the ::first-line
                // background paints the line box, while an outside marker aligns to the run.
                firstLineOwner.FirstLineEdges = new LineEdges(bandLeft, bandRight, contentLeft,
                    Math.Max(contentLeft, contentRight), firstLineRunTop!.Value + lineY, thisLineHeight,
                    firstLineRunTop.Value + lineY + above, lineY);
            }
            lineY += thisLineHeight;
            hasCommittedLine = true;
            maxAbove = maxBelow = maxTopH = maxBottomH = 0f;
            maxBelowSigned = float.NegativeInfinity;
            hasBaselineItem = false;
            lineEndsWithBreak = false;
            currentLine++;
            // The next line sits lower, so it may clear a float the previous line was beside.
            var (nx, nw) = AvailableBand(floats, originY + lineY, 1, originX, maxWidth);
            bandLeft = nx - originX;
            bandRight = bandLeft + nw;
            lineX = bandLeft;
            lineStart = placed.Count;
        }

        // CSS 2.1 16.6 / UAX #14: a line may only break at a break opportunity. Each placed entry
        // remembers the item it came from so the line can be cut back to its last opportunity.
        var placedSource = new List<int>();
        var sourceIndex = 0;
        for (var itemIndex = 0; itemIndex < items.Count; itemIndex++)
        {
            if (onFirstLine && hasCommittedLine)
            {
                onFirstLine = false;
                for (var k = itemIndex; k < items.Count; k++) items[k] = LeaveFirstLine(items[k]);
                MeasureStrut(container!);
            }
            var item = items[itemIndex];
            while (placedSource.Count < placed.Count) placedSource.Add(sourceIndex);
            sourceIndex = itemIndex;
            if (item.Kind == InlineItemKind.LineBreak)
            {
                // An otherwise-empty line still needs the <br>'s own font metrics for its height.
                if (maxAbove + maxBelow + maxTopH + maxBottomH <= 0f)
                {
                    maxAbove = item.Ascent;
                    maxBelow = item.Height - item.Ascent;
                    maxBelowSigned = item.Height - item.Ascent;
                    hasBaselineItem = true;
                }
                // HTML <br> with 'clear' (§9.5.2's forced-break form — the WPT floats-clear corpus
                // and border-conflict-style-107's float rows): the line box the break terminates
                // is positioned below the bottom edge of the floats it clears. CommitLine
                // re-stamps every placed item from lineY and recomputes the band at the new top,
                // so following floats (constrained not to sit higher than an earlier line box)
                // start past them too. Line boxes carry no margins, so the straight max against
                // the float bottoms is the whole rule.
                var brClear = item.Node?.GetClear() ?? ClearType.None;
                if (brClear != ClearType.None)
                    lineY = Math.Max(lineY, ApplyClear(brClear, floats, originY + lineY) - originY);
                // §9.4.2 exempts a line that ends with a forced break from the zero-height rule,
                // so an empty <br> line still gets the strut.
                lineEndsWithBreak = true;
                CommitLine();
                continue;
            }

            // An out-of-flow marker takes no space and must not contribute to the line's height
            // or its used width: it only records where the line had got to.
            if (item.Kind == InlineItemKind.OutOfFlow)
            {
                placed.Add((item, lineX, lineY));
                placedLine.Add(currentLine);
                continue;
            }

            // §9.5: a float met mid-run registers as an active float at the CURRENT line box's
            // top (rule 4: the float's top aligns with the line box it was generated in), beside
            // the band's start or end edge per its side, and the line's remaining width shrinks
            // beside it. The float's node lays out its own content here; the line loop continues
            // with the narrowed band. When the float takes the band's edge where the line's
            // earlier content already sits, that content re-flows right of the float (§9.5: the
            // current line box is shortened by the float's margin box — floats-placement-
            // vertical-001a's "Hello" moves beside the float, floats-006's X re-flows right of
            // the two floated squares).
            if (item.Kind == InlineItemKind.Float)
            {
                // §9.5.1 rules 6+8: on an empty current line the run's just-committed line box
                // is still the float's open line — it may join that line's top when it fits
                // beside the width the line used (a <br> between float groups, the strut-only
                // line a cleared break ended). The open-line decision itself lives in
                // PlaceInRunFloat.
                var lineIsEmpty = placed.FindIndex(lineStart, p => p.item.Kind is not (InlineItemKind.InlineEdge
                    or InlineItemKind.OutOfFlow or InlineItemKind.Float)) < 0;
                // §16.6.1: trailing collapsible whitespace at the line's end is removed — it is
                // not line content, so the float's overlap, re-flow and drop-below decisions
                // measure the line's extent without it (floats-006: the space between the span
                // and the floated divs would otherwise inflate the used width and drop the
                // second float below the first instead of packing beside it).
                var lineContentRight = bandLeft;
                for (var k = placed.Count - 1; k >= lineStart; k--)
                {
                    var (pit, prx, _) = placed[k];
                    if (pit.Kind == InlineItemKind.OutOfFlow || pit.Kind == InlineItemKind.Float) continue;
                    if (pit.Kind is InlineItemKind.Text or InlineItemKind.LineBreak &&
                        string.IsNullOrWhiteSpace(pit.Text)) continue;
                    lineContentRight = prx + WidthWithoutTrailingSpace(pit);
                    break;
                }
                var lastContent = LastContentIndex(placed, lineStart) is { } lc &&
                    placed[lc].item.Kind is not InlineItemKind.Float ? placed[lc].item : null;
                var gluedAfter = GluedWidthAfterFloat(items, itemIndex, lastContent);
                if (gluedAfter > 0f && lineContentRight + gluedAfter > bandRight + 0.5f &&
                    LastOpportunity(placed, lineStart) is { } floatCut && floatCut > lineStart)
                {
                    // The content glued to the float overflows this line, and the line can break
                    // earlier: it breaks there first, so the float is placed on the line its
                    // position actually lands on (float-nowrap-9: 'Some' + nowrap 'text <float/>
                    // that overflows' puts the float below the 'text…' line, not below 'Some').
                    var resume = placedSource[floatCut];
                    placed.RemoveRange(floatCut, placed.Count - floatCut);
                    placedSource.RemoveRange(floatCut, placedSource.Count - floatCut);
                    if (placedLine.Count > floatCut) placedLine.RemoveRange(floatCut, placedLine.Count - floatCut);
                    (maxAbove, maxBelow, maxBelowSigned, maxTopH, maxBottomH, hasBaselineItem) = LineMetrics(placed, lineStart, placed.Count);
                    CommitLine();
                    itemIndex = resume - 1;
                    continue;
                }
                // §10.8.1: the line box's height so far counts its 'top'/'bottom'-aligned
                // boxes too. Leaving them out made a line holding only a bottom-aligned
                // inline-block 1px tall to the float, which then "dropped below" it into the
                // inline-block's box (z-index-020: the blue float at y 51, not 75).
                var rf = PlaceInRunFloat(item, floats, originX, originY, lineY, lineContentRight,
                                Math.Max(Math.Max(maxAbove + maxBelow, strutAbove + strutBelow),
                                         Math.Max(maxTopH, maxBottomH)), maxWidth,
                                viewportWidth, viewportHeight, bandLeft,
                                hasCommittedLine && lineIsEmpty ? committedLineTop : float.NaN,
                                committedLineWidth, containingBlockHeight, gluedAfter);
                if (rf.Shift > 0f)
                {
                    for (var k = lineStart; k < placed.Count; k++)
                    {
                        var (it, rx, ry) = placed[k];
                        if (it.WrappedLines is { } slices)
                            it = it with { WrappedLines =
                                slices.Select(s => (s.Text, s.X + rf.Shift, s.Width, s.Height)).ToList() };
                        placed[k] = (it, rx + rf.Shift, ry);
                    }
                    lineX += rf.Shift;
                }
                var (nbx, nbw) = AvailableBand(floats, originY + lineY,
                    Math.Max(Math.Max(maxAbove + maxBelow, strutAbove + strutBelow), 1f), originX, maxWidth);
                bandLeft = nbx - originX;
                bandRight = bandLeft + nbw;
                continue;
            }

            // §9.5 rule 7 for EVERY line box, not just the run's first: a line whose band —
            // measured over the extent the line will actually occupy — is too small for its
            // content is shifted downward until it fits or no floats remain below. The band
            // uses the coming item's height, so a float whose top starts partway down the line
            // box still shortens it (§9.5: a line box is "next to" a float when they overlap
            // vertically) — floats-wrap-top-below-inline-002l's second span drops below the
            // second float, and floats-zero-height-wrap's 1px-tall float still shortens the
            // line it starts inside. Only an empty line shifts: content already placed stays.
            // The line's start offset (a first line's text-indent, an opening inline edge) is
            // part of what must fit and rides along with the shifted line — line-break-after-
            // leading-float's 40px-indented line beside a leading 60px float in a 100px block
            // moves below the float with its indent, rather than wrapping its inline-block onto
            // an unindented second line.
            if (floats.Count > 0 && item.Kind != InlineItemKind.InlineEdge &&
                !(item.Kind == InlineItemKind.Text && (item.Text ?? "").IsCssWhiteSpaceOnly() &&
                  item.Node?.GetWhiteSpace() is not (WhiteSpace.Pre or WhiteSpace.PreWrap)) &&
                placed.FindIndex(lineStart, p => p.item.Kind is not (InlineItemKind.InlineEdge
                    or InlineItemKind.OutOfFlow or InlineItemKind.Float or InlineItemKind.Strut)) < 0)
            {
                var keepIndent = lineX - bandLeft;
                var pieceW = FirstPieceWidth(item) + keepIndent;
                var contentH = Math.Max(Math.Max(Math.Max(strutAbove + strutBelow, maxAbove + maxBelow),
                    item.Height), 1f);
                // The fit test itself uses the band over the line's extent (contentH), not the
                // line top's 1px probe: a float starting below the line's top but inside its
                // height is beside the line too (floats-wrap-top-below-inline-002l's 200px span
                // at y=50 fits the 250px band at the top, not the band down to y=100;
                // floats-zero-height-wrap's float at y=30 narrows the y=20..40 line).
                var (fitY, dxb, dwb) = FitBandBelow(floats, originY + lineY, contentH, pieceW, originX, maxWidth);
                lineY = fitY - originY;
                var newBandLeft = dxb - originX;
                var dxBand = newBandLeft - bandLeft;
                if (MathF.Abs(dxBand) > 0.01f)
                    for (var k = lineStart; k < placed.Count; k++)
                        placed[k] = (placed[k].item, placed[k].relX + dxBand, lineY);
                bandLeft = newBandLeft;
                bandRight = bandLeft + dwb;
                lineX = bandLeft + keepIndent;
            }

            // A whitespace-only text item that would cross the line's end collapses there
            // (§16.6.1): it must neither wrap onto a fabricated line box nor commit one — the
            // green overlay in the white-space band grew a ~45px phantom line from exactly this.
            // The space is itself the break opportunity, so the line ends at it: what follows
            // starts the next line instead of looking glued to the word before the space.
            if (item.Kind == InlineItemKind.Text && item.Text != null && item.Text.IsCssWhiteSpaceOnly() &&
                lineX + item.Width > bandRight && WrapsLines(item.Node))
            {
                // A line holding no content yet (only its text-indent, beside a float that
                // narrowed it) is not ended by the space: the space is removed at the line's
                // start (§16.6.1) and the line stays open for §9.5 rule 7 to shift it below the
                // float with its indent (line-break-after-leading-float).
                if (lineX > bandLeft && LineHasContent()) CommitLine();
                continue;
            }

            // §16.6.1: a collapsible space at the END of a line is removed. A whitespace-only
            // item TRAILING the whole run (nothing but collapsible whitespace follows it) ends
            // the last line with a space: placing it would stamp the anonymous box's geometry
            // (and paint its background — shared with its source element) past the line's
            // content, an artifact the HTML parser's whitespace folding hides but an XML-served
            // document's raw text nodes expose (bidi-box-model-019's 20px navy tail). The gap a
            // space renders MID-line comes from the surrounding items' own trailing spaces, so
            // dropping this one loses nothing.
            // Closing inline-box edges after it do not keep it: 'Eleven</span> </span>' ends the
            // line at the border with no space before it (block-in-inline-insert-001's refs).
            if (item.Kind == InlineItemKind.Text && item.Text != null && item.Text.IsCssWhiteSpaceOnly() &&
                OnlyClosingEdgesFollow(items, itemIndex) &&
                item.Node?.GetWhiteSpace() is not (WhiteSpace.Pre or WhiteSpace.PreWrap))
            {
                continue;
            }

            // §16.6.1: a collapsible space at the START of a line is removed — it neither paints
            // nor holds a slot, so the content after it stays on the line it would have started.
            // An XML-served document's raw inter-element whitespace node otherwise grew its own
            // line box and pushed the run's paragraph one slot below the reference's (the HTML
            // parser's folding hides the shape; border-color-012's test markup exposes it).
            if (item.Kind == InlineItemKind.Text && item.Text != null && item.Text.IsCssWhiteSpaceOnly() &&
                placed.Count == lineStart &&
                item.Node?.GetWhiteSpace() is not (WhiteSpace.Pre or WhiteSpace.PreWrap))
            {
                continue;
            }

            // §16.6.1: a collapsible space at the END of a line is removed, so it cannot force
            // the wrap. Fit a text item that ends with a collapsible space by its trimmed text:
            // if the words fit, the item stays on the line and the trailing space collapses at
            // the line end (or renders as the boundary when later content continues it). Fitting
            // by the untrimmed width wrapped the whole item for one space too many — the abs-pos
            // overlays of the white-space band shed their last word (" d") off an exactly-sized
            // shrink-to-fit box.
            // The same holds at the line's START (§16.6.1 removes collapsible spaces there too,
            // below): before any content, the item is fitted without its leading space. Fitting
            // ' BlockA ' with it after a 6em 'text-indent' overflowed a 12em line by one space,
            // so the first formatted line went out empty and the word lost its indent
            // (text-indent-014).
            // Mid-line, a leading space that follows another collapsible space collapses into it
            // (§16.6.1, the cross-boundary collapse applied below), so it cannot force the wrap
            // either: 'ÉXXÉ <span> </span> ÉXXÉ' fills a 19em line exactly, and fitting the
            // second word with its space wrapped it (white-space-normal-004).
            var fitWidth = item.Width;
            var fitAtLineStart = item.Kind == InlineItemKind.Text && item.Text is { Length: > 0 } startText &&
                IsCssSpace(startText[0]) && NothingPlaced(placed, lineStart);
            var fitCollapsesLeading = !fitAtLineStart && lineX > bandLeft && !item.SpacesCollapsed &&
                item.Kind == InlineItemKind.Text && item.Text is { Length: > 0 } collapseText &&
                IsCssSpace(collapseText[0]) && FollowsCollapsibleSpace(placed, lineStart);
            if (item.Kind == InlineItemKind.Text && item.Text is { } fitText && fitText.Length > 0 &&
                (IsCssSpace(fitText[^1]) || fitAtLineStart || fitCollapsesLeading) &&
                item.Node?.GetWhiteSpace() is not (WhiteSpace.Pre or WhiteSpace.PreWrap))
            {
                using var fitFont = TextMeasure.CreateFont(item.Look);
                var (fitLs, fitWsp) = TextMeasure.SpacingOf(item.Look);
                var trimmed = fitText.TrimEndCss();
                if (fitAtLineStart || fitCollapsesLeading) trimmed = trimmed.TrimStartCss();
                fitWidth = TextMeasure.MeasureSingleLine(trimmed, fitFont, -1f, fitLs, fitWsp, item.Look).Width;
            }
            if (Environment.GetEnvironmentVariable("LITE_TRACE_LINE") == "1")
                File.AppendAllText("line-trace.txt",
                    $"item[{itemIndex}] '{item.Text}' w={item.Width:F0} fit={fitWidth:F0} lineX={lineX:F0} band=[{bandLeft:F0},{bandRight:F0}] overflow={lineX + fitWidth > bandRight}\n");
            // The band edge and the line position are page coordinates, so a run sized to the
            // line's exact max-content width can read back a few millionths wider at a
            // fractional x (before-after-table-parts-001's generated rows wrapped their last
            // word in a cell sized from them): the fit allows TextMeasure.WrapSlack.
            if (lineX > bandLeft && lineX + fitWidth > bandRight + TextMeasure.WrapSlack)
            {
                // A wrappable text item GLUED to the line's start (only edge items before it —
                // the span's own leading margin) neither breaks nor peels: the text fills the
                // line from the indented start and wraps naturally through the re-measure
                // below (text-indent-wrap-001's inline-margin reference). Committing it moved
                // the whole item one line down; split-peeling duplicated the text.
                var gluedToLineStart = item.Kind == InlineItemKind.Text && item.Text is { Length: > 0 } glued &&
                    !IsBreakSpace(glued[0]) && WrapsLines(item.Node) &&
                    placed.FindIndex(lineStart, p => p.item.Kind is not (InlineItemKind.InlineEdge or InlineItemKind.OutOfFlow)) < 0;
                if (Environment.GetEnvironmentVariable("LITE_TRACE_LINE") == "1")
                    File.AppendAllText("line-trace.txt",
                        $"  -> breakAllowed={BreakAllowedBefore(placed, lineStart, item)} glued={gluedToLineStart}\n");
                if (!gluedToLineStart && SplitsPerLine(item) &&
                    SplitToFit(item, bandRight - lineX + (fitCollapsesLeading ? CollapsedLeadingSpaceWidth(item) : 0f), requireFit: true) is { } partial)
                {
                    // The run's first words fit beside what the line already holds: they stay,
                    // and the rest starts the next line (c5502-imrgn-r-003's span begins with
                    // 'xx' at the end of line 1, not on line 2).
                    items[itemIndex] = partial.Head;
                    items.Insert(itemIndex + 1, partial.Tail);
                    itemIndex--;
                    continue;
                }
                if (!gluedToLineStart && BreakAllowedBefore(placed, lineStart, item))
                {
                    // The opening edges of the inline boxes this item starts go down with it: a
                    // box's leading margin/border/padding cannot end a line its content begins on
                    // the next (inlines-005: a bordered <span>X</span> wrapped and left its left
                    // border behind, so its box hung 3px outside the next line's start).
                    // Only an item that moves down WHOLE carries its edges: one with a break
                    // opportunity inside re-wraps on the next line, and its first words belong on
                    // this one beside the edge (c5504-imrgn-l-001's 'margin-left: 4em' span).
                    var unbreakable = item.Kind != InlineItemKind.Text || !(item.Text ?? "").Trim().Any(IsBreakSpace);
                    var carry = placed.Count;
                    while (unbreakable && carry > lineStart && placed[carry - 1].item is { Kind: InlineItemKind.InlineEdge, TrailingEdge: false } edge &&
                           IsAncestorOrSelf(edge.Node, item.Node))
                        carry--;
                    if (carry < placed.Count && carry > lineStart &&
                        placed.FindIndex(lineStart, carry - lineStart, p => p.item.Kind is not (InlineItemKind.InlineEdge or InlineItemKind.OutOfFlow)) >= 0)
                    {
                        var resume = placedSource[carry];
                        placed.RemoveRange(carry, placed.Count - carry);
                        placedSource.RemoveRange(carry, placedSource.Count - carry);
                        if (placedLine.Count > carry) placedLine.RemoveRange(carry, placedLine.Count - carry);
                        CommitLine();
                        itemIndex = resume - 1;
                        continue;
                    }
                    CommitLine();
                    itemIndex--;
                    continue;
                }
                else if (!gluedToLineStart && SplitAtFirstOpportunity(items, itemIndex) )
                {
                    // The glued head stays with the content before it; the tail, which now
                    // starts after a break opportunity, is placed on its own turn.
                    itemIndex--;
                    continue;
                }
                else if (!gluedToLineStart && LastContentIndex(placed, lineStart) is { } last &&
                         SplitAtLastOpportunity(placed[last].item) is { } split)
                {
                    // The overflowing item is glued to the line's last text run (a span's
                    // closing margin, §8.3, or a word continuing past an element boundary), and
                    // that run has a break opportunity of its own: the line ends there, and the
                    // run's last word moves down with what is glued to it. Moving the whole run
                    // down (the cut below) left the line holding only what came before the span
                    // (c5502-imrgn-r-001: 'x <span style="margin-right: 4em">xxxxx xxxxx</span> x'
                    // in a 13em box breaks after 'x xxxxx', not after 'x').
                    // A float inside the glued run was met while this line still held the whole
                    // run: it is placed beside THIS line (rule 4: the line it was generated in)
                    // and does not come round again when the run is re-placed below
                    // (float-nowrap-hyphen-rewind-1's reference).
                    foreach (var fj in FloatsInGluedRun(items, itemIndex))
                    {
                        PlaceInRunFloat(items[fj], floats, originX, originY, lineY, lineX,
                                        Math.Max(Math.Max(maxAbove + maxBelow, strutAbove + strutBelow),
                                                 Math.Max(maxTopH, maxBottomH)), maxWidth,
                                        viewportWidth, viewportHeight, bandLeft,
                                        containingBlockHeight: containingBlockHeight);
                        items.RemoveAt(fj);
                    }
                    var src = placedSource[last];
                    placed[last] = (split.Head, placed[last].relX, placed[last].relY);
                    items[src] = split.Head;
                    items.Insert(src + 1, split.Tail);
                    placed.RemoveRange(last + 1, placed.Count - last - 1);
                    placedSource.RemoveRange(last + 1, placedSource.Count - last - 1);
                    if (placedLine.Count > last + 1) placedLine.RemoveRange(last + 1, placedLine.Count - last - 1);
                    (maxAbove, maxBelow, maxBelowSigned, maxTopH, maxBottomH, hasBaselineItem) = LineMetrics(placed, lineStart, placed.Count);
                    CommitLine();
                    itemIndex = src;
                    continue;
                }
                else if (LastOpportunity(placed, lineStart) is { } cut && cut > lineStart)
                {
                    // No opportunity here: the unbreakable run moves down whole, from the line's
                    // last opportunity (a word split across inline boxes is still one word).
                    var resume = placedSource[cut];
                    placed.RemoveRange(cut, placed.Count - cut);
                    placedSource.RemoveRange(cut, placedSource.Count - cut);
                    // placedLine runs parallel to placed: the re-placed items must not inherit
                    // the removed entries' line numbers (their wrapper fragments fold per line).
                    if (placedLine.Count > cut) placedLine.RemoveRange(cut, placedLine.Count - cut);
                    (maxAbove, maxBelow, maxBelowSigned, maxTopH, maxBottomH, hasBaselineItem) = LineMetrics(placed, lineStart, placed.Count);
                    CommitLine();
                    itemIndex = resume - 1;
                    continue;
                }
                // Otherwise nothing on this line can break: the content overflows it.
            }

            // A line still "starts" while only inline-box edges sit on it: a collapsible space
            // right after a span's opening border is at the line's start (§16.6.1) and goes, as
            // in browsers — keeping it opened ' OneTwoThree' one space past the border
            // (block-in-inline-insert-001-nosplit-ref).
            // The test is what has been PLACED, not where the pen now sits: a negative margin-right
            // on an inline box pulls lineX back to (or past) the band's start with content already
            // on the line, and the space after it is not at the line's start — stripping it moved
            // c5502-imrgn-r-006's trailing run one cell left of its swatch row.
            var atLineStart = NothingPlaced(placed, lineStart);

            // Skip whitespace-only text at the start of a line — a COLLAPSING one (§16.6.1):
            // under white-space:pre/pre-wrap a preserved space at a line's start renders, and
            // a cell whose content is exactly that space ("a <cellws> </cellws> d") lost it.
            if (atLineStart && item.Kind == InlineItemKind.Text &&
                item.Text != null && item.Text.IsCssWhiteSpaceOnly())
            {
                var wsMode = item.Node?.GetWhiteSpace() ?? WhiteSpace.Normal;
                if (wsMode is not (WhiteSpace.Pre or WhiteSpace.PreWrap)) continue;
            }

            // §16.6.1: collapsible spaces at the START of a line are removed — including the
            // spaces LEADING a text node that also carries words (" a " opens at the 'a'): the
            // parser collapses each source text node to " x ", and a bare-text node landing at
            // a line boundary painted one space too far right (white-space-12 reftests).
            // Preserved spaces (pre/pre-wrap) are content and stay.
            if (atLineStart && item.Kind == InlineItemKind.Text && item.Text is { } leading &&
                leading.Length > 0 && IsCssSpace(leading[0]))
            {
                var wsMode = item.Node?.GetWhiteSpace() ?? WhiteSpace.Normal;
                if (wsMode is not (WhiteSpace.Pre or WhiteSpace.PreWrap))
                {
                    var stripped = leading.TrimStartCss();
                    if (stripped.Length == 0) continue;
                    // Re-measured WITH the node's letter/word spacing, like every other text
                    // measure — plain MeasureText dropped it, so a spaced 'T' ran into the next
                    // inline's first letter (text-transform-cap-002).
                    var stripW = StrippedWidth(item.Look, stripped);
                    item = item with { Text = stripped, Width = stripW, ContentW = stripW,
                                       BidiRuns = SliceRuns(item, leading.Length - stripped.Length, stripped.Length) };
                    fitWidth = stripW;
                }
            }

            // §16.6.1: consecutive collapsible spaces across an inline boundary collapse to
            // one — the previous item's trailing space has already advanced the line, so this
            // item's leading space must not render a second one (float-nowrap-3's 'my parent.'
            // sat one ch right of the reference's). When stripping leaves an empty run, drop
            // the item from the line entirely so its wrapper does not paint a background over
            // collapsed whitespace (white-space-normal-007/008, white-space-collapsing-004/005).
            // Preserved spaces (pre/pre-wrap) and non-CSS spaces (&nbsp;) stay.
            // An item the paragraph-level bidi pass emitted already collapsed on the logical
            // order (SpacesCollapsed): its visual neighbour is not the space it follows.
            if (lineX > bandLeft && !item.SpacesCollapsed && item.Kind == InlineItemKind.Text && item.Text is { Length: > 0 } lt &&
                IsCssSpace(lt[0]) &&
                item.Node?.GetWhiteSpace() is not (WhiteSpace.Pre or WhiteSpace.PreWrap))
            {
                var collapsedAway = false;
                for (var k = placed.Count - 1; k >= lineStart; k--)
                {
                    var pit = placed[k].item;
                    if (pit.Kind is InlineItemKind.InlineEdge or InlineItemKind.OutOfFlow or InlineItemKind.Float or InlineItemKind.Strut) continue;
                    if (pit.Kind == InlineItemKind.Text && pit.Text is { Length: > 0 } pt &&
                        IsCssSpace(pt[^1]) &&
                        pit.Node?.GetWhiteSpace() is not (WhiteSpace.Pre or WhiteSpace.PreWrap))
                    {
                        var stripped = lt.TrimStartCss();
                        if (stripped.Length == 0)
                        {
                            collapsedAway = true;
                            break;
                        }
                        var stripW = StrippedWidth(item.Look, stripped);
                        item = item with { Text = stripped, Width = stripW, ContentW = stripW,
                                           BidiRuns = SliceRuns(item, lt.Length - stripped.Length, stripped.Length) };
                        fitWidth = stripW;
                    }
                    break;
                }
                if (collapsedAway) continue;
            }

            // For text items wider than the available space, re-measure with wrapping
            var effectiveItem = item;
            // §16.6.1: tab stops are measured from the block's starting content edge, so a
            // mid-line text item carrying U+0009 must re-measure its tab width at its actual
            // lineX offset (word-spacing-characters-001's pre line with preceding inline spacers).
            if (item.Kind == InlineItemKind.Text && item.Text is { } tabText && tabText.IndexOf('\t') >= 0 &&
                lineX > bandLeft)
            {
                using var tabFont = TextMeasure.CreateFont(item.Look);
                var (tabLs, tabWsp) = TextMeasure.SpacingOf(item.Look);
                var tabW = TextMeasure.MeasureWithSpacing(tabText, tabFont, tabLs, tabWsp, lineX - bandLeft, item.Look);
                item = item with { Width = tabW, ContentW = tabW };
                effectiveItem = item;
                fitWidth = tabW;
            }
            if (item.Kind == InlineItemKind.Text && item.Text != null)
            {
                var availW = bandRight - lineX;
                // An item that only overflows by its TRAILING collapsible space fits (the fit
                // check above passed it): re-measuring it here would re-wrap the full text into
                // a rect sized without that space, and the wrap's own line-start strip then ate
                // the LEADING space of " d " — the abs-pos overlays of the white-space band drew
                // their last word one space left of the text-run reference.
                if (availW > 0 && fitWidth > availW + TextMeasure.WrapSlack && SplitsPerLine(item) &&
                    SplitToFit(item, availW) is { } fit)
                {
                    // §9.4.2/§16.6: an overflowing run breaks at its last opportunity that fits;
                    // the rest starts a new line box as an item of its own, so whatever follows
                    // the run sits beside its LAST line. Re-measuring it as one tall wrapped item
                    // instead placed the next content past the item's full width
                    // (c5502-imrgn-r-003: 'xx' + a span's closing margin + ' xx' on the run's
                    // last line).
                    items[itemIndex] = fit.Head;
                    items.Insert(itemIndex + 1, fit.Tail);
                    item = fit.Head;
                    effectiveItem = item;
                    item.Node.LineBands = null;
                }
                else if (availW > 0 && fitWidth > availW + TextMeasure.WrapSlack &&
                         item.Node.GetWhiteSpace() is not (WhiteSpace.NoWrap or WhiteSpace.Pre))
                {
                    using var font = TextMeasure.CreateFont(item.Look);
                    var ws = item.Node.GetWhiteSpace();
                    var lh = item.Look.GetLineHeight(item.Look.GetFontSize());
                    // The paragraph wraps line by line against the band each line actually has:
                    // beside a float the first lines are narrow and the ones below it are not.
                    var bands = LineBandsFor(floats, originX + lineX, originY + lineY, lh,
                                             originX, maxWidth, availW);
                    if (bands is null && lineX > bandLeft)
                    {
                        // A wrapped item starting mid-band with no floats in play (the span's
                        // own leading margin): the FIRST band begins at the item's x and the
                        // continuation lines at the line's band start — an inline box's left
                        // margin renders on its first fragment only (§8.3). Without the bands
                        // the painter indented EVERY wrapped line (text-indent-wrap-001).
                        bands = new List<(float X, float Width)>
                        {
                            (originX + lineX, availW),
                            (originX + bandLeft, bandRight - bandLeft),
                        };
                    }
                    var wrapLines = TextMeasure.WrapText(item.Text, Math.Max(availW, 1f), font, ws, lh,
                                                         bands?.Select(b => b.Width).ToList(), node: item.Look);
                    var wrappedH = wrapLines.Sum(l => l.Height);
                    var usedW = wrapLines.Count > 0 ? wrapLines.Max(l => l.Width) : availW;
                    item.Node.LineBands = bands?.Select(b => (b.X - (originX + lineX), b.Width)).ToList();
                    // Per-line slices with their band-anchored x, for the painter's fragment
                    // records: a wrapped item paints one fragment per line (the background of
                    // an indented span covers line 1 from the margin edge and the rest from the
                    // band start), instead of one rect every line shares.
                    var slices = bands is { Count: > 0 }
                        ? wrapLines.Select((l, i) =>
                        {
                            var b = bands[Math.Min(i, bands.Count - 1)];
                            return (l.Text, b.X, Math.Min(b.Width, l.Width), l.Height);
                        }).ToList()
                        : null;
                    // §10.6.1 / §11.1: a single unbreakable line that overflows its containing
                    // block keeps its full text width so its inline background/border covers
                    // the overflowing glyph run rather than clipping at availW (blocks-018/019,
                    // content-174). Multi-line wrapped items keep availW as the wrap band.
                    var contentW = wrapLines.Count <= 1 ? Math.Max(availW, usedW) : availW;
                    effectiveItem = item with { Width = Math.Max(availW, usedW), Height = wrappedH,
                                                ContentW = contentW, ContentH = wrappedH, WrappedLines = slices };
                }
                else item.Node.LineBands = null;
            }

            // §10.8: the vertical edges of a non-replaced inline box do not enter the line box's
            // height calculation, so an edge spacer only advances the pen.
            if (effectiveItem.Kind == InlineItemKind.InlineEdge)
            {
                placed.Add((effectiveItem, lineX, lineY));
                placedLine.Add(currentLine);
                lineX += effectiveItem.Width;
                continue;
            }

            var va = LineItemVerticalAlign(effectiveItem.Node);
            // §10.8.1: a baseline-aligned item inside a 'top'/'bottom' inline ancestor hangs on
            // THAT ancestor's baseline, not on the line's. Its reach resolves at CommitLine from
            // the whole line (the host's own reach is the tallest of its hanging items), so
            // nothing is accumulated here. An item with its own 'top'/'bottom' still anchors to
            // the line-box edge itself.
            var anchoredToHost = va is not (VerticalAlignType.Top or VerticalAlignType.Bottom) &&
                                 BaselineAnchorHost(effectiveItem.Node, out _) is not null;
            if (!anchoredToHost)
                switch (va)
                {
                    case VerticalAlignType.Top:
                        maxTopH = Math.Max(maxTopH, effectiveItem.Height);
                        break;
                    case VerticalAlignType.Bottom:
                        maxBottomH = Math.Max(maxBottomH, effectiveItem.Height);
                        break;
                    default:
                        maxAbove = Math.Max(maxAbove, AboveBaselineComponent(effectiveItem, va));
                        maxBelow = Math.Max(maxBelow, effectiveItem.Height - AboveBaselineComponent(effectiveItem, va));
                        maxBelowSigned = Math.Max(maxBelowSigned, effectiveItem.Height - AboveBaselineComponent(effectiveItem, va));
                        hasBaselineItem = true;
                        break;
                }

            placed.Add((effectiveItem, lineX, lineY));
            placedLine.Add(currentLine);
            lineX += effectiveItem.Width;
        }
        finalLine = true;
        if (placed.Count > lineStart) CommitLine();

        // A node can end up with several fragments (a forced break inside it, or a run that wrapped);
        // start each layout pass from a clean list so a re-layout does not accumulate stale ones.
        foreach (var (item, _, _) in placed)
        {
            item.Node.InlineFragments = null;
            (item.Node.FirstLineLook, item.Node.FirstLineFragments) = (null, 0);
            item.Node.FirstLineKnown = firstLineStyles is not null;
            for (var a = item.Node; a is not null; a = a.Parent)
            {
                if (a != item.Node && a.GetDisplay() != DisplayType.Inline) break;
                a.InlineFragmentBoxes = null;
            }
        }

        // §8.4/§8.6: a boxless inline wrapper's borders paint PER LINE, so line layout assembles
        // each wrapper's per-line border-box fragments from its edge items (which side landed on
        // the line — mirrored for a rtl box split by reordering) and its content's rects.
        var wrapperFragments = new Dictionary<LayoutNode, Dictionary<int, WrapperLineSegments>>();
        long emitSeq = 0;
        void EmitItem(InlineItem item, float relX, float relY, int lineIndex, bool trimLineEnd,
            bool splitOnGap = false, float wordGap = 0f)
        {
            // §16.6.1: collapsible spaces at the END of a line are removed, so the inline boxes
            // around them do not reach over them: a span broken after 'xx ' painted its
            // background under the hanging space (c5502-imrgn-r-002's red notch). The text
            // still paints its spaces; they are invisible ink at the line's end.
            var folded = item;
            if (trimLineEnd && IsSingleLineText(item) && item.Text is { Length: > 0 } t && IsBreakSpace(t[^1]) &&
                item.Node.GetWhiteSpace() is not (WhiteSpace.Pre or WhiteSpace.PreWrap))
            {
                var trimmedText = t.TrimEndCss();
                using var trimFont = TextMeasure.CreateFont(item.Look);
                var (trimLs, trimWsp) = TextMeasure.SpacingOf(item.Look);
                var trimmed = TextMeasure.MeasureSingleLine(trimmedText, trimFont, -1f, trimLs, trimWsp, item.Look).Width;
                folded = item with { Text = trimmedText, Width = trimmed, ContentW = trimmed, BidiRuns = SliceRuns(item, 0, trimmedText.Length) };
            }
            if (wordGap != 0f && Stretches(folded))
            {
                var stretch = wordGap * CountSpaces(folded.Text!);
                folded = folded with { WordGap = wordGap, Width = folded.Width + stretch, ContentW = folded.ContentW + stretch };
            }
            ApplyInlineItem(folded, originX + relX, originY + relY, viewportWidth, viewportHeight);
            AccumulateWrapperFragment(wrapperFragments, folded, originX + relX, originY + relY, lineIndex, emitSeq++, splitOnGap);
        }
        // §16.2 'justify': the spare width goes to the line's spaces, whichever inline box they are
        // in, in visual order; everything after a stretched space moves along.
        void EmitLine(List<(InlineItem item, float relX, float relY)> line, int lineNo, bool trimEnd, bool splitOnGap)
        {
            var gap = 0f;
            var last = line.FindLastIndex(p => p.item.Kind is not (InlineItemKind.InlineEdge or InlineItemKind.OutOfFlow
                or InlineItemKind.Float or InlineItemKind.Strut or InlineItemKind.LineBreak));
            if (justifySlack.TryGetValue(lineNo, out var slack) && !line.Any(static p => p.item.WrappedLines is { Count: > 1 }))
            {
                var spaces = 0;
                for (var k = 0; k <= last; k++)
                    if (Stretches(line[k].item))
                        spaces += CountSpaces(k == last ? line[k].item.Text!.TrimEndCss() : line[k].item.Text!);
                if (spaces > 0) gap = slack / spaces;
            }
            var moved = 0f;
            for (var k = 0; k < line.Count; k++)
            {
                var (item, relX, relY) = line[k];
                var atEnd = k == line.Count - 1;
                EmitItem(item, relX + moved, relY, lineNo, trimEnd && atEnd, splitOnGap, gap);
                if (gap != 0f && Stretches(item)) moved += gap * CountSpaces(k == last ? item.Text!.TrimEndCss() : item.Text!);
            }
        }
        static bool Stretches(InlineItem item) => item.Kind == InlineItemKind.Text && item.Text is { Length: > 0 } &&
            item.Node.GetWhiteSpace() is not (WhiteSpace.Pre or WhiteSpace.PreWrap);
        // The characters word spacing applies to (§16.4), which carry the gap when painted.
        static int CountSpaces(string text) => text.Count(static c => c is ' ' or '\u00A0');
        if (wrappingBidi is not null)
        {
            // UAX #9 §3.4: line breaks were found on the logical stream; each committed line box
            // now reorders independently (L1/L2) and emits in VISUAL order, so a wrapper split
            // WITHIN a line by the reordering assembles one fragment segment per visual run of
            // its content (§8.6). A line holding a self-wrapped item (WrappedLines) keeps the
            // logical emission — that shape is outside the per-line model.
            var a = 0;
            while (a < placed.Count)
            {
                var b = a;
                while (b < placed.Count && placedLine[b] == placedLine[a]) b++;
                var lineNo = placedLine[a];
                var slice = placed.GetRange(a, b - a);
                if (slice.Any(static s => s.item.WrappedLines is { Count: > 1 }))
                {
                    EmitLine(slice, lineNo, trimEnd: true, splitOnGap: false);
                }
                else
                {
                    EmitLine(ReorderLineForBidi(slice, slice[0].relX, container!).ToList(), lineNo, trimEnd: false, splitOnGap: true);
                }
                a = b;
            }
        }
        else
        {
            for (int a = 0, b; a < placed.Count; a = b)
            {
                for (b = a; b < placed.Count && placedLine[b] == placedLine[a];) b++;
                EmitLine(placed.GetRange(a, b - a), placedLine[a], trimEnd: true, splitOnGap: false);
            }
        }
        FlushWrapperFragments(wrapperFragments);

        lastLineTop = committedLineTop;
        lastLineWidth = committedLineWidth;
        return lineY;
    }

    /// <summary>§8.4/§8.6 wrapper-fragment assembly: folds one placed item into the per-line
    /// fragment accumulators of every inline wrapper above it. A text item feeds its content
    /// rect to its inline ancestors (the element carrying its own text paints from its Box); an
    /// edge item feeds its span to its own wrapper and the wrappers above, with the side flag
    /// saying WHICH of the box's edges landed on this line (mirrored for a rtl box split by
    /// reordering, §8.6).</summary>
    private static void AccumulateWrapperFragment(
        Dictionary<LayoutNode, Dictionary<int, WrapperLineSegments>> acc,
        InlineItem item, float absX, float absY, int lineIndex, long seq, bool splitOnGap)
    {
        if (item.Kind is InlineItemKind.OutOfFlow or InlineItemKind.LineBreak) return;
        // §16.6.1: a collapsed (zero-width) whitespace item holds no line slot and must not grow
        // a wrapper's fragment; a surviving rendered space (e.g. '<span> </span>' between two
        // words) DOES occupy advance width and its wrapper's background covers it.
        if (item.Kind == InlineItemKind.Text && (item.Text ?? "").IsCssWhiteSpaceOnly() && item.Width <= 0f) return;
        if (item.Kind == InlineItemKind.InlineEdge)
        {
            var span = new SKRect(absX, absY, absX + item.Width, absY);
            var node = item.Node;
            while (true)
            {
                Fold(acc, node, lineIndex, span, !item.TrailingEdge, item.TrailingEdge, false, seq, splitOnGap);
                node = node.Parent;
                if (node is null || node.GetDisplay() != DisplayType.Inline) break;
            }
            return;
        }
        var rect = new SKRect(absX, absY, absX + item.Width, absY + item.Height);
        // An element carrying its own text is the text item's node: its own 'vertical-align'
        // already moves the text off its parent's baseline.
        var shifted = item.Kind == InlineItemKind.Text && !item.Node.TagName.StartsWith('#') &&
                      item.Node.GetVerticalAlign() != VerticalAlignType.Baseline;
        // A strut is its own element's (empty) content: it folds onto that element first. So is
        // the collapsible space of an element whose source text was only white space (its
        // DisplayText is empty, see HoldsOnlyCollapsibleSpace): the space is inside that box and
        // paints with its background.
        var ownContent = item.Kind == InlineItemKind.Strut ||
                         item.Kind == InlineItemKind.Text && !item.Node.TagName.StartsWith('#') &&
                         string.IsNullOrEmpty(item.Node.DisplayText);
        var look = ownContent ? item.FirstLine : item.FirstLine?.Parent;
        for (var node = ownContent ? item.Node : item.Node.Parent; node is not null; node = node.Parent, look = look?.Parent)
        {
            // Anonymous boxes (synthesized text) resolve
            // their styles from the element that produced them — folding the host's border onto
            // their fragment painted the host's box INSIDE its own border (the :before of a
            // bordered div grew an inner ring). They are transparent to the fold.
            // A ::before/::after box is not anonymous: its geometry is its own (§12.1), so it
            // folds like an element wrapper (a mixed content list's text and url() runs).
            if ((node.TagName.StartsWith('#') && !IsBeforeAfterBox(node)) || node.GetDisplay() != DisplayType.Inline) break;
            // §10.6.1: a non-replaced inline box's content area is its OWN font's ascent and
            // descent about the baseline — not the line-height box its text was laid out in.
            // Folding the text's line-height rect made the background, border and outline of
            // a span in a tall line ('font: 2em/2') span the whole line, so the boxes of two
            // wrapped lines met and overlapped (inlines-003, outline-020).
            var folded = rect;
            // A baseline-aligned atomic box (an image in a span) does not stretch the span's
            // content area either: the span's background covers its own font's content area,
            // which reaches below the image's baseline (line-height-122's green line).
            if (item.Kind is InlineItemKind.Text or InlineItemKind.Strut ||
                IsAtomicInline(item) && item.Node.GetVerticalAlign() == VerticalAlignType.Baseline)
            {
                var (ascent, descent) = ContentAreaMetrics(look ?? node);
                var baseline = absY + item.Ascent;
                folded = new SKRect(rect.Left, baseline - ascent, rect.Right, baseline + descent);
            }
            Fold(acc, node, lineIndex, folded, null, null, shifted, seq, splitOnGap);
            // §10.8.1: an inline box with a non-'baseline' 'vertical-align' moves its content off
            // its parent's baseline, so above it the item's baseline is no longer the
            // ancestor's: the ancestor's content area sits on its OWN baseline and only widens
            // to cover the item (first-line-pseudo-014/015: a 'top' span's background reached
            // 0.2em of its 'top'-aligned child's taller font below its own content area).
            if (node.GetVerticalAlign() != VerticalAlignType.Baseline) shifted = true;
        }
    }

    /// <summary>The font ascent and descent (both positive) that bound an inline box's content
    /// area (§10.6.1). The font's own line gap belongs to its box: half of it is above the ascent
    /// and half below the descent, so under 'line-height: normal' the content area is exactly the
    /// line box the strut builds (<see cref="TextMeasure.NormalLineHeight"/>) and the two halves
    /// of a reftest agree — centring a gap-less content area in the taller line box moved an
    /// inline border one device row off its float twin (inline-formatting-context-005/006).</summary>
    private static (float Ascent, float Descent) ContentAreaMetrics(LayoutNode node)
    {
        using var font = TextMeasure.CreateFont(node);
        // Half the font's own line gap belongs above the ascent and half below the descent, so
        // under 'line-height: normal' the content area IS the strut's line box
        // (TextMeasure.NormalLineHeight) and centring it in the line moves nothing. A gap-less
        // content area centred in the taller line box put an inline's border and background one
        // device row off its float twin (inline-formatting-context-004..007, display-008/009/012).
        // It is the same under any other line-height (content-height-001).
        // No em box (§15.7) is no content area either: the font's own box is zero, not Skia's
        // 1px-floor metrics (TextMeasure.HasNoEm).
        if (TextMeasure.HasNoEm(font)) return (0f, 0f);
        var gap = TextMeasure.LineGap(font);
        var above = MathF.Floor(gap / 2f);
        var (ascent, descent) = TextMeasure.LayoutVerticalMetrics(font);
        return (ascent + above, descent + gap - above);
    }

    /// <summary>§10.6.1: a non-replaced inline box's content area is its font's ascent plus
    /// descent, centred in the line-height box its text was laid out in (the half-leading sits
    /// outside it). A text-bearing inline's <see cref="LayoutNode.Box"/> (and each of its
    /// <see cref="LayoutNode.InlineFragments"/>) stays the line-height box layout placed and the
    /// text paints from; its background, borders and outline paint around the content area this
    /// returns. Painting them around the line-height box made a span in a tall line
    /// ('font: 2em/2') span the whole line, so the boxes of wrapped lines met (inlines-003,
    /// outline-020). A rect that is not one line-height tall is returned unchanged.</summary>
    public static SKRect InlineContentArea(LayoutNode node, SKRect lineRect)
    {
        var lh = node.GetLineHeight(node.GetFontSize());
        if (MathF.Abs(lineRect.Height - lh) <= 0.5f)
        {
            var (ascent, descent) = ContentAreaMetrics(node);
            // About the baseline the text sits on, not the middle of the line: an odd half-leading
            // puts the baseline off the middle (TextMeasure.ComputeAscent).
            using var lineFont = TextMeasure.CreateFont(node);
            var top = lineRect.Top + (TextMeasure.HasNoEm(lineFont) ? lh / 2f : TextMeasure.ComputeAscent(lineFont, lh) - ascent);
            return new SKRect(lineRect.Left, top, lineRect.Right, top + ascent + descent);
        }
        // §10.6.1 / §10.8.1: under 'line-height: normal', a line that used fallback faces is
        // taller than the primary font's own height, yet the inline box's content area stays
        // the primary font's ascent and descent about the line's baseline (content-height-004).
        if (node.IsNormalLineHeight() && !string.IsNullOrEmpty(node.DisplayText))
        {
            using var font = TextMeasure.CreateFont(node);
            var (nh, na) = TextMeasure.NormalLineMetrics(node.RenderedText(), font, lh, node);
            if (MathF.Abs(lineRect.Height - nh) <= 0.5f)
            {
                var baseline = lineRect.Top + na;
                var (ascent, descent) = ContentAreaMetrics(node);
                return new SKRect(lineRect.Left, baseline - ascent,
                                  lineRect.Right, baseline + descent);
            }
        }
        return lineRect;
    }

    /// <summary>Whether a point falls inside a node's border box for hit testing. An inline
    /// box split over several lines is hit only inside one of its line fragments: its
    /// <see cref="LayoutNode.Box"/> is their bounding union, which also spans whatever sits
    /// beside its first and last lines (a link earlier on the first line was hit as the text
    /// after it, so pressing it did not activate it — c21-activ-ln-000).</summary>
    public static bool HitsBorderBox(LayoutNode node, float x, float y)
    {
        var box = node.Box.BorderBox;
        if (box.Width <= 0 || box.Height <= 0 || !box.Contains(x, y)) return false;
        if (node.InlineFragments is not { Count: > 1 } fragments) return true;
        foreach (var (rect, _, _) in fragments)
            if (rect.Contains(x, y)) return true;
        return false;
    }

    /// <summary><see cref="InlineContentArea(LayoutNode, SKRect)"/> applied to a box's content
    /// rect; padding and border extend outward from it.</summary>
    public static BoxDimensions InlineContentArea(LayoutNode node, BoxDimensions box)
    {
        box.ContentBox = InlineContentArea(node, box.ContentBox);
        return box;
    }

    /// <summary>Whether a line has no content yet: only box edges, out-of-flow boxes and the empty
    /// run a preserved newline leaves behind it (white-space-mixed-004).</summary>
    private static bool NothingPlaced(List<(InlineItem item, float relX, float relY)> placed, int lineStart) =>
        placed.FindIndex(lineStart, p => p.item.Kind is not (InlineItemKind.InlineEdge or InlineItemKind.OutOfFlow or InlineItemKind.Float or InlineItemKind.Strut)
            && p.item is not { Kind: InlineItemKind.Text, Text: "" }) < 0;

    private static void Fold(
        Dictionary<LayoutNode, Dictionary<int, WrapperLineSegments>> acc,
        LayoutNode node, int lineIndex, SKRect rect, bool? leading, bool? trailing, bool shifted, long seq,
        bool splitOnGap)
    {
        if (!acc.TryGetValue(node, out var lines))
            acc[node] = lines = [];
        if (!lines.TryGetValue(lineIndex, out var line))
            lines[lineIndex] = line = new WrapperLineSegments();
        // Contiguous emission — the previous fold into this box on this line came from the
        // immediately preceding emitted item — extends the open segment; any other fold opens a
        // NEW segment. The gap test engages ONLY on the per-line bidi mode's visual emission,
        // which emits a box's content in separated visual runs, each becoming its own segment so
        // §8.6 masks the join sides per segment. Every other emission (the legacy logical order,
        // and the bidi mode's logical fallback lines) never splits: out-of-flow and forced-break
        // items consume sequence numbers while folding into no box, so a global gap test would
        // cut a legacy box's single per-line fragment in two (containing-block-018's relative
        // inline lost its first fragment's extent and moved its abspos containing block).
        if (line.Segments.Count == 0 || (splitOnGap && line.LastSeq != seq - 1))
            line.Segments.Add(new WrapperSegment());
        var seg = line.Segments[^1];
        // A content rect folded off this box's own baseline (below a shifted inline) is kept
        // apart: it only widens the box once the box has content on its own baseline.
        SKRect? own = shifted ? seg.Rect : Unite(seg.Rect, rect);
        SKRect? off = shifted ? Unite(seg.Shifted, rect) : seg.Shifted;
        line.Segments[^1] = new WrapperSegment
        {
            Rect = own,
            HasLeading = seg.HasLeading || (leading ?? false),
            HasTrailing = seg.HasTrailing || (trailing ?? false),
            Shifted = off,
        };
        line.LastSeq = seq;

        static SKRect? Unite(SKRect? a, SKRect b) => a is { } r ? SKRect.Union(r, b) : b;
    }

    /// <summary>One visual segment of a wrapper box's content on one line: the union of the
    /// rects folded while the box's emitted items were contiguous, plus which of the box's own
    /// edge items landed inside the segment.</summary>
    private struct WrapperSegment
    {
        public SKRect? Rect;
        public bool HasLeading;
        public bool HasTrailing;
        public SKRect? Shifted;
    }

    /// <summary>The segments a wrapper accumulated on one line, in emission order, and the
    /// emission sequence of the last fold (the contiguity test that opens new segments).</summary>
    private sealed class WrapperLineSegments
    {
        public List<WrapperSegment> Segments = [];
        public long LastSeq = -1;
    }

    /// <summary>§8.4/§8.6: turns a wrapper's per-line unions into border-box fragments for the
    /// painter. A side's margin/padding/border zones exist only on segments where that side's
    /// edge item landed — the join sides hug the content; the top/bottom borders paint outside
    /// the content area on every segment (nothing vertical is reserved in the line box).</summary>
    private static void FlushWrapperFragments(
        Dictionary<LayoutNode, Dictionary<int, WrapperLineSegments>> acc)
    {
        foreach (var (node, lines) in acc)
        {
            var boxes = new List<BoxDimensions>();
            var margin = node.GetMargin(0, 0, node.GetFontSize());
            var padding = node.GetPadding(0, 0, node.GetFontSize());
            var border = node.GetBorderWidth();
            // §8.6 split-vs-unsplit: content in ONE painted segment means an unsplit box — all
            // four sides paint, and a side whose edge item landed elsewhere (e.g. a whitespace
            // line that §9.4.2 turns into no line box at all) hangs OUTWARD past the content,
            // exactly like the element-text Box path. Content in SEVERAL segments — several
            // lines, or ONE line the bidi reordering split within — is a split box: a side masks
            // to the join unless its own edge landed in that segment.
            var painted = lines.SelectMany(static l => l.Value.Segments)
                               .Count(static s => LineRect(s) is { } r && r.Height > 0f);
            var unsplit = painted == 1;
            foreach (var kv in lines.OrderBy(static l => l.Key))
            foreach (var seg in kv.Value.Segments)
            {
                if (LineRect(seg) is not { } rect || rect.Height <= 0f) continue;
                var (hasLeading, hasTrailing) = (seg.HasLeading, seg.HasTrailing);
                var keepLeft = hasLeading || unsplit;
                var keepRight = hasTrailing || unsplit;
                boxes.Add(new BoxDimensions
                {
                    // Horizontally a reserved side's zones sit INSIDE the union when its net
                    // advance is positive (deflate this box's own margin/padding/border); when a
                    // negative margin makes the net advance <= 0 the edge span was empty and not
                    // folded into rect, so the content edge already sits at rect.Left/Right
                    // (containing-block-017/018). A join side hugs the content; an unsplit box's
                    // unreserved side hangs OUTWARD. Vertically nothing is reserved, so the
                    // border box always extends OUTWARD past the content area.
                    ContentBox = new SKRect(
                        hasLeading ? rect.Left + Math.Max(0f, margin.Left + padding.Left + border.Left) : rect.Left,
                        rect.Top,
                        hasTrailing ? rect.Right - Math.Max(0f, margin.Right + padding.Right + border.Right) : rect.Right,
                        rect.Bottom),
                    Padding = new EdgeSizes
                    {
                        Top = padding.Top,
                        Bottom = padding.Bottom,
                        Left = keepLeft ? padding.Left : 0f,
                        Right = keepRight ? padding.Right : 0f,
                    },
                    Border = new EdgeSizes
                    {
                        Top = border.Top,
                        Bottom = border.Bottom,
                        Left = keepLeft ? border.Left : 0f,
                        Right = keepRight ? border.Right : 0f,
                    },
                });
            }
            node.InlineFragmentBoxes = boxes.Count > 0 ? boxes : null;
        }

        // The segment's content area: the box's own-baseline content, widened (never heightened)
        // by content shifted off it. A box with no content on its own baseline (only edge
        // spans, which are 0 tall) keeps the shifted content's extent, as before.
        static SKRect? LineRect(WrapperSegment line) =>
            (line.Rect, line.Shifted) switch
            {
                ({ } own, { } off) when own.Height > 0f =>
                    new SKRect(Math.Min(own.Left, off.Left), own.Top, Math.Max(own.Right, off.Right), own.Bottom),
                ({ } own, { } off) => new SKRect(Math.Min(own.Left, off.Left), off.Top, Math.Max(own.Right, off.Right), off.Bottom),
                (var own, null) => own,
                (null, var off) => off,
            };
    }

    /// <summary>
    /// For an item aligned baseline/sub/super/middle/length/percentage, the distance from ITS
    /// OWN top down to wherever it aligns against the line's shared baseline (CSS 2.1 §10.8.1).
    /// 'baseline' uses the item's intrinsic ascent directly; 'sub'/'super' shift it down/up by
    /// ~0.15em; 'middle' aligns the item's vertical centre with the baseline plus half the
    /// PARENT box's x-height (its first font's, Ahem's 0.8em); a &lt;length&gt;/&lt;percentage&gt;
    /// raises (positive) or lowers (negative) the box's baseline by that distance.
    /// </summary>
    /// <summary>The §10.8.1 line-box alignment of a placed item. 'vertical-align' does not
    /// inherit (§5.5): a bare text run carries none of its own, so its alignment is the
    /// initial 'baseline' (§9.2.1.1: an anonymous inline box takes the initial value for every
    /// non-inherited property). A synthesized #text resolves property values through the shared
    /// style of its ELEMENT — reading that element's 'vertical-align' here aligned the text
    /// with the ELEMENT instead of with the element's baseline: for cell text that element is
    /// the table cell, whose UA default 'vertical-align: middle' is the §17.5.3 CELL-in-row
    /// alignment, not a line-box one (table-height-algorithm-004), and for the text of a
    /// 'vertical-align: top' span it top-aligned the text instead of hanging it on the span's
    /// baseline (anonymous-inline-inherit-001). Only a 'vertical-align' DECLARED on the text
    /// itself (a JS/pseudo projection) is the text's own.</summary>
    private static VerticalAlignType LineItemVerticalAlign(LayoutNode node)
    {
        if (node.TagName != "#text") return node.GetVerticalAlign();
        return node.TryResolveStyle("vertical-align", out _) ? node.GetVerticalAlign() : VerticalAlignType.Baseline;
    }

    /// <summary>The inline ancestor a baseline-aligned item hangs its baseline ON (§10.8.1:
    /// "baseline: align the box's baseline with the baseline of the parent box"). Walking up
    /// from the item, 'vertical-align: baseline' ancestors pass the baseline through; the first
    /// 'top'/'bottom' one anchors its whole baseline-hanging subtree to the line-box edge it
    /// aligns to. Other non-baseline ancestor values (middle, sub, …) return null — those keep
    /// the legacy item-level alignment.</summary>
    private static LayoutNode? BaselineAnchorHost(LayoutNode node, out VerticalAlignType hostVa)
    {
        hostVa = VerticalAlignType.Baseline;
        for (var p = node.Parent; p is not null && p.GetDisplay() == DisplayType.Inline; p = p.Parent)
        {
            var v = p.GetVerticalAlign();
            if (v is VerticalAlignType.Top or VerticalAlignType.Bottom) { hostVa = v; return p; }
            if (v != VerticalAlignType.Baseline) return null;
        }
        return null;
    }

    /// <summary>The strut reach (ascent above / descent below the baseline, both positive) of
    /// an inline box with its own font and line-height — the baseline an empty 'top'-aligned
    /// span offers its content (§10.8.1).</summary>
    private static (float Above, float Below) InlineStrut(LayoutNode node)
    {
        using var font = TextMeasure.CreateFont(node);
        var lh = node.GetLineHeight(node.GetFontSize());
        var above = TextMeasure.ComputeAscent(font, lh);
        return (above, lh - above);
    }

    private static float AboveBaselineComponent(InlineItem item, VerticalAlignType vAlign)
    {
        var above = vAlign switch
        {
            VerticalAlignType.Middle => item.Height / 2f + HalfParentXHeight(item.Look),
            // §10.8.1: 'text-top'/'text-bottom' align with the PARENT's content area (its font's
            // ascent above / descent below the baseline) — baseline-relative, not the line box's
            // top/bottom they were treated as (vertical-align-117a, vertical-align-top-bottom-001).
            VerticalAlignType.TextTop => ParentContentArea(item.Look).Ascent,
            VerticalAlignType.TextBottom => item.Height - ParentContentArea(item.Look).Descent,
            // §10.8.1 leaves the sub/super shift to the UA, and a UA raises the box by a
            // fraction of the PARENT's font size, not of the box's own: a 0.4em run raised by
            // 0.15 of itself moves 3.8px where the 4em block's line-through sits 19.2px above
            // the baseline (text-decoration-va-sub-super-003), and a 50px Ahem run raised by
            // 0.15 of itself moves 7.5px where a 50px image on the same baseline reaches 10px
            // higher (c544-valgn-000). One third up and one fifth down of the parent's font is
            // the browser convention and satisfies both: 16.7px and 10px at 50px/1in.
            VerticalAlignType.Sub => item.Ascent - ParentFontSize(item.Look) * SubShiftEm,
            VerticalAlignType.Super => item.Ascent + ParentFontSize(item.Look) * SuperShiftEm,
            _ => item.Ascent, // baseline
        };
        if (vAlign is VerticalAlignType.Length or VerticalAlignType.Percentage)
            above += item.Look.GetVerticalAlignOffset();
        return above;
    }

    /// <summary>§10.8.1's UA-defined 'sub'/'super' shifts, in the parent's em.</summary>
    internal const float SubShiftEm = 0.2f;
    internal const float SuperShiftEm = 1f / 3f;

    /// <summary>The font size the 'sub'/'super' shift is measured in: the aligned inline box's
    /// parent's (§10.8.1 is UA-defined, and every browser shifts by the parent's em — a
    /// 0.4em run inside a 4em block moves as the 4em text does).</summary>
    internal static float ParentFontSize(LayoutNode node)
    {
        var aligned = node.TagName.StartsWith('#') ? node.Parent ?? node : node;
        return (aligned.Parent ?? aligned).GetFontSize();
    }

    /// <summary>The ascent and descent (both positive) of the aligned box's PARENT's first
    /// font — its content area about the baseline (§10.6.1), which 'text-top' and
    /// 'text-bottom' align with.</summary>
    private static (float Ascent, float Descent) ParentContentArea(LayoutNode node)
    {
        var aligned = node.TagName.StartsWith('#') ? node.Parent ?? node : node;
        return ContentAreaMetrics(aligned.Parent ?? aligned);
    }

    /// <summary>§10.8.1 'middle': half the x-height of the aligned box's PARENT. A text item
    /// is aligned through the element that holds it, so its parent is that element's parent.
    /// A quarter of the item's own font size stood in for it, lowering a middle-aligned Ahem
    /// box 7px against its 48px parent (vertical-align-114).</summary>
    private static float HalfParentXHeight(LayoutNode node)
    {
        var aligned = node.TagName.StartsWith('#') ? node.Parent ?? node : node;
        var parent = aligned.Parent ?? aligned;
        return parent.GetFontSize() * TextMeasure.XHeightRatio(parent) / 2f;
    }

    /// <summary>White-space modes that allow soft wrapping (CSS 2.1 16.6): 'nowrap' and 'pre' never do.</summary>
    private static bool WrapsLines(LayoutNode node) =>
        node.GetWhiteSpace() is WhiteSpace.Normal or WhiteSpace.PreWrap or WhiteSpace.PreLine;

    /// <summary>A collapsible or preserved space that offers a break: NOT a no-break space.</summary>
    private static bool IsBreakSpace(char c) => c is ' ' or '\t' or '\n' or '\r' or '\f';

    private static bool IsAtomicInline(InlineItem item) =>
        item.Kind is InlineItemKind.Image or InlineItemKind.InlineBlock or InlineItemKind.InlineFlex or InlineItemKind.InlineTable;

    private static bool IsAncestorOrSelf(LayoutNode ancestor, LayoutNode node)
    {
        for (var n = node; n is not null; n = n.Parent)
            if (ReferenceEquals(n, ancestor)) return true;
        return false;
    }

    /// <summary>
    /// Whether a line may break between the content already on the line (from
    /// <paramref name="lineStart"/>) and <paramref name="next"/>. A space at the boundary under a
    /// wrapping white-space mode is an opportunity, so is an atomic inline beside it (treated as
    /// an ideograph, CSS Text) and a &lt;wbr&gt;; text meeting text with no space is not: the
    /// boundary of an inline box is no break opportunity on its own.
    /// </summary>
    /// <summary>True when the line's last placed content item ends with a collapsible space
    /// (§16.6.1): a following leading space collapses into it. Inline-box edges, struts and
    /// out-of-flow items are transparent, as in the cross-boundary collapse itself.</summary>
    private static bool FollowsCollapsibleSpace(List<(InlineItem item, float relX, float relY)> placed, int lineStart)
    {
        for (var k = placed.Count - 1; k >= lineStart; k--)
        {
            var pit = placed[k].item;
            if (pit.Kind is InlineItemKind.InlineEdge or InlineItemKind.OutOfFlow or InlineItemKind.Float or InlineItemKind.Strut) continue;
            return pit.Kind == InlineItemKind.Text && pit.Text is { Length: > 0 } pt && IsCssSpace(pt[^1]) &&
                pit.Node?.GetWhiteSpace() is not (WhiteSpace.Pre or WhiteSpace.PreWrap);
        }
        return false;
    }

    /// <summary>The width of the spaces a text item starts with. They collapse into the space
    /// before them (§16.6.1) and must not count when its first words are fitted on the line
    /// (c5519-ibrdr-r-000: the word after 'here: ' and a border wrapped one space too early).</summary>
    private static float CollapsedLeadingSpaceWidth(InlineItem item)
    {
        var text = item.Text ?? "";
        var spaces = text.Length - text.TrimStartCss().Length;
        if (spaces == 0) return 0f;
        using var font = TextMeasure.CreateFont(item.Look);
        var (ls, wsp) = TextMeasure.SpacingOf(item.Look);
        return TextMeasure.MeasureSingleLine(text[..spaces], font, -1f, ls, wsp, item.Look).Width;
    }

    private static bool BreakAllowedBefore(List<(InlineItem item, float relX, float relY)> placed, int lineStart, InlineItem next)
    {
        InlineItem? prev = null;
        for (var k = placed.Count - 1; k >= lineStart; k--)
        {
            var it = placed[k].item;
            if (it.Kind == InlineItemKind.InlineEdge)
            {
                if (it.Node.TagName == "WBR") return true;
                continue;
            }
            if (it.Kind is InlineItemKind.OutOfFlow or InlineItemKind.Strut) continue;
            prev = it;
            break;
        }
        if (prev is null)
        {
            // The line holds only edge items so far (the span's own leading margin, say):
            // a break is the NEXT item's own decision, not a free one. A word glued to the
            // box edge ('<span style="margin-left:100px">This…') has no break opportunity
            // between the boundary and the letter — committing the edge as an empty first
            // line box both phantom-wrapped the line and dropped the indent
            // (text-indent-wrap-001's inline-margin reference rendered the paragraph one
            // line low and unindented).
            return next.Kind == InlineItemKind.Text && next.Text is { Length: > 0 } nx &&
                   IsBreakSpace(nx[0]) && WrapsLines(next.Node);
        }
        return BreakBetween(prev, next);
    }

    private static bool BreakBetween(InlineItem prev, InlineItem next)
    {
        // The space checks consult BOTH sides before deciding: the whitespace between two
        // inline siblings collapses across the boundary, and the soft wrap opportunity
        // survives when EITHER element's own space allows it. Checking the next side alone
        // suppressed every break into a white-space: nowrap span whose leading space sat
        // next to a normal element's breakable trailing space (float-nowrap-3: 'Some' plus a
        // nowrap span never wrapped, the whole line overflowed and its nested float vanished).
        if (next.Kind == InlineItemKind.Text && next.Text is { Length: > 0 } nt && IsBreakSpace(nt[0]) &&
            !nt.IsCssWhiteSpaceOnly() && WrapsLines(next.Node))
            return true;
        if (prev.Kind == InlineItemKind.Text && prev.Text is { Length: > 0 } pt && IsBreakSpace(pt[^1]) &&
            WrapsLines(prev.Node))
        {
            // UAX #14 LB7 (× SP) / CSS Text 3 §5.1: never break BEFORE a preserved space —
            // moving preserved pre/pre-wrap spaces onto the next line splits a mixed-space run
            // instead of keeping all adjacent spaces together (white-space-mixed-001).
            if (next.Kind == InlineItemKind.Text && next.Text is { Length: > 0 } nextPreserved &&
                IsBreakSpace(nextPreserved[0]) &&
                next.Node.GetWhiteSpace() is WhiteSpace.Pre or WhiteSpace.PreWrap)
                return false;
            return true;
        }
        if (IsAtomicInline(next)) return WrapsLines(next.Node.Parent ?? next.Node) && (prev.Kind != InlineItemKind.Text || WrapsLines(prev.Node));
        if (IsAtomicInline(prev)) return WrapsLines(prev.Node.Parent ?? prev.Node) && (next.Kind != InlineItemKind.Text || WrapsLines(next.Node));
        return false;
    }

    /// <summary>
    /// The placed index at which the current line can last be cut: just after the content item
    /// preceding the latest break opportunity, keeping the closing edges of the inline boxes that
    /// content belongs to (a span's end padding stays with its last word). Null when the line has
    /// no opportunity after its first item.
    /// </summary>
    private static int? LastOpportunity(List<(InlineItem item, float relX, float relY)> placed, int lineStart)
    {
        for (var k = placed.Count - 1; k > lineStart; k--)
        {
            var it = placed[k].item;
            if (it.Kind is InlineItemKind.InlineEdge or InlineItemKind.OutOfFlow or InlineItemKind.Strut) continue;
            // Find the content before entry k and decide whether the boundary breaks.
            var j = k - 1;
            var wbr = false;
            while (j >= lineStart && placed[j].item.Kind is InlineItemKind.InlineEdge or InlineItemKind.OutOfFlow or InlineItemKind.Strut)
            {
                if (placed[j].item.Node.TagName == "WBR") wbr = true;
                j--;
            }
            if (j < lineStart) continue;
            if (!wbr && !BreakBetween(placed[j].item, it)) continue;
            var cut = j + 1;
            while (cut < k && placed[cut].item.Kind == InlineItemKind.InlineEdge &&
                   IsAncestorOrSelf(placed[cut].item.Node, placed[j].item.Node))
                cut++;
            return cut;
        }
        return null;
    }

    /// <summary>
    /// Splits text item <paramref name="index"/> after its first run of break spaces when its
    /// white-space wraps, so the part glued to the preceding content stays on the line while the
    /// rest starts after a real break opportunity. False when there is nothing to split off.
    /// </summary>
    private static bool SplitAtFirstOpportunity(List<InlineItem> items, int index)
    {
        var item = items[index];
        if (item.Kind != InlineItemKind.Text || item.Text is not { Length: > 1 } text || !WrapsLines(item.Node))
            return false;
        var space = 0;
        while (space < text.Length && !IsBreakSpace(text[space])) space++;
        if (space == 0 || space >= text.Length) return false;
        var end = space;
        while (end < text.Length && IsBreakSpace(text[end])) end++;
        if (end >= text.Length) return false;

        using var font = TextMeasure.CreateFont(item.Look);
        var lh = item.Look.GetLineHeight(item.Look.GetFontSize());
        var (ls, wsp) = TextMeasure.SpacingOf(item.Look);
        var head = text[..end];
        var tail = text[end..];
        var (hw, hh, ha) = TextMeasure.MeasureSingleLine(head, font, lh, ls, wsp, item.Look);
        var (tw, th, ta) = TextMeasure.MeasureSingleLine(tail, font, lh, ls, wsp, item.Look);
        items[index] = item with { Text = head, Width = hw, Height = hh, ContentW = hw, ContentH = hh, Ascent = ha,
                                   BidiRuns = SliceRuns(item, 0, end) };
        items.Insert(index + 1, item with { Text = tail, Width = tw, Height = th, ContentW = tw, ContentH = th, Ascent = ta,
                                            BidiRuns = SliceRuns(item, end, text.Length - end) });
        return true;
    }

    /// <summary>The placed index of the line's last content item (not an inline edge or an
    /// out-of-flow record), or null when the line holds none after its start.</summary>
    private static int? LastContentIndex(List<(InlineItem item, float relX, float relY)> placed, int lineStart)
    {
        for (var k = placed.Count - 1; k >= lineStart; k--)
            if (placed[k].item.Kind is not (InlineItemKind.InlineEdge or InlineItemKind.OutOfFlow))
                return k;
        return null;
    }

    /// <summary>The indices of the floats in the run glued to item <paramref name="index"/>
    /// (up to the next break opportunity), last first so they can be removed in turn.</summary>
    private static List<int> FloatsInGluedRun(List<InlineItem> items, int index)
    {
        var found = new List<int>();
        for (var j = index; j < items.Count; j++)
        {
            var it = items[j];
            if (it.Kind == InlineItemKind.Float) { found.Add(j); continue; }
            if (j > index && it.Kind == InlineItemKind.Text && it.Text is { Length: > 0 } t &&
                WrapsLines(it.Node) && IsBreakSpace(t[0]))
                break;
            if (it.Kind is InlineItemKind.LineBreak) break;
        }
        found.Reverse();
        return found;
    }

    /// <summary>The width of the content glued to an in-run float's position: what follows
    /// the float on its line up to the next break opportunity (all of it in a nowrap run). The
    /// line cannot end at the float without an opportunity there, so a float placed beside the
    /// line must leave room for that content too (float-nowrap-8: 'Some <float/> text that
    /// overflows' in a nowrap 10ch box drops the float below the line instead of covering
    /// 'text'). Zero when the content before the float ends in a breakable space.</summary>
    private static float GluedWidthAfterFloat(List<InlineItem> items, int floatIndex, InlineItem? before)
    {
        if (before is { Kind: InlineItemKind.Text, Text: { Length: > 0 } bt } && IsBreakSpace(bt[^1]) &&
            WrapsLines(before.Node))
            return 0f;
        var width = 0f;
        for (var j = floatIndex + 1; j < items.Count; j++)
        {
            var it = items[j];
            if (it.Kind is InlineItemKind.Float or InlineItemKind.OutOfFlow) continue;
            if (it.Kind is InlineItemKind.LineBreak) break;
            if (it.Kind == InlineItemKind.Text)
            {
                if (it.Text is not { Length: > 0 } t) continue;
                if (!WrapsLines(it.Node)) { width += it.Width; continue; }
                if (IsBreakSpace(t[0])) break;
                var end = 0;
                while (end < t.Length && !IsBreakSpace(t[end])) end++;
                if (end >= t.Length) { width += it.Width; continue; }
                using var font = TextMeasure.CreateFont(it.Look);
                var lh = it.Look.GetLineHeight(it.Look.GetFontSize());
                var (ls, wsp) = TextMeasure.SpacingOf(it.Look);
                width += TextMeasure.MeasureSingleLine(t[..end], font, lh, ls, wsp, it.Look).Item1;
                break;
            }
            if (IsAtomicInline(it) && WrapsLines(it.Node.Parent ?? it.Node)) break;
            width += it.Width;
        }
        return width;
    }

    /// <summary>Whether an overflowing text item breaks into one item per line (see
    /// <see cref="SplitToFit"/>) rather than being re-measured as one wrapped block.</summary>
    private static bool SplitsPerLine(InlineItem item) =>
        item.Kind == InlineItemKind.Text && WrapsLines(item.Node) &&
        (item.FirstLine is not null || item.Node.GetWhiteSpace() == WhiteSpace.Normal);

    /// <summary>CSS Text 3 §7.2 'text-align-last': how the last line of a block container's
    /// run, and a line ended by a forced break, is aligned. The property inherits; the vendored
    /// parser does not flag it inherited, so the nearest ancestor-or-self that sets a value other
    /// than 'auto' decides (a descendant re-declaring 'auto' cannot be told from no declaration).
    /// 'auto' aligns the line by <paramref name="lineAlign"/>, the 'text-align' value, except
    /// that 'justify' leaves the line at the start edge (§16.2).</summary>
    internal static TextAlign LastLineAlign(LayoutNode node, TextAlign lineAlign)
    {
        for (var n = node; n is not null; n = n.Parent)
        {
            var raw = (n.TryResolveStyle("text-align-last", out var ov)
                ? ov
                : n.Style.GetPropertyValueSafe("text-align-last"))?.Trim().ToLowerInvariant();
            if (raw is null or "" or "auto" or "inherit" or "unset") continue;
            var rtl = node.GetDirection() == "rtl";
            return raw switch
            {
                "center" => TextAlign.Center,
                "right" => TextAlign.Right,
                "left" => TextAlign.Left,
                "justify" => TextAlign.Justify,
                "start" => rtl ? TextAlign.Right : TextAlign.Left,
                "end" => rtl ? TextAlign.Left : TextAlign.Right,
                _ => Auto(),
            };
        }
        return Auto();

        TextAlign Auto() => lineAlign != TextAlign.Justify ? lineAlign
            : node.GetDirection() == "rtl" ? TextAlign.Right : TextAlign.Left;
    }

    /// <summary>Breaks a text item at its last opportunity whose text (trailing spaces
    /// hanging, §16.6.1) fits <paramref name="availW"/>; when not even the first word fits, at
    /// the first opportunity (that word overflows alone). The head keeps the spaces after its
    /// last word. Null when the text has no opportunity before its last word.</summary>
    private static (InlineItem Head, InlineItem Tail)? SplitToFit(InlineItem item, float availW, bool requireFit = false)
    {
        if (item.Text is not { Length: > 1 } text) return null;
        using var font = TextMeasure.CreateFont(item.Look);
        var lh = item.Look.GetLineHeight(item.Look.GetFontSize());
        var (ls, wsp) = TextMeasure.SpacingOf(item.Look);
        var start = 0;
        while (start < text.Length && IsBreakSpace(text[start])) start++;   // leading spaces are no opportunity
        var cut = -1;
        for (var i = start; i < text.Length; i++)
        {
            if (!IsBreakSpace(text[i])) continue;
            var wordEnd = i;
            while (i < text.Length && IsBreakSpace(text[i])) i++;
            if (i >= text.Length) break;                                    // trailing spaces only
            var width = TextMeasure.MeasureSingleLine(text[..wordEnd], font, lh, ls, wsp, item.Look).Width;
            if (width > availW + 0.01f)
            {
                if (cut < 0 && !requireFit) cut = i;   // not even the first word fits: it overflows alone
                break;
            }
            cut = i;
            i--;
        }
        if (cut <= 0 || cut >= text.Length) return null;
        var head = text[..cut];
        var tail = text[cut..];
        var (hw, hh, ha) = TextMeasure.MeasureSingleLine(head, font, lh, ls, wsp, item.Look);
        var (tw, th, ta) = TextMeasure.MeasureSingleLine(tail, font, lh, ls, wsp, item.Look);
        return (item with { Text = head, Width = hw, Height = hh, ContentW = hw, ContentH = hh, Ascent = ha, WrappedLines = null,
                            BidiRuns = SliceRuns(item, 0, cut) },
                item with { Text = tail, Width = tw, Height = th, ContentW = tw, ContentH = th, Ascent = ta, WrappedLines = null,
                            BidiRuns = SliceRuns(item, cut, text.Length - cut) });
    }

    /// <summary>True when everything after item <paramref name="index"/> is a closing
    /// inline-box edge, an out-of-flow marker or more collapsible whitespace — nothing that
    /// renders on the line.</summary>
    private static bool OnlyClosingEdgesFollow(List<InlineItem> items, int index)
    {
        for (var j = index + 1; j < items.Count; j++)
        {
            var it = items[j];
            if (it.Kind is InlineItemKind.OutOfFlow || it is { Kind: InlineItemKind.InlineEdge, TrailingEdge: true })
                continue;
            // More collapsible whitespace collapses into this one.
            if (it.Kind == InlineItemKind.Text && it.Text is { } t && t.IsCssWhiteSpaceOnly() &&
                it.Node?.GetWhiteSpace() is not (WhiteSpace.Pre or WhiteSpace.PreWrap))
                continue;
            return false;
        }
        return true;
    }

    /// <summary>The width of a text slice with its node's font and letter/word spacing.</summary>
    private static float StrippedWidth(LayoutNode node, string text)
    {
        using var font = TextMeasure.CreateFont(node);
        var (ls, wsp) = TextMeasure.SpacingOf(node);
        return TextMeasure.MeasureWithSpacing(text, font, ls, wsp, node: node);
    }

    /// <summary>A text item laid out as ONE line. A re-measured item that wrapped carries
    /// <see cref="InlineItem.WrappedLines"/> only when floats gave it bands; its height (the sum
    /// of its lines) is what always tells.</summary>
    private static bool IsSingleLineText(InlineItem item)
    {
        if (item.Kind != InlineItemKind.Text || item.WrappedLines is not null) return false;
        var lineHeight = item.Look.GetLineHeight(item.Look.GetFontSize());
        if (item.Height <= lineHeight + 0.5f) return true;
        // One line that used a fallback face is taller than the node's own line (§10.8.1): its
        // trailing space was kept as if the text had wrapped (c5519-brdr-r-001's arrows).
        if (!item.Look.IsNormalLineHeight() || item.Text is not { Length: > 0 } text) return false;
        using var font = TextMeasure.CreateFont(item.Look);
        return item.Height <= TextMeasure.NormalLineMetrics(text, font, lineHeight, item.Look).Height + 0.5f;
    }

    /// <summary>Splits a single-line, wrapping text item after its LAST run of break spaces
    /// (the head keeps those spaces, which hang at the line end, §16.6.1). Null when the text
    /// has no break opportunity before its final word.</summary>
    private static (InlineItem Head, InlineItem Tail)? SplitAtLastOpportunity(InlineItem item)
    {
        if (!IsSingleLineText(item) || item.Text is not { Length: > 1 } text || !WrapsLines(item.Node))
            return null;
        var end = text.Length;
        while (end > 0 && IsBreakSpace(text[end - 1])) end--;   // trailing spaces are not a split
        var start = end;
        while (start > 0 && !IsBreakSpace(text[start - 1])) start--;
        if (start == 0 || start >= end) return null;
        var spacesStart = start;
        while (spacesStart > 0 && IsBreakSpace(text[spacesStart - 1])) spacesStart--;
        if (spacesStart == 0) return null;                       // only leading spaces
        using var font = TextMeasure.CreateFont(item.Look);
        var lh = item.Look.GetLineHeight(item.Look.GetFontSize());
        var (ls, wsp) = TextMeasure.SpacingOf(item.Look);
        var head = text[..start];
        var tail = text[start..];
        var (hw, hh, ha) = TextMeasure.MeasureSingleLine(head, font, lh, ls, wsp, item.Look);
        var (tw, th, ta) = TextMeasure.MeasureSingleLine(tail, font, lh, ls, wsp, item.Look);
        return (item with { Text = head, Width = hw, Height = hh, ContentW = hw, ContentH = hh, Ascent = ha,
                            BidiRuns = SliceRuns(item, 0, start) },
                item with { Text = tail, Width = tw, Height = th, ContentW = tw, ContentH = th, Ascent = ta,
                            BidiRuns = SliceRuns(item, start, text.Length - start) });
    }

    /// <summary>Recomputes the line's baseline accumulators from what is placed on it — needed
    /// after the line is cut back to an earlier break opportunity, and by CommitLine over the
    /// line's content range. Below is the 0-floored reach the float-band heuristics read;
    /// BelowSigned is the §10.8.1 signed bottom edge the committed line height takes (negative
    /// when every box ends above the baseline).</summary>
    private static (float Above, float Below, float BelowSigned, float TopH, float BottomH, bool HasBaseline) LineMetrics(
        List<(InlineItem item, float relX, float relY)> placed, int lineStart, int lineEnd)
    {
        float above = 0f, below = 0f, topH = 0f, bottomH = 0f;
        var belowSigned = float.NegativeInfinity;
        var hasBaseline = false;
        for (var k = lineStart; k < lineEnd; k++)
        {
            var it = placed[k].item;
            if (it.Kind is InlineItemKind.InlineEdge or InlineItemKind.OutOfFlow) continue;
            var va = LineItemVerticalAlign(it.Node);
            // §10.8.1: an item hanging on a 'top'/'bottom' inline ancestor's baseline resolves
            // its reach from that host at CommitLine, not from the line's baseline.
            if (va is not (VerticalAlignType.Top or VerticalAlignType.Bottom) &&
                BaselineAnchorHost(it.Node, out _) is not null) continue;
            switch (va)
            {
                case VerticalAlignType.Top:
                    topH = Math.Max(topH, it.Height);
                    break;
                case VerticalAlignType.Bottom:
                    bottomH = Math.Max(bottomH, it.Height);
                    break;
                default:
                    above = Math.Max(above, AboveBaselineComponent(it, va));
                    below = Math.Max(below, it.Height - AboveBaselineComponent(it, va));
                    belowSigned = Math.Max(belowSigned, it.Height - AboveBaselineComponent(it, va));
                    hasBaseline = true;
                    break;
            }
        }
        return (above, below, belowSigned, topH, bottomH, hasBaseline);
    }

    /// <summary>A child that puts nothing on the line: collapsible whitespace, a comment or a
    /// display:none element (a &lt;script&gt; left alone in a split inline's first piece,
    /// block-in-inline-insert-015).</summary>
    private static bool RendersNothingInline(LayoutNode node) =>
        IsCollapsibleWhitespaceText(node) || node.TagName is "#comment" or "#pi" ||
        node.GetDisplay() == DisplayType.None;

    /// <summary>True when <paramref name="node"/> contributes no in-flow inline content (adds
    /// floats and out-of-flow boxes on top of <see cref="RendersNothingInline"/>). Used when the
    /// enclosing inline has non-zero horizontal edges (§9.4.2) so its padding box still gets a
    /// strut and fragment on its line (abspos-float-with-inline-container), without emitting a
    /// strut on a zero-height line for an edgeless empty relative span.</summary>
    private static bool HasNoInFlowInlineContent(LayoutNode node) =>
        RendersNothingInline(node) ||
        node.GetPosition() is PositionType.Absolute or PositionType.Fixed ||
        (node.TagName != "#text" && node.GetFloat() != FloatType.None);

    /// <summary>CSS 2.1 §16.6.1 collapsible white-space characters (excludes U+00A0 NBSP and
    /// Unicode spaces such as U+2000 en quad).</summary>
    private static bool IsCssSpace(char c) => c is ' ' or '\t' or '\n' or '\r' or '\f';

    /// <summary>A text node holding only collapsible whitespace (no rendered glyph; a no-break
    /// space is content).</summary>
    private static bool IsCollapsibleWhitespaceText(LayoutNode node) =>
        node.TagName == "#text" && (node.DisplayText ?? "").IsCssWhiteSpaceOnly() &&
        node.GetWhiteSpace() is not (WhiteSpace.Pre or WhiteSpace.PreWrap);

    /// <summary>Whether an element with no rendered children had source text made only of
    /// white space that 'white-space' collapses (§16.6.1): the parser trimmed it to nothing,
    /// but it is still one collapsible space in the inline formatting context.</summary>
    internal static bool HoldsOnlyCollapsibleSpace(LayoutNode node)
    {
        var ws = node.GetWhiteSpace();
        if (node.TextOverride is not null || node.DomNode is not AngleSharp.Dom.IElement element ||
            ws is WhiteSpace.Pre or WhiteSpace.PreWrap)
            return false;
        var sawSpace = false;
        foreach (var child in element.ChildNodes)
        {
            if (child is AngleSharp.Dom.IComment) continue;
            if (child is not AngleSharp.Dom.IText text) return false;
            foreach (var ch in text.Data)
            {
                if (ch is not (' ' or '\t' or '\n' or '\r' or '\f')) return false;
                // Under pre-line a newline is a forced break, not a collapsible space.
                if (ch == '\n' && ws == WhiteSpace.PreLine) return false;
                sawSpace = true;
            }
        }
        return sawSpace;
    }

    /// <summary>An element that is an empty, non-replaced inline box (no children, no text):
    /// replaced and form elements keep their own paths.</summary>
    private static bool IsEmptyNonReplacedInline(LayoutNode node) =>
        !node.TagName.StartsWith('#') && string.IsNullOrEmpty(node.DisplayText) &&
        node.TagName is not ("IMG" or "CANVAS" or "VIDEO" or "AUDIO" or "IFRAME" or "OBJECT" or "EMBED"
            or "SVG" or "svg" or "INPUT" or "TEXTAREA" or "SELECT" or "BUTTON" or "METER" or "PROGRESS"
            or "SCRIPT" or "STYLE" or "TEMPLATE") &&
        !IsReplacedImage(node);

    /// <summary>Whether the node's margin, padding and border are its own. Element boxes, the
    /// ::first-letter box (§5.12.2: its margin and padding properties apply) and the
    /// ::before/::after boxes (§12.1: non-inherited properties take their initial values unless
    /// the pseudo-element declares them), whose borrowed geometry the parser resets to the
    /// initial values. Other '#' boxes are anonymous and read their element's values.</summary>
    internal static bool HasOwnInlineEdges(LayoutNode node) =>
        !node.TagName.StartsWith('#') || node.TagName == "#pseudo-first-letter" || IsBeforeAfterBox(node);

    /// <summary>A ::before/::after generated box (§12.1): a real inline box with its own (reset,
    /// then declared) margin, padding, border and background, unlike the anonymous '#' boxes.</summary>
    internal static bool IsBeforeAfterBox(LayoutNode node) =>
        node.TagName is "#pseudo-before" or "#pseudo-after";

    private static InlineItem EdgeItem(LayoutNode node, float width, bool trailing = false) =>
        new(InlineItemKind.InlineEdge, node, null, width, 0, default, default, default, width, 0, 0, trailing);

    /// <summary>
    /// CSS 2.1 §8.4: the HORIZONTAL margins and padding of a non-replaced inline box are laid out
    /// — they push whatever follows along the line — while its vertical ones do not affect the
    /// line box's height. Returns the widths to reserve before and after the box's own content.
    /// </summary>
    internal static (float Leading, float Trailing) InlineBoxEdges(
        LayoutNode node, float maxWidth, float viewportHeight)
    {
        // Anonymous boxes (#text and friends) resolve their styles from the element they came
        // from, so asking them for a margin would apply the parent's a second time.
        if (!HasOwnInlineEdges(node)) return (0f, 0f);

        if (IsBrokenAroundInFlowBlock(node)) return (0f, 0f);

        // §8.6 (bidi box model): an inline box that is NOT split by bidi reordering keeps its
        // physical sides — 'margin-left' reserves space on the left of the line whatever the
        // element's direction is. The start/end-side placement §8.6 prescribes for boxes SPLIT
        // across reordered fragments needs the full UBA (mixed-direction runs); until then the
        // reversed scopes this engine produces keep every inline box contiguous, so the sides
        // stay physical here too. (The bidi-box-model margins/padding families assert exactly
        // this: side margins are unaffected by directionality.)

        var fontSize = node.GetFontSize();
        var margin = node.GetMargin(maxWidth, viewportHeight, fontSize);
        var padding = node.GetPadding(maxWidth, viewportHeight, fontSize);
        // §8.4: the horizontal MARGIN, PADDING and BORDER of a non-replaced inline box are laid
        // out — borders were omitted here, so a 90px inline border advanced the line by nothing
        // and its ring painted (or clipped) 180px too far left (border-width-applies-to-008).
        var border = node.GetBorderWidth();
        // 'auto' is 0 on an inline box (§10.3.1), not the block-level centring rule.
        var left = (node.IsAutoMarginLeft() ? 0f : margin.Left) + padding.Left + border.Left;
        var right = (node.IsAutoMarginRight() ? 0f : margin.Right) + padding.Right + border.Right;
        return (left, right);
    }

    /// <summary>CSS 2.1 §9.4.2: whether an inline box has a non-zero horizontal margin, padding
    /// or border — any one of them, not their sum. Such a box keeps its line even when empty:
    /// a 200px 'border-right' under a -200px 'margin-right' reserves no width, yet the border
    /// paints (margin-right-114).</summary>
    internal static bool HasNonZeroInlineEdge(LayoutNode node) => NonZeroInlineEdgeSides(node) is (true, _) or (_, true);

    /// <summary>Per side, whether the inline box's margin, padding or border there is non-zero
    /// (§9.4.2), whatever the side's net width.</summary>
    private static (bool Left, bool Right) NonZeroInlineEdgeSides(LayoutNode node)
    {
        if (!HasOwnInlineEdges(node)) return (false, false);
        var fontSize = node.GetFontSize();
        var margin = node.GetMargin(0f, 0f, fontSize);
        var padding = node.GetPadding(0f, 0f, fontSize);
        var border = node.GetBorderWidth();
        return ((!node.IsAutoMarginLeft() && margin.Left != 0f) || padding.Left != 0f || border.Left != 0f,
                (!node.IsAutoMarginRight() && margin.Right != 0f) || padding.Right != 0f || border.Right != 0f);
    }

    /// <summary>Whether any inline box in <paramref name="root"/>'s subtree carries horizontal
    /// edge space (margin, padding or border). The bidi scope split reads this: an override
    /// scope WITHOUT edge boxes routes to the paragraph-level reordering (the §16.2 pass
    /// reproduces the whole-stream reversal exactly), while a scope WITH them keeps the legacy
    /// child-sequence reversal — the §8.6 physical-side edge reservation keys on it, and
    /// the paragraph pass does not model split-box edges. The available width only matters for
    /// percentage margins, which the bidi families do not use; a generous value keeps the
    /// predicate a pure function of the declared edges.</summary>
    internal static bool SubtreeHasEdgeBoxes(LayoutNode root)
    {
        var pending = new System.Collections.Generic.Stack<LayoutNode>();
        pending.Push(root);
        while (pending.TryPop(out var node))
        {
            var (leading, trailing) = InlineBoxEdges(node, 4096f, 600f);
            if (leading > 0f || trailing > 0f) return true;
            foreach (var child in node.Children) pending.Push(child);
        }
        return false;
    }

    // -------------------------------------------------------------------------
    // CSS 2.1 §16.2 / UAX #9 subset
    // -------------------------------------------------------------------------

    // The bidi scope predicates (BidiIsRtlOverride / BidiReversesContent / ReverseText) live on
    // DrawCommandExtensions beside the direction/unicode-bidi style readers, because the
    // reversal has to agree between layout and painting through RenderedText. Layout's two
    // additional obligations are the child-SEQUENCE reversals below: inside a reversed scope
    // the character stream reverses as a whole, so the child order reverses at every level,
    // while each inline box's own edge items stay at its physical boundaries (§8.6 — side
    // margins are unaffected by directionality).

    /// <summary>The embedding scope chain of an item's node: the embed/override declarations
    /// between the node and the paragraph container (exclusive — UAX #9 X8: an ancestor block's
    /// embedding does not cross the paragraph boundary, so the UA sheet's block-level
    /// unicode-bidi: embed must not leak into this paragraph's levels), outermost first. A leaf
    /// ELEMENT's own declaration opens the scope over its content (the item's node is that
    /// element); a synthesized #text node carries no declaration of its own — its shared parent
    /// style object must not double-count the container's scope, which the paragraph base
    /// already accounts for.</summary>
    private static List<LayoutNode> ScopeChain(LayoutNode? node, LayoutNode container)
    {
        var chain = new List<LayoutNode>();
        var start = node is not null && node.TagName.StartsWith('#') ? node.Parent : node;
        for (var n = start; n is not null && !ReferenceEquals(n, container); n = n.Parent)
        {
            if (n.GetUnicodeBidi() is not ("embed" or "bidi-override")) continue;
            chain.Insert(0, n);
        }
        return chain;
    }

    /// <summary>X2/X3 down the chain: each scope takes the least (odd|even) level above the
    /// level its parent scope established.</summary>
    private static int ChainLevel(List<LayoutNode> chain, bool baseLtr)
    {
        var level = baseLtr ? 0 : 1;
        foreach (var scope in chain)
        {
            var rtl = scope.GetDirection() == "rtl";
            if (rtl) level = level % 2 == 0 ? level + 1 : level + 2;
            else level = level % 2 == 0 ? level + 2 : level + 1;
        }
        return level;
    }

    /// <summary>Whether the run offers any line-break opportunity: a forced break, an atomic
    /// inline, or a collapsible space in wrappable text. Explicit formatting characters are
    /// measured as zero-width (X9) and offer nothing.</summary>
    private static bool CanWrap(List<InlineItem> run)
    {
        foreach (var it in run)
        {
            if (it.Kind is InlineItemKind.LineBreak or InlineItemKind.InlineBlock
                or InlineItemKind.InlineTable or InlineItemKind.InlineFlex or InlineItemKind.Image)
                return true;
            if (it.Kind == InlineItemKind.Text && it.Text is { Length: > 0 } t)
            {
                var ws = it.Node?.GetWhiteSpace() ?? WhiteSpace.Normal;
                if (ws is WhiteSpace.Pre or WhiteSpace.NoWrap) continue;
                foreach (var c in t)
                    if (IsCssSpace(c)) return true;
            }
        }
        return false;
    }

    /// <summary>§16.2 / UAX #9 §3.4: engages the PER-LINE bidi reordering for a WRAPPING run.
    /// Line breaks are found on the logical stream (the line loop is untouched — widths are
    /// order-invariant and opportunities logical), the paragraph levels resolve ONCE over the
    /// whole logical stream, and each committed line box reorders independently (L1/L2) at
    /// emission. Returns the transformed item list with per-item level runs stamped
    /// (<see cref="InlineItem.BidiRuns"/>) when the run qualifies, null when it stays on the
    /// existing paths.
    ///
    /// Risk scoping: engages only when the run carries explicit formatting characters or
    /// embed/override scopes AND overflows a band it can wrap in, the paragraph base is LTR
    /// (an RTL base anchors its visual line at the right edge, which this pass does not model),
    /// no item routes to the legacy whole-stream reversal, no edge belongs to an rtl-direction
    /// box (collection already mirrors those around forced breaks), no float is active, and
    /// every item is text, an inline edge, a strut or a break. Pure base-RTL wrapped text and
    /// strong-RTL wrapped runs without scopes stay on the existing paint-time per-line path
    /// until separately validated.</summary>
    private static List<InlineItem>? TryBeginWrappingBidi(List<InlineItem> items, LayoutNode? container, float firstW, bool floatsActive)
    {
        if (items.Count == 0 || container is null || floatsActive) return null;
        if (container.BidiReversesContentForLayout()) return null;
        foreach (var it in items)
        {
            if (it.Node?.BidiReversesContentForLayout() == true) return null;
            if (it.Kind is not (InlineItemKind.Text or InlineItemKind.InlineEdge or InlineItemKind.Strut or InlineItemKind.LineBreak))
                return null;
            if (it.Kind == InlineItemKind.InlineEdge && it.Node.GetDirection() == "rtl") return null;
        }
        if (container.GetDirection() == "rtl") return null;

        // The paragraph-level pass's engagement gates: strong RTL content, an embed/override
        // scope, or a declared container override — AND (the per-line mode's own gate) explicit
        // formatting characters or a scope, without which a wrapping run keeps the existing
        // paint-time per-line reordering.
        var hasBidi = false;
        var hasExplicitOrScope = container.GetUnicodeBidi() == "bidi-override";
        var streamLength = 0;
        foreach (var it in items)
        {
            if (it.Kind != InlineItemKind.Text || it.Text is not { Length: > 0 } gate) continue;
            streamLength += gate.Length;
            if (!hasBidi && Bidi.HasBidiContent(gate)) hasBidi = true;
            if (!hasExplicitOrScope && Bidi.HasExplicitFormatting(gate)) hasExplicitOrScope = true;
            if (ScopeChain(it.Node, container).Count > 0) { hasBidi = true; hasExplicitOrScope = true; }
        }
        if (!hasBidi || !hasExplicitOrScope) return null;

        // The same logical-order preparations the paragraph-level pass applies before its gate —
        // in the same order, so the width gate below sees the same composed run ReorderForBidi
        // would: a run that collapses down to one band stays on the single-line path.
        items = TrimRunEndSpace(items);
        items = CollapseSpacesAcrossBoundaries(items);

        // The single-line gate inverted, measured on the prepared run exactly like
        // ReorderForBidi's: only a run that overflows a band it can wrap in needs the per-line
        // mode (a run that fits one line takes the paragraph-level pass).
        var totalWidth = 0f;
        foreach (var it in items)
        {
            if (it.Kind == InlineItemKind.Text && it.Text is { Length: > 0 } t && Bidi.HasExplicitFormatting(t))
            {
                var clean = Bidi.WithoutExplicitFormatting(t);
                totalWidth += clean.Length == 0 ? 0f : MeasureSlice(it, clean);
            }
            else totalWidth += it.Width;
        }
        if (totalWidth <= firstW + 0.5f || !CanWrap(items)) return null;

        // Resolve the paragraph levels ONCE on the full logical stream (X1-X8, explicit controls
        // included); each line box later slices these levels (UAX #9 §3.4: L1/L2 per line box).
        var stream = new System.Text.StringBuilder(streamLength);
        var ranges = new List<(int ItemIndex, int Start, int Length)>();
        for (var i = 0; i < items.Count; i++)
        {
            var it = items[i];
            if (it.Kind != InlineItemKind.Text || string.IsNullOrEmpty(it.Text)) continue;
            ranges.Add((i, stream.Length, it.Text.Length));
            stream.Append(it.Text);
        }
        if (ranges.Count == 0) return null;
        var spans = new List<Bidi.Span>();
        var scopeSpans = new List<(LayoutNode Scope, int Start, int End)>();
        var scopeIndex = new Dictionary<LayoutNode, int>(ReferenceEqualityComparer.Instance);
        foreach (var (itemIndex, start, length) in ranges)
        {
            foreach (var scope in ScopeChain(items[itemIndex].Node, container))
            {
                if (scopeIndex.TryGetValue(scope, out var si))
                    scopeSpans[si] = (scope, scopeSpans[si].Start, start + length);
                else
                {
                    scopeIndex[scope] = scopeSpans.Count;
                    scopeSpans.Add((scope, start, start + length));
                }
            }
        }
        foreach (var (scope, start, end) in scopeSpans)
            spans.Add(new Bidi.Span(start, end - start, scope.GetDirection() == "rtl",
                scope.GetUnicodeBidi() == "bidi-override"));
        if (container.GetUnicodeBidi() == "bidi-override")
            spans.Insert(0, new Bidi.Span(0, stream.Length, container.GetDirection() == "rtl", Override: true));
        var (levels, _) = Bidi.Reorder(stream.ToString(), baseLtr: true, spans);

        // X9 + run stamping: strip the explicit controls exactly like StripExplicitFormatting
        // (a controls-only item drops out) and record each kept char's level as runs over the
        // STRIPPED text, so the line loop's own splits and trims re-slice them (SliceRuns) and
        // the per-line pass reads them back at emission.
        var result = new List<InlineItem>(items.Count);
        var rangeIndex = 0;
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.Kind != InlineItemKind.Text || item.Text is not { Length: > 0 } text)
            {
                result.Add(item);
                continue;
            }
            while (rangeIndex < ranges.Count && ranges[rangeIndex].ItemIndex < i) rangeIndex++;
            if (rangeIndex >= ranges.Count || ranges[rangeIndex].ItemIndex != i)
            {
                result.Add(item);
                continue;
            }
            var start = ranges[rangeIndex].Start;
            rangeIndex++;
            var clean = Bidi.WithoutExplicitFormatting(text);
            if (clean.Length == 0) continue; // X9: a controls-only item renders nothing
            // L1 (UAX #9 §3.4, applied per line box at emission): a white space character that
            // immediately precedes an X9-removed formatting control resets to the paragraph
            // level. Inside an override scope the control would otherwise hold the space at the
            // scope's level and L2 would carry it to the visual start of the reversed run —
            // bidi-004's line 3 renders its pre-PDF space between the runs at the paragraph
            // level, exactly like the reference's plain-LTR twin. (Single-line runs never see
            // these runs — they keep the paragraph-level pass's own resolution.)
            var resetToBase = new bool[clean.Length];
            var lastKeptClean = -1;
            var lastKeptChar = '\0';
            var kept = 0;
            for (var k = 0; k < text.Length; k++)
            {
                if (Bidi.IsEmbeddingControl(text[k]))
                {
                    if (lastKeptClean >= 0 && IsCssSpace(lastKeptChar))
                        resetToBase[lastKeptClean] = true;
                    continue;
                }
                lastKeptClean = kept;
                lastKeptChar = text[k];
                kept++;
            }
            var runs = new List<BidiRun>();
            var ci = 0;
            for (var k = 0; k < text.Length; k++)
            {
                if (Bidi.IsEmbeddingControl(text[k])) continue;
                var level = resetToBase[ci] ? 0 : levels[start + k];
                if (runs.Count > 0 && runs[^1].Level == level && runs[^1].Start + runs[^1].Length == ci)
                    runs[^1] = runs[^1] with { Length = runs[^1].Length + 1 };
                else
                    runs.Add(new BidiRun(ci, 1, level));
                ci++;
            }
            var width = MeasureSlice(item, clean);
            result.Add(item with { Text = clean, Width = width, ContentW = width, BidiRuns = runs });
        }
        return result;
    }

    /// <summary>UAX #9 §3.4 per line box: one committed line's logical slice reorders
    /// independently. L1 trims the collapsible space at the LOGICAL line end before the
    /// reorder (a reversed run must not carry it to the visual start); the fragment split, the
    /// L2 order passes and the §8.6 edge re-anchoring then run on the slice with the levels
    /// resolved once over the whole paragraph (<see cref="InlineItem.BidiRuns"/>). Returns the
    /// visual sequence with relX assigned cumulatively from the line's start anchor; every
    /// placed item emits at least one entry.</summary>
    private static List<(InlineItem Item, float RelX, float RelY)> ReorderLineForBidi(
        List<(InlineItem item, float relX, float relY)> slice, float x0, LayoutNode container)
    {
        // L1 (§16.6.1 + UAX #9 L1): the collapsible space at the logical line end is removed
        // before the reorder — the same trim the logical emission applies at fold time.
        var items = new List<InlineItem>(slice.Count);
        for (var k = 0; k < slice.Count; k++) items.Add(slice[k].item);
        for (var k = items.Count - 1; k >= 0; k--)
        {
            var it = items[k];
            if (it.Kind is InlineItemKind.InlineEdge or InlineItemKind.OutOfFlow or InlineItemKind.Float or InlineItemKind.Strut)
                continue;
            // A re-measured item whose wrap produced ONE slice still paints its whole text on
            // this line, so the line-end trim applies to it too (IsSingleLineText rejects any
            // WrappedLines, which would leave the space for the reversal to carry visual-start).
            if ((IsSingleLineText(it) || it.WrappedLines is { Count: 1 }) && it.Text is { Length: > 0 } text && IsBreakSpace(text[^1]) &&
                it.Node.GetWhiteSpace() is not (WhiteSpace.Pre or WhiteSpace.PreWrap))
            {
                var trimmedText = text.TrimEndCss();
                var trimmedW = MeasureSlice(it, trimmedText);
                items[k] = it with
                {
                    Text = trimmedText,
                    Width = trimmedW,
                    ContentW = trimmedW,
                    BidiRuns = SliceRuns(it, 0, trimmedText.Length),
                };
            }
            break;
        }

        // Fragment split at level-run boundaries — the paragraph-level pass's second half,
        // applied to this line's slice. Zero-width markers (edges, struts, emptied text) ride at
        // their innermost scope's level.
        const bool baseLtr = true; // the engagement gate keeps the paragraph base LTR
        var fragments = new List<BidiFragment>();
        var fragRelY = new List<float>();
        var edges = new List<(InlineItem Item, int Logical, float RelY)>();
        for (var k = 0; k < items.Count; k++)
        {
            var item = items[k];
            var relY = slice[k].relY;
            if (item.Kind == InlineItemKind.InlineEdge)
            {
                edges.Add((item, fragments.Count, relY));
                continue;
            }
            if (item.Kind == InlineItemKind.Text && item.Text is { Length: > 0 } text)
            {
                if (item.BidiRuns is { Count: > 0 } runs)
                {
                    foreach (var r in runs)
                    {
                        if (r.Start >= text.Length) continue;
                        var part = text.Substring(r.Start, Math.Min(r.Length, text.Length - r.Start));
                        if (part.Length == 0) continue;
                        fragments.Add(new BidiFragment(item, part, r.Level, MeasureSlice(item, part)));
                        fragRelY.Add(relY);
                    }
                }
                else
                {
                    fragments.Add(new BidiFragment(item, text, 0, item.Width));
                    fragRelY.Add(relY);
                }
                continue;
            }
            // A strut, or a text item the L1 trim emptied: a zero-width marker riding at its
            // innermost scope's level.
            fragments.Add(new BidiFragment(item, null, ChainLevel(ScopeChain(item.Node, container), baseLtr), item.Width));
            fragRelY.Add(relY);
        }

        // A zero-width marker between two characters does not break the L2 run they belong to:
        // it takes the level of the text beside it, the previous character winning.
        int? next = null;
        for (var fi = fragments.Count - 1; fi >= 0; fi--)
        {
            if (fragments[fi].Text is not null) { next = fragments[fi].Level; continue; }
            if (fragments[fi].Source.Kind == InlineItemKind.LineBreak) { next = null; continue; }
            if (next is { } nv) fragments[fi] = fragments[fi] with { Level = nv };
        }
        int? previous = null;
        for (var fi = 0; fi < fragments.Count; fi++)
        {
            if (fragments[fi].Text is not null) { previous = fragments[fi].Level; continue; }
            if (fragments[fi].Source.Kind == InlineItemKind.LineBreak)
            {
                fragments[fi] = fragments[fi] with { Level = 0 };
                previous = null;
                continue;
            }
            if (previous is { } pv) fragments[fi] = fragments[fi] with { Level = pv };
        }

        // Fragment-granularity L2: reverse maximal runs at each level, highest first. Only the
        // ORDER moves here — each fragment's own chars reverse at emission (odd level).
        var order = Enumerable.Range(0, fragments.Count).ToList();
        var highest = 0;
        foreach (var f in fragments) highest = Math.Max(highest, f.Level);
        for (var level = highest; level >= 1; level--)
        {
            var k = 0;
            while (k < order.Count)
            {
                if (fragments[order[k]].Level >= level)
                {
                    var m = k;
                    while (m < order.Count && fragments[order[m]].Level >= level) m++;
                    order.Reverse(k, m - k);
                    k = m;
                }
                else k++;
            }
        }

        // §8.6: "render the margins, borders and padding in visual order (not logical order)".
        // Each edge lands on the box's left-most/right-most generated fragment WITHIN this line:
        // the leading edge precedes the box's first visual fragment and the trailing edge follows
        // the last, so a box the reordering split within the line keeps its outer sides on the
        // outer fragments and masks the join sides (FlushWrapperFragments' per-segment masking).
        var position = new int[fragments.Count];
        for (var p = 0; p < order.Count; p++) position[order[p]] = p;
        var insertBefore = new List<(int Logical, InlineItem Item, float RelY)>?[fragments.Count + 1];
        foreach (var (edge, logical, relY) in edges)
        {
            var first = int.MaxValue;
            var last = -1;
            if (edge.Node is { } box)
                for (var fi = 0; fi < fragments.Count; fi++)
                    if (IsAncestorOrSelf(box, fragments[fi].Source.Node))
                    {
                        first = Math.Min(first, position[fi]);
                        last = Math.Max(last, position[fi]);
                    }
            int anchor;
            if (first == int.MaxValue)
            {
                // A box with no content of its own on this line (an empty inline): keep its
                // edges where the logical sequence put them, next to the neighbouring fragment.
                anchor = logical < order.Count ? position[logical] : order.Count;
                if (edge.TrailingEdge && anchor > 0) anchor--;
                else if (edge.TrailingEdge) anchor = 0;
            }
            else anchor = edge.TrailingEdge ? last + 1 : first;
            (insertBefore[anchor] ??= []).Add((logical, edge, relY));
        }

        var result = new List<(InlineItem Item, float RelX, float RelY)>(items.Count);
        var relX = x0;
        void EmitEdges(int at)
        {
            if (insertBefore[at] is not { } list) return;
            list.Sort((a, b) => a.Logical.CompareTo(b.Logical));
            foreach (var (_, edge, relY) in list)
            {
                result.Add((edge, relX, relY));
                relX += edge.Width;
            }
        }
        for (var p = 0; p < order.Count; p++)
        {
            EmitEdges(p);
            var f = fragments[order[p]];
            var relY = fragRelY[order[p]];
            if (f.Text is null || f.Source.Kind != InlineItemKind.Text)
            {
                result.Add((f.Source, relX, relY));
                relX += f.Source.Width;
                continue;
            }
            var visual = f.Level % 2 == 1 ? Bidi.MirrorGlyphs(StyleExtensions.ReverseText(f.Text)) : f.Text;
            var width = f.Level % 2 == 1 ? MeasureSlice(f.Source, visual) : f.Width;
            result.Add((f.Source with { Text = visual, Width = width, ContentW = width, BidiRuns = null }, relX, relY));
            relX += width;
        }
        EmitEdges(order.Count);
        return result;
    }

    /// <summary>The paragraph-level bidirectional reordering (§16.2 / UAX #9), applied to the
    /// collected inline items when the composed run carries RTL-class content or an embedding
    /// scope and fits one line. Returns null when the run needs no reordering — the caller keeps
    /// the logical order.
    ///
    /// The text items compose one character stream (in logical order); <see cref="Bidi.Reorder"/>
    /// resolves the embedding levels and the L2 reordering. The visual line then composes at two
    /// granularities: each text item SPLITS at its level-run boundaries (so every fragment is
    /// homogeneous), the fragment sequence runs the L2 passes at fragment granularity (a run
    /// that crosses item boundaries reverses the fragment order), and each fragment's own chars
    /// reverse when its level is odd. With homogeneous fragments that composition is exactly the
    /// whole-stream L2 — the same order the reviewed painted-order judges compare against.
    /// Non-text items (edges, images, inline blocks) ride the fragment passes at their innermost
    /// embedding scope's level.</summary>
    private static List<InlineItem>? ReorderForBidi(List<InlineItem> items, LayoutNode? container, float firstW)
    {
        if (items.Count == 0 || container is null) return null;

        // Each side of a forced break is a line of its own (UAX #9 §3.4 L2 works per line): the
        // inside marker of an rtl item stands at the right end of the first line, not of the run
        // (list-style-position-025). Only for the runs the base-direction rule below engages for.
        if (container.GetDirection() == "rtl" && items.Any(i => i.Kind == InlineItemKind.LineBreak) &&
            items.All(i => i.Kind is InlineItemKind.Text or InlineItemKind.OutOfFlow or InlineItemKind.Strut or InlineItemKind.LineBreak))
        {
            var lines = new List<InlineItem>();
            for (var start = 0; start < items.Count;)
            {
                var end = items.FindIndex(start, i => i.Kind == InlineItemKind.LineBreak);
                if (end < 0) end = items.Count;
                var line = items.GetRange(start, end - start);
                lines.AddRange(ReorderForBidi(line, container, firstW) ?? line);
                if (end < items.Count) lines.Add(items[end]);
                start = end + 1;
            }
            return lines;
        }

        // Paragraphs under an active bidi-override scope WITH edge boxes keep the legacy
        // whole-stream reversal: the §8.6 physical-side edge reservation and the mirrored join
        // sides of split boxes key on that mechanism, and the pass's forced-R output diverges
        // from it in the twin-walk shapes (the unicode-bidi-applies-to families measure the
        // legacy's line geometry). An edge-less scope routes here instead.
        foreach (var it in items)
            if (it.Node?.BidiReversesContentForLayout() == true) return StripExplicitFormatting(items);

        // The cheap gate: strong RTL / Arabic content anywhere in the run, or an embedding
        // scope (an override reverses pure-Latin content too — bidi-box-model-003's
        // 'dnoceS tsriF' carries no RTL-class character).
        var hasBidi = false;
        var streamLength = 0;
        foreach (var it in items)
        {
            if (it.Kind != InlineItemKind.Text || it.Text is not { Length: > 0 } gate) continue;
            streamLength += gate.Length;
            if (!hasBidi && Bidi.HasBidiContent(gate)) hasBidi = true;
            // A declared embed/override on an inline element above the item opens a scope even
            // for pure-Latin content: an rtl override reverses 'dnoceS' with no RTL-class char
            // present (bidi-box-model-006).
            if (!hasBidi && ScopeChain(it.Node, container).Count > 0) hasBidi = true;
        }
        if (!hasBidi)
        {
            // A DECLARED override on the container reverses pure-Latin content too
            // (bidi-box-model-003's 'dnoceS tsriF' carries no RTL-class character). The UA
            // sheet's block-level unicode-bidi: embed must NOT count — it is parity-neutral
            // decoration on every block, and gating on it engaged the pass for paragraphs it
            // never needed to touch (the rtl-span padding reservation, the Latin embed spans
            // the box-model families pin).
            hasBidi = container.GetUnicodeBidi() == "bidi-override";
            // UAX #9 resolves levels from the paragraph's BASE direction whatever the
            // characters are, so an RTL paragraph reorders pure-Latin content too: '1. text'
            // paints '.text .1' — the EN and the neutrals beside it take the paragraph level
            // and L2 moves the digit to the visual right end. That is exactly what
            // list-style-position-024's reference shows for its RTL inside marker ('.1' at
            // the line's start edge); without this the single-line path painted logical
            // order and the marker sat at the line's left end. The wrapped-line paint path
            // already gates on base rtl the same way (BidiReordersByLine).
            // The engagement is limited to runs the pass places exactly — text and the
            // zero-width markers that ride with it (out-of-flow records, struts). A run
            // carrying inline EDGES, a line break, an atomic inline or a float keeps the
            // legacy path: the pass re-anchors a split box's edges to its visual fragments
            // (§8.6), which diverges from the mirrored join sides the legacy path paints
            // and the corpus validates (rtl-basic, containing-block-018), and it re-levels
            // atomic inlines and floats (floats-placement-007).
            if (!hasBidi && container.GetDirection() == "rtl" && items.All(i =>
                i.Kind is InlineItemKind.Text or InlineItemKind.OutOfFlow or InlineItemKind.Strut))
                hasBidi = true;
        }
        if (!hasBidi) return StripExplicitFormatting(items);

        // §16.6.1: a collapsible space at the end of the line is removed. The run reorders as
        // one line, so its logical end IS the line end — trim it before the L2 passes, or an
        // override scope after the space relocates it to the middle of the visual line
        // (bidi-011's source '...ST ' painted the space between 'TEST' and the span).
        items = TrimRunEndSpace(items);
        // §16.6.1 (css-text-3 §4.1.1 phase I): a collapsible space that follows another
        // collapsible space - even across an inline box boundary - is removed, and that happens
        // before the bidi reordering, on the LOGICAL order. Collapsing after the reordering
        // compares visual neighbours instead: '<bdo dir=ltr>A <bdo dir=rtl> B </bdo> C</bdo>'
        // must keep 'A ', 'B ', 'C' (painted 'A  BC'), not lose the space the rtl run carries
        // to its visual start (white-space-bidirectionality-001).
        items = CollapseSpacesAcrossBoundaries(items);

        // Single-line gate: line breaking must stay on the logical order, so a run that CAN wrap
        // and overflows keeps it (a wrapped RTL line re-evaluates the algorithm per line box).
        // A run with no break opportunities (no spaces in wrappable text, no <br>, no atomic
        // inlines) always stays on one line box even when it overflows a shrink-to-fit container
        // (bidi-007b..010b), so it still reorders. Explicit formatting characters are measured
        // as zero-width (X9).
        var totalWidth = 0f;
        foreach (var it in items)
        {
            if (it.Kind == InlineItemKind.Text && it.Text is { Length: > 0 } t &&
                Bidi.HasExplicitFormatting(t))
            {
                var clean = Bidi.WithoutExplicitFormatting(t);
                totalWidth += clean.Length == 0 ? 0f : MeasureSlice(it, clean);
            }
            else totalWidth += it.Width;
        }
        if (totalWidth > firstW + 0.5f && CanWrap(items)) return StripExplicitFormatting(items);

        var baseLtr = container.GetDirection() != "rtl";

        // Compose the stream and record each text item's range; adjacent text items with the
        // same scope chain merge into one span (a scope's items are contiguous — collection
        // walks depth-first).
        var stream = new System.Text.StringBuilder(streamLength);
        var ranges = new List<(int ItemIndex, int Start, int Length)>();
        var spans = new List<Bidi.Span>();
        var textItems = new List<int>();
        for (var i = 0; i < items.Count; i++)
        {
            var it = items[i];
            if (it.Kind != InlineItemKind.Text || string.IsNullOrEmpty(it.Text))
            {
                // Zero-width markers (edges, breaks, out-of-flow) take their innermost scope's
                // level so they ride the fragment passes with the content they sit between.
                continue;
            }
            var start = stream.Length;
            stream.Append(it.Text);
            ranges.Add((i, start, it.Text.Length));
            textItems.Add(i);
        }
        if (ranges.Count == 0) return null;

        // Spans from scope chains: one span per SCOPE ELEMENT, over the combined range of every
        // text item that element's scope contains (a scope's items are contiguous - collection
        // walks depth-first). Each element in a chain opens its own span, so a nested scope's
        // span sits inside its ancestor's and X2-X5 push the inner level on top of the outer
        // one (§16.2: an embed/override opens an additional level relative to the enclosing
        // one; UAX #9 X1-X8). Emitting only each item's innermost scope flattened the nesting:
        // <bdo dir=ltr>A <bdo dir=rtl> B </bdo> C</bdo> resolved A/C at level 2 and B at 1
        // beside them instead of 2 / 3 / 2, and L2 reversed the whole line
        // (white-space-bidirectionality-001). Outer scopes are added first, so a scope that
        // shares its exact range with an ancestor still nests beneath it.
        var scopeSpans = new List<(LayoutNode Scope, int Start, int End)>();
        var scopeIndex = new Dictionary<LayoutNode, int>(ReferenceEqualityComparer.Instance);
        foreach (var (itemIndex, start, length) in ranges)
        {
            foreach (var scope in ScopeChain(items[itemIndex].Node, container))
            {
                if (scopeIndex.TryGetValue(scope, out var si))
                    scopeSpans[si] = (scope, scopeSpans[si].Start, start + length);
                else
                {
                    scopeIndex[scope] = scopeSpans.Count;
                    scopeSpans.Add((scope, start, start + length));
                }
            }
        }
        foreach (var (scope, start, end) in scopeSpans)
            spans.Add(new Bidi.Span(start, end - start, scope.GetDirection() == "rtl",
                scope.GetUnicodeBidi() == "bidi-override"));
        // The establishing block's own declaration boxes the WHOLE paragraph (§16.2: an
        // override/embed on the block applies to its inline content) — the chain walk stops at
        // the container, so this scope never appears in the per-item chains. It comes first so
        // the inner spans' X rules compute from its raised level.
        var containerBidi = container.GetUnicodeBidi();
        // Override only: the UA sheet's embed sits on every block (parity-neutral noise) and
        // a declared container embed has no corpus case — the declared span embeds arrive
        // through the chains above.
        if (containerBidi == "bidi-override")
            spans.Insert(0, new Bidi.Span(0, stream.Length, container.GetDirection() == "rtl",
                Override: true));

        var (levels, _) = Bidi.Reorder(stream.ToString(), baseLtr, spans);

        // Split every text item at its level-run boundaries, then run the L2 passes at fragment
        // granularity (order only) and reverse each odd-level fragment's own chars. The item
        // sequence is preserved: a non-text item takes its fragment slot at its own position
        // in the stream (an image between two text runs keeps that place under the reversal).
        // Inline EDGES are not part of the character stream at all — §8.6 attaches them to the
        // box's first/last VISUAL fragment, which is re-established below.
        var fragments = new List<BidiFragment>();
        var edges = new List<(InlineItem Item, int Logical)>();
        var rangeIndex = 0;
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.Kind == InlineItemKind.InlineEdge)
            {
                edges.Add((item, fragments.Count));
                continue;
            }
            if (item.Kind == InlineItemKind.Text)
            {
                while (rangeIndex < ranges.Count && ranges[rangeIndex].ItemIndex < i) rangeIndex++;
                if (rangeIndex >= ranges.Count || ranges[rangeIndex].ItemIndex != i) continue;
                var (_, start, length) = ranges[rangeIndex];
                rangeIndex++;
                var logical = item.Text!;
                var runStart = 0;
                for (var k = 1; k <= length; k++)
                {
                    if (k < length && levels[start + k] == levels[start + runStart]) continue;
                    // X9: the explicit formatting characters inside the run do not render, so a
                    // slice that is only controls yields no fragment.
                    var slice = Bidi.WithoutExplicitFormatting(logical[runStart..k]);
                    var level = levels[start + runStart];
                    if (slice.Length > 0)
                        fragments.Add(new BidiFragment(item, slice, level, MeasureSlice(item, slice)));
                    runStart = k;
                }
                continue;
            }
            // A zero-width marker (break, out-of-flow record, strut) or an atomic inline rides
            // at its innermost scope's level (base level when none).
            fragments.Add(new BidiFragment(item, null, ChainLevel(ScopeChain(item.Node, container), baseLtr), item.Width));
        }

        // A zero-width inline box between two characters does not break the L2 run they belong
        // to (bidi-span-001's empty <span> between Hebrew letters). Such markers take the level
        // of the text beside them rather than their scope chain's base level; the previous
        // character wins so a marker stays with the run it follows.
        int? next = null;
        for (var fi = fragments.Count - 1; fi >= 0; fi--)
        {
            if (fragments[fi].Text is not null) { next = fragments[fi].Level; continue; }
            if (fragments[fi].Source.Kind == InlineItemKind.LineBreak) { next = null; continue; }
            if (next is { } nv) fragments[fi] = fragments[fi] with { Level = nv };
        }
        int? previous = null;
        for (var fi = 0; fi < fragments.Count; fi++)
        {
            if (fragments[fi].Text is not null) { previous = fragments[fi].Level; continue; }
            if (fragments[fi].Source.Kind == InlineItemKind.LineBreak)
            {
                // A <br> is a line terminator: reordering never crosses a line box, so it stays
                // at level 0 and the runs on either side reverse individually ('ע<br>ע' keeps
                // its two lines, font-family-015), and no marker takes a level across it.
                fragments[fi] = fragments[fi] with { Level = 0 };
                previous = null;
                continue;
            }
            if (previous is { } pv)
                fragments[fi] = fragments[fi] with { Level = pv };
        }

        // Fragment-granularity L2: reverse maximal runs at each level, highest first. Only the
        // ORDER moves here — each fragment's own chars reverse below (odd level ⇒ reversed),
        // which composes with the passes exactly like the whole-stream reversal.
        var order = Enumerable.Range(0, fragments.Count).ToList();
        var highest = 0;
        foreach (var f in fragments) highest = Math.Max(highest, f.Level);
        for (var level = highest; level >= 1; level--)
        {
            var k = 0;
            while (k < order.Count)
            {
                if (fragments[order[k]].Level >= level)
                {
                    var m = k;
                    while (m < order.Count && fragments[order[m]].Level >= level) m++;
                    order.Reverse(k, m - k);
                    k = m;
                }
                else k++;
            }
        }

        // §8.6: "render the margins, borders and padding in visual order (not logical order)".
        // Each edge lands on the box's left-most/right-most generated fragment. For a box split
        // by the reordering that is the first/last content fragment in VISUAL order, so the
        // leading edge precedes the box's first visual fragment and the trailing edge follows
        // the last. An unsplit box keeps both edges around its one fragment.
        var position = new int[fragments.Count];
        for (var p = 0; p < order.Count; p++) position[order[p]] = p;
        var insertBefore = new List<(int Logical, InlineItem Item)>?[fragments.Count + 1];
        foreach (var (edge, logical) in edges)
        {
            var first = int.MaxValue;
            var last = -1;
            if (edge.Node is { } box)
                for (var fi = 0; fi < fragments.Count; fi++)
                    if (IsAncestorOrSelf(box, fragments[fi].Source.Node))
                    {
                        first = Math.Min(first, position[fi]);
                        last = Math.Max(last, position[fi]);
                    }
            int anchor;
            if (first == int.MaxValue)
            {
                // A box with no content of its own (an empty inline): keep its edges where the
                // logical sequence put them, next to the neighbouring fragment.
                anchor = logical < order.Count ? position[logical] : order.Count;
                if (edge.TrailingEdge && anchor > 0) anchor--;
                else if (edge.TrailingEdge) anchor = 0;
            }
            else anchor = edge.TrailingEdge ? last + 1 : first;
            (insertBefore[anchor] ??= []).Add((logical, edge));
        }

        var result = new List<InlineItem>(items.Count);
        void EmitEdges(int at)
        {
            if (insertBefore[at] is not { } list) return;
            list.Sort((a, b) => a.Logical.CompareTo(b.Logical));
            foreach (var (_, edge) in list) result.Add(edge);
        }
        for (var p = 0; p < order.Count; p++)
        {
            EmitEdges(p);
            var f = fragments[order[p]];
            if (f.Text is null || f.Source.Kind != InlineItemKind.Text)
            {
                result.Add(f.Source);
                continue;
            }
            var visual = f.Level % 2 == 1 ? Bidi.MirrorGlyphs(StyleExtensions.ReverseText(f.Text)) : f.Text;
            var width = f.Level % 2 == 1 ? MeasureSlice(f.Source, visual) : f.Width;
            result.Add(f.Source with { Text = visual, Width = width, ContentW = width, SpacesCollapsed = true });
        }
        EmitEdges(order.Count);
        return result;
    }

    /// <summary>One homogeneous slice of a text item (or a riding non-text item) during the
    /// paragraph-level bidi reordering: <see cref="Level"/> is the slice's embedding level.</summary>
    private sealed record BidiFragment(InlineItem Source, string? Text, int Level, float Width);

    /// <summary>X9's zero-width rendering applied to the collected items when the paragraph
    /// pass does not reorder them: an explicit formatting control (RLE/LRE/RLO/LRO/PDF) must
    /// occupy no space and paint nothing, so each text item's rendered string loses them and
    /// is re-measured. Returns null when nothing changed, letting the caller keep its list.</summary>
    private static List<InlineItem>? StripExplicitFormatting(List<InlineItem> items)
    {
        List<InlineItem>? result = null;
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.Kind != InlineItemKind.Text || item.Text is not { Length: > 0 } text ||
                !Bidi.HasExplicitFormatting(text))
            {
                result?.Add(item);
                continue;
            }
            result ??= items.Take(i).ToList();
            var clean = Bidi.WithoutExplicitFormatting(text);
            if (clean.Length == 0) continue;
            var width = MeasureSlice(item, clean);
            result.Add(item with { Text = clean, Width = width, ContentW = width });
        }
        return result;
    }

    private static float MeasureSlice(InlineItem source, string slice)
    {
        if (source.Look is not { } node) return 0f;
        using var font = TextMeasure.CreateFont(node);
        var (ls, wsp) = TextMeasure.SpacingOf(node);
        return TextMeasure.MeasureSingleLine(slice, font, -1f, ls, wsp, node).Width;
    }

    /// <summary>§16.6.1 phase I on the logical item order: a collapsible space that follows
    /// another collapsible space is removed, across inline-box boundaries too (inline-box
    /// edges, struts, floats and out-of-flow markers are transparent, as in the line loop's own
    /// collapse). The explicit formatting controls RLE/LRE/RLO/LRO/PDF are transparent as well:
    /// X9 removes them from rendering, and css-text-3 §4.1.1 collapses the spaces on either
    /// side of a zero-width bidi control ('x &#x202E; x &#x202C; x' keeps one space before
    /// each 'x', white-space-collapsing-bidi-001). Preserved spaces (pre / pre-wrap) stay on
    /// either side. An item left empty is dropped. Returns the input list when nothing
    /// collapses.</summary>
    private static List<InlineItem> CollapseSpacesAcrossBoundaries(List<InlineItem> items)
    {
        List<InlineItem>? result = null;
        var previousEndsInSpace = false;
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.Kind is InlineItemKind.InlineEdge or InlineItemKind.OutOfFlow
                or InlineItemKind.Float or InlineItemKind.Strut)
            {
                result?.Add(item);
                continue;
            }
            if (item.Kind != InlineItemKind.Text || item.Text is not { Length: > 0 } text)
            {
                // §16.6.1: a collapsible space at the beginning of a line is removed, and a forced
                // break begins one. Kept, an override scope carried it into the line (bidi-004a).
                previousEndsInSpace = item.Kind == InlineItemKind.LineBreak;
                result?.Add(item);
                continue;
            }
            if (item.Node?.GetWhiteSpace() is WhiteSpace.Pre or WhiteSpace.PreWrap)
            {
                // Preserved spaces neither collapse nor let a later space collapse into them.
                previousEndsInSpace = false;
                result?.Add(item);
                continue;
            }
            System.Text.StringBuilder? kept = null;
            for (var k = 0; k < text.Length; k++)
            {
                var c = text[k];
                if (IsCssSpace(c) && previousEndsInSpace)
                {
                    kept ??= new System.Text.StringBuilder(text, 0, k, text.Length);
                    continue;
                }
                kept?.Append(c);
                if (!Bidi.IsEmbeddingControl(c)) previousEndsInSpace = IsCssSpace(c);
            }
            if (kept is null)
            {
                result?.Add(item);
                continue;
            }
            result ??= items.Take(i).ToList();
            var collapsed = kept.ToString();
            // An item that was only spaces leaves the previous item's trailing space as the
            // one that survives.
            if (collapsed.Length == 0) continue;
            var clean = Bidi.WithoutExplicitFormatting(collapsed);
            var width = clean.Length == 0 ? 0f : MeasureSlice(item, clean);
            result.Add(item with { Text = collapsed, Width = width, ContentW = width });
        }
        return result ?? items;
    }

    /// <summary>§16.6.1: the collapsible whitespace ending the run is removed at the line's
    /// end. The paragraph-level reorder treats the composed run as one line, so trimming it
    /// before the L2 passes keeps a space that a bidi override scope would otherwise carry
    /// into the middle of the visual line. Returns the input list when nothing is trimmed.</summary>
    private static List<InlineItem> TrimRunEndSpace(List<InlineItem> items)
    {
        for (var i = items.Count - 1; i >= 0; i--)
        {
            var item = items[i];
            if (item.Kind is InlineItemKind.InlineEdge or InlineItemKind.OutOfFlow or InlineItemKind.Float)
                continue;
            if (item.Kind != InlineItemKind.Text || item.Text is not { Length: > 0 } text) break;
            if (item.Node.GetWhiteSpace() is WhiteSpace.Pre or WhiteSpace.PreWrap) break;
            var trimmed = text.TrimEndCss();
            if (trimmed.Length == text.Length) break;
            var copy = items.ToList();
            if (trimmed.Length == 0)
            {
                copy.RemoveAt(i);
                return copy;
            }
            var width = MeasureSlice(item, trimmed);
            copy[i] = item with { Text = trimmed, Width = width, ContentW = width };
            return copy;
        }
        return items;
    }

    /// <summary>
    /// Recursively extracts a flat list of InlineItems from inline nodes.
    /// </summary>
    private static void CollectInlineItems(
        IEnumerable<LayoutNode> nodes,
        List<InlineItem> items,
        float maxWidth,
        float viewportWidth, float viewportHeight, float containingBlockHeight = 0f)
    {
        foreach (var node in nodes)
        {
            var display = node.GetDisplay();
            if (display == DisplayType.None) continue;

            // Absolute/fixed are out of flow: they add nothing to the line, but a zero-sized
            // marker rides along so the line box position they would have occupied is recorded
            // as their static position (§10.3.7 / §10.6.4).
            var nodePos = node.GetPosition();
            if (nodePos == PositionType.Absolute || nodePos == PositionType.Fixed)
            {
                items.Add(new InlineItem(InlineItemKind.OutOfFlow, node, null, 0, 0,
                           default, default, default, 0, 0, 0));
                continue;
            }

            // §9.5: a floated element met INSIDE an inline subtree (a span wrapping a float) is
            // out of the line's flow just like a direct-child float — it rides as a marker item
            // and the line loop registers it as an active float at the current line box's top.
            // Without this the run collection fell through every branch (an empty floated span
            // has neither text nor children) and the float never laid out or painted
            // (float-nowrap-3's nested .float span vanished).
            if (node.GetFloat() != FloatType.None)
            {
                items.Add(new InlineItem(InlineItemKind.Float, node, null, 0, 0,
                           default, default, default, 0, 0, 0));
                continue;
            }

            // <br> → forced line break item
            if (node.TagName == "BR")
            {
                // §15.2: 'font-family' (and the other font longhands) INHERIT — the br element's
                // own style object resolves no family, and measuring its inline box in the UA
                // default put every break-ended line above the strut
                // (table-height-algorithm-004: ten 20px Ahem lines read 22px each, 220 against
                // the 200px reference). A br that declares its own font keeps it.
                var brSource = node.Style.GetProperty(AngleSharp.Css.PropertyNames.FontFamily) is null
                    ? node.Parent ?? node
                    : node;
                using var brFont = TextMeasure.CreateFont(brSource);
                // §10.8.1: the br's inline box contributes its LINE-HEIGHT, not the raw font
                // box — with a length line-height the break inflated every line it ends by
                // the leading. 'normal' stays the font's natural box, consistent with
                // GetLineHeight, so this only changes length/unitless values.
                var brH = node.GetLineHeight(node.GetFontSize());
                items.Add(new InlineItem(InlineItemKind.LineBreak, node, null, 0, brH,
                           default, default, default, 0, brH, TextMeasure.ComputeAscent(brFont, brH)));
                continue;
            }

            if (display == DisplayType.InlineTable)
            {
                // §17.2 / §9.2.2: an inline-table participates in the line box like inline-block,
                // laying out internally as a table shrink-wrapped to its content (clamped to the
                // available line width).
                var fontSize = node.GetFontSize();
                var margin = node.GetMargin(0, viewportHeight, fontSize);
                var padding = node.GetPadding(0, viewportHeight, fontSize);
                var border = node.GetBorderWidth();

                var avail = maxWidth > 0 ? maxWidth : viewportWidth;
                var availContent = Math.Max(0f, avail - margin.Left - margin.Right
                    - border.Left - border.Right - padding.Left - padding.Right);
                var w = Math.Max(0f, TableEngine.MeasureTableWidth(node, availContent, viewportWidth, viewportHeight, avail));

                var contentX2 = margin.Left + border.Left + padding.Left;
                var contentY2 = margin.Top + border.Top + padding.Top;
                var h = Math.Max(0f, TableEngine.LayoutTable(node, contentX2, contentY2, w, viewportWidth, viewportHeight));
                // An explicit height on the table acts as a minimum for the table box (§17.5.3).
                if (!node.IsAutoHeight())
                    h = Math.Max(h, node.GetHeight(viewportHeight, 0, viewportHeight));

                var totalW = margin.Left + border.Left + padding.Left + w + padding.Right + border.Right + margin.Right;
                var totalH = margin.Top + border.Top + padding.Top + h + padding.Bottom + border.Bottom + margin.Bottom;

                // §17.5.3: the baseline of an inline-table is the baseline of its first row. The
                // preliminary LayoutTable call above already positioned rows/cells in this item's
                // own (0,0)-anchored frame, so the offset it finds is directly usable as Ascent.
                // No baseline content (e.g. an empty table) falls back to the bottom margin edge.
                var tableAscent = TableEngine.GetFirstRowBaseline(node) ?? totalH;

                items.Add(new InlineItem(InlineItemKind.InlineTable, node, null, totalW, totalH,
                           margin, padding, border, w, h, tableAscent));
                continue;
            }

            if (display == DisplayType.InlineFlex)
            {
                // §5: inline-flex acts as inline-block in the parent, uses flex layout internally.
                var fontSize = node.GetFontSize();
                var margin = node.GetMargin(0, viewportHeight, fontSize);
                var padding = node.GetPadding(0, viewportHeight, fontSize);
                var border = node.GetBorderWidth();
                var explicitW = node.IsAutoWidth() ? 0f : node.GetWidth(maxWidth);
                var explicitH = node.GetHeight(viewportHeight);

                // Form controls are replaced elements even when an author styles them
                // as inline-flex. They have no flex children, so measuring only their
                // children collapses their label to zero width.
                var intrinsicW = FormLayout.IntrinsicWidth(node);
                var w = explicitW > 0
                    ? explicitW
                    : intrinsicW ?? FlexEngine.MeasureMaxContentMain(node, 0, 0, viewportWidth, viewportHeight);
                var horizontalEdges = padding.Left + padding.Right + border.Left + border.Right;
                var isBorderBox = node.Style.GetPropertyValueSafe("box-sizing") == "border-box";
                if (isBorderBox && explicitW > 0) w = Math.Max(0, w - horizontalEdges);
                var minW = node.GetMinWidth(maxWidth, fontSize);
                var maxW = node.GetMaxWidth(maxWidth, fontSize);
                if (isBorderBox)
                {
                    minW = Math.Max(0, minW - horizontalEdges);
                    if (!float.IsPositiveInfinity(maxW)) maxW = Math.Max(0, maxW - horizontalEdges);
                }
                w = Math.Max(minW, Math.Min(maxW, w));

                // Intrinsic height: lay out children to compute
                var contentX2 = margin.Left + border.Left + padding.Left;
                var contentY2 = margin.Top + border.Top + padding.Top;
                var h = explicitH > 0
                    ? explicitH
                    : FlexEngine.LayoutFlex(node, contentX2, contentY2, w, 0, viewportWidth, viewportHeight);
                h = Math.Max(h, 0);

                var totalW = margin.Left + border.Left + padding.Left + w + padding.Right + border.Right + margin.Right;
                var totalH = margin.Top + border.Top + padding.Top + h + padding.Bottom + border.Bottom + margin.Bottom;

                items.Add(new InlineItem(InlineItemKind.InlineFlex, node, null, totalW, totalH,
                           margin, padding, border, w, h, totalH));
                continue;
            }

            // §10.3.10 / §10.6.2: an inline-block REPLACED element is sized exactly like an
            // inline replaced one — 'display: inline-block' on an <img> sent it down the
            // non-replaced path, which knows no intrinsic height (a 15x15 image laid out 0px
            // tall, inline-block-replaced-height-001).
            if (display == DisplayType.InlineBlock && !IsReplacedImage(node))
            {
                var fontSize = node.GetFontSize();
                var margin = node.GetMargin(0, viewportHeight, fontSize);
                // §10.3.9: a computed 'auto' for 'margin-left' or 'margin-right' of an
                // inline-block becomes a used value of 0 (the length reader resolved it against
                // a zero basis, pulling the box 50px left of its line, inline-block-non-replaced-width-002).
                if (node.IsAutoMarginLeft()) margin.Left = 0f;
                if (node.IsAutoMarginRight()) margin.Right = 0f;
                var padding = node.GetPadding(0, viewportHeight, fontSize);
                var border = node.GetBorderWidth();
                var explicitW = node.IsAutoWidth() ? 0f : node.GetWidth(maxWidth);
                // 'height: 0' is a used height like any other — testing explicitH > 0 handed a
                // zero-height inline-block the 20px form-control fallback and lowered every box
                // baseline-aligned against it by 20px (border-top-width-006: 'height: 0' with a
                // 96px top border). Auto is the only "no explicit height".
                var hasExplicitH = !node.IsAutoHeight();
                // §10.5: a percentage height resolves against the containing block's height when
                // that is known (a 100% child of a max-height-clamped inline-block is the clamped
                // height, max-height-applies-to-017); otherwise the viewport stands in, as before.
                var explicitH = hasExplicitH
                    ? node.GetHeight(containingBlockHeight > 0f ? containingBlockHeight : viewportHeight) : 0f;

                node.Attributes.TryGetValue("type", out var iType);
                var inputType = iType?.ToLowerInvariant() ?? "text";
                var isCheckbox = node.TagName == "INPUT" && inputType == "checkbox";
                var isRadio = node.TagName == "INPUT" && inputType == "radio";
                var isRange = node.TagName == "INPUT" && inputType == "range";
                float defaultW, defaultH;
                // Form controls are sized (and baseline-aligned) as replaced boxes; everything else
                // is a real inline-block whose baseline comes from its own content.
                bool isFormControl = true;
                if (isCheckbox) { defaultW = FormLayout.CheckboxSize; defaultH = FormLayout.CheckboxSize; }
                else if (isRadio) { defaultW = FormLayout.RadioSize; defaultH = FormLayout.RadioSize; }
                else if (isRange) { defaultW = FormLayout.RangeWidth; defaultH = FormLayout.RangeHeight; }
                else if (node.TagName == "BUTTON") { defaultW = 0f; defaultH = FormLayout.TextInputHeight; }
                else if (node.TagName == "INPUT")
                {
                    // Every remaining input type (text, password, number, search, file, date,
                    // submit/reset/button/image, …) is a replaced control: IntrinsicWidth knows
                    // each type's width, and the shared control height keeps an auto-height
                    // input a visible, hittable box instead of a zero-tall sliver.
                    defaultW = FormLayout.IntrinsicWidth(node) ?? FormLayout.TextInputWidth;
                    defaultH = FormLayout.TextInputHeight;
                }
                else if (node.TagName == "TEXTAREA") (defaultW, defaultH) = FormLayout.TextareaSize(node);
                else if (node.TagName == "SELECT") { defaultW = FormLayout.SelectWidth; defaultH = FormLayout.SelectHeight; }
                else if (node.TagName == "PROGRESS") { defaultW = FormLayout.ProgressWidth; defaultH = FormLayout.ProgressHeight; }
                else if (node.TagName == "METER") { defaultW = FormLayout.MeterWidth; defaultH = FormLayout.MeterHeight; }
                else
                {
                    // §10.3.9: shrink-to-fit's available width is the containing block's width
                    // minus the box's own margins, borders and padding. Passing the whole line
                    // width let an inline-block of wrapping text grow until its border box
                    // overflowed the line by those edges (inline-block-002 at a 450px window).
                    var availableW = maxWidth - margin.Left - margin.Right - border.Left - border.Right
                                     - padding.Left - padding.Right;
                    defaultW = IntrinsicSizer.ShrinkToFit(node, Math.Max(availableW, 0f), viewportHeight);
                    // An empty auto-height inline-block is 0 tall (§10.6.6); content measures below.
                    defaultH = 0f;
                    isFormControl = false;
                }

                // §10.3.9: only 'auto' shrinks to fit; 'width: 0' is a used width like any other. (A
                // percentage of a width not known yet still measures as 'auto'.)
                var zeroW = explicitW == 0f && !isFormControl && !node.IsAutoWidth() &&
                            (maxWidth > 0f || RawStyle(node, "width")?.Trim().EndsWith('%') != true);
                var w = explicitW > 0 || zeroW ? explicitW : node.TagName == "INPUT"
                    ? FormLayout.IntrinsicWidth(node) ?? defaultW : defaultW;
                w = Math.Max(node.GetMinWidth(maxWidth, fontSize),
                    Math.Min(w, node.GetMaxWidth(maxWidth, fontSize)));
                var h = hasExplicitH && (explicitH > 0 || !isFormControl) ? explicitH : defaultH;

                if (node.TagName == "BUTTON" && w <= 0 && FormLayout.IntrinsicSize(node) is { } button)
                {
                    w = button.Width;
                    if (!hasExplicitH) h = button.Height;
                }

                // A content-bearing inline-block's height is its laid-out content height at its
                // used width (§10.6.6) — the form-control fallback above is for controls. The
                // pre-measure mirrors the flex-item path; the placement case re-lays the subtree
                // at its resolved position, so boxes written here are provisional. The inner
                // layout is what makes an inline-block child's vertical margins count toward the
                // line box: its own line encloses the child's margin box (§10.8.1,
                // margin-collapse-015). LEAVES qualify too: their text lives in DisplayText with
                // no children, and the form-control fallback height (20px) ignored the inherited
                // line-height — a 32px/4 span must be 128px tall, not one default line
                // (absolute-non-replaced-width-017).
                if (!isFormControl && !hasExplicitH &&
                    (node.Children.Count > 0 || !string.IsNullOrEmpty(node.DisplayText)))
                {
                    // LayoutBlock fills the width it is given less the box's own margins, borders
                    // and padding (§10.3.3), so it takes the MARGIN-box width: handing it the used
                    // content width took a 1em border off a second time, and the 80px content
                    // of 'X<div 2em></div><span>X</span>' wrapped at 40px into three lines
                    // (84px where one 44px line belongs, vertical-align-122).
                    var marginBoxW = margin.Left + border.Left + padding.Left + Math.Max(w, 0f)
                                     + padding.Right + border.Right + margin.Right;
                    var marginBoxH = MeasureBlockHeight(node, marginBoxW, viewportWidth, viewportHeight);
                    h = Math.Max(0f, marginBoxH - margin.Top - margin.Bottom
                                     - border.Top - border.Bottom - padding.Top - padding.Bottom);
                }

                // §10.7: the used height clamps to 'max-height', then 'min-height' — an
                // inline-block with 'height: 3in; max-height: 1in' is 1in tall
                // (max-height-applies-to-012). A percentage resolves against the containing
                // block's height, which for an inline-level box is not known here: it computes
                // to 'none' (max) or 0 (min), as for an auto-height containing block.
                if (!isFormControl) h = ClampContentHeight(node, h, containingBlockHeight, border, padding, fontSize);

                var totalW = margin.Left + border.Left + padding.Left + w + padding.Right + border.Right + margin.Right;
                var totalH = margin.Top + border.Top + padding.Top + h + padding.Bottom + border.Bottom + margin.Bottom;

                // CSS 2.1 §10.8.1: the baseline of an inline-block is the baseline of its LAST
                // in-flow line box — NOT its bottom margin edge. The bottom edge is only correct
                // when the box has no in-flow line boxes or its 'overflow' computes to something
                // other than 'visible' (and for replaced boxes, handled elsewhere). Without this a
                // text-bearing inline-block rides above the surrounding text's baseline by roughly
                // its leading. Only the leaf case (the box's content is its own text, e.g. a
                // generated-content ::after) is resolved here: a box with element children has not
                // had them laid out at this point, so it keeps the bottom-edge fallback.
                var ascent = totalH;
                if (FormLayout.IsButton(node))
                    ascent = margin.Top + border.Top + padding.Top + FormLayout.ButtonBaseline(node, h);
                if (!isFormControl
                    && node.GetOverflow() == OverflowType.Visible)
                {
                    // §10.8.1: a box with in-flow line boxes bases on its LAST line's baseline.
                    // The pre-measure above (MeasureBlockHeight) lays the children out
                    // provisionally at this box's used width, so the baseline is READ from the
                    // laid-out subtree. The bottom-edge fallback reserved the whole
                    // below-baseline part as ascent, growing every row holding such a box by
                    // ~10px (the text-transform-bicameral family's 42.45px rows against the
                    // reference's 32); a box-font metric guess mis-measures boxes whose first
                    // line holds a taller inline item. Boxes without a readable baseline keep
                    // the fallback.
                    if (node.Children.Count == 0
                        && !string.IsNullOrEmpty(node.DisplayText))
                    {
                        // §10.8.1: the LAST in-flow line box's baseline, here too — the leaf's
                        // own text wraps at the box's used width, and a multi-line leaf bases
                        // on its last line (vertical-align-baseline-003's 5em box wrapping six
                        // "Filler Text" runs rode one top line above the arrows' baseline).
                        // The line count comes from the wrap itself: an explicit-height box's
                        // ContentBox.Bottom is the BOX's height, not its content's, so reading
                        // it put inline-block-baseline-016's zero-height text 200px down.
                        using var ibFont = TextMeasure.CreateFont(node);
                        var lh = node.GetLineHeight(fontSize);
                        var leafLines = TextMeasure.WrapText(node.RenderedText(), Math.Max(w, 0f), ibFont,
                            node.GetWhiteSpace(), lh, node: node);
                        ascent = margin.Top + border.Top + padding.Top
                                 + Math.Max(leafLines.Count - 1, 0) * Math.Max(lh, 0f)
                                 + TextMeasure.ComputeAscent(ibFont, lh);
                    }
                    else if (node.Children.All(c => c.TagName == "#text" || c.GetDisplay() == DisplayType.Inline)
                             && FindLastBaselineY(node) is { } baselineY)
                    {
                        // §10.8.1: the LAST in-flow line box's baseline, as with the block-children
                        // branch — the first line's read aligned a multi-line inline-block on its
                        // top line (vertical-align-baseline-003's 5em box wrapping six "Filler
                        // Text" runs rode above the arrows' baseline). An explicit height skipped
                        // the pre-measure, so lay the subtree out provisionally first or the
                        // boxes read here are stale.
                        if (hasExplicitH) MeasureBlockHeight(node, Math.Max(w, 0f), viewportWidth, viewportHeight);
                        if (FindLastBaselineY(node) is { } freshBaselineY)
                        {
                            // §16.6.1 / §9.4.2: white space that collapses away generates no box,
                            // so its node keeps a stale (unplaced) box top. Only children that
                            // were laid out set the content top: the newline and indent around
                            // `<canvas/>` put the top at 0 and lowered the box's baseline by its
                            // 20px border (vertical-align-122's middle/bottom wrappers).
                            var firstTop = node.Children
                                // A BR leaves no box: its place would read as the page's top.
                                .Where(static c => c.TagName != "BR" && !(c.TagName == "#text" && c.DisplayText.IsCssWhiteSpaceOnly()))
                                .Select(c => c.Box.BorderBox.Top).DefaultIfEmpty(freshBaselineY).Min();
                            ascent = margin.Top + border.Top + padding.Top + (freshBaselineY - firstTop);
                        }
                    }
                    // A box holding BLOCK children bases on its LAST line box too: the provisional
                    // measure put this box's margin box at y = 0, so the last line's baseline in that
                    // layout is the ascent. The bottom-edge fallback lowered a 'x' / 'bcd' block pair's
                    // second line below its neighbours' baseline (inline-block-valign-001).
                    else if (node.Children.Count > 0)
                    {
                        // An explicit height skipped the measure above: lay the subtree out
                        // provisionally first, or the boxes read here are stale.
                        if (hasExplicitH) MeasureBlockHeight(node, Math.Max(w, 0f), viewportWidth, viewportHeight);
                        if (FindLastBaselineY(node) is { } lastBaselineY) ascent = lastBaselineY;
                    }
                }

                items.Add(new InlineItem(InlineItemKind.InlineBlock, node, null, totalW, totalH,
                           margin, padding, border, w, h, ascent));
            }
            else if (IsReplacedImage(node))
            {
                // §10.3.2 / §10.6.2: a CSS 'width'/'height' on a replaced element overrides its
                // intrinsic size, and one specified dimension derives the other from the intrinsic
                // ratio. The inline path used to read the intrinsic size alone, so `width: 100%`
                // (or the HTML width="100%" hint) left the image at its natural pixel width.
                var (w, h) = InlineReplacedSize(node, maxWidth, viewportHeight);
                // §8.4: an inline REPLACED box's margins, borders and padding all take part in
                // layout horizontally *and* vertically — unlike a non-replaced inline box, whose
                // vertical edges do not affect line height. Reserving only the content size here
                // meant `img { padding-right: 20px }` advanced the line by nothing at all.
                var imgFontSize = node.GetFontSize();
                var imgMargin = node.GetMargin(maxWidth, viewportHeight, imgFontSize);
                // §10.3.2 / §10.6.2: on an INLINE replaced box every 'auto' margin has a used
                // value of 0. GetMargin's 'auto' means "centre in the containing block", which is
                // the block-level rule — applying it here pushed the image into mid-air.
                if (node.IsAutoMarginTop()) imgMargin.Top = 0f;
                if (node.IsAutoMarginBottom()) imgMargin.Bottom = 0f;
                if (node.IsAutoMarginLeft()) imgMargin.Left = 0f;
                if (node.IsAutoMarginRight()) imgMargin.Right = 0f;
                var imgPadding = node.GetPadding(maxWidth, viewportHeight, imgFontSize);
                var imgBorder = node.GetBorderWidth();
                var imgW = imgMargin.Left + imgBorder.Left + imgPadding.Left + w
                         + imgPadding.Right + imgBorder.Right + imgMargin.Right;
                var imgH = imgMargin.Top + imgBorder.Top + imgPadding.Top + h
                         + imgPadding.Bottom + imgBorder.Bottom + imgMargin.Bottom;
                // Replaced elements have no baseline of their own — CSS 2.1 §10.8's fallback rule
                // aligns their bottom margin edge with the line's baseline (Ascent = full height).
                items.Add(new InlineItem(InlineItemKind.Image, node, null, imgW, imgH,
                           imgMargin, imgPadding, imgBorder, w, h, imgH));
            }
            else if (node.TagName == "WBR")
            {
                // HTML: <wbr> represents a line break opportunity and nothing else.
                items.Add(EdgeItem(node, 0f));
            }
            else if (!string.IsNullOrEmpty(node.DisplayText) && !node.Children.Any())
            {
                using var font = TextMeasure.CreateFont(node);
                var lh = node.GetLineHeight(node.GetFontSize());
                // 'letter-spacing' / 'word-spacing' widen the text the painter draws, so they have
                // to widen the box layout reserves for it too — measuring without them put every
                // following inline box in the wrong place.
                var (ls, wsp) = TextMeasure.SpacingOf(node);

                // §16.6: under pre / pre-wrap / pre-line a newline is a FORCED line break. An
                // inline run measured the whole string as one unbroken item, so a preformatted
                // <span> holding two lines drew them on top of each other.
                var ws = node.GetWhiteSpace();
                // RenderedText already returns the VISUAL string (text-transform plus the
                // §16.2/UAX #9 subset reversal), so measuring it keeps width and fragments
                // in agreement with what painting draws.
                var rendered = node.RenderedText();
                // §16.6.1: collapsible spaces are removed only at line start/end or after another
                // collapsible space — not at inline element boundaries. The parser trims leaf
                // text as if it stood alone; restore those boundary spaces for inline elements so
                // the first space stays in its own inline box (keeping its background) and the
                // line loop collapses consecutive or line-edge spaces across siblings.
                if (display == DisplayType.Inline && !node.TagName.StartsWith('#') &&
                    ws is not (WhiteSpace.Pre or WhiteSpace.PreWrap))
                {
                    if (node.TrimmedLeadingSpace && (rendered.Length == 0 || !IsCssSpace(rendered[0])))
                        rendered = " " + rendered;
                    if (node.TrimmedTrailingSpace && (rendered.Length == 0 || !IsCssSpace(rendered[^1])))
                        rendered += " ";
                }
                var segments = ws is WhiteSpace.Pre or WhiteSpace.PreWrap or WhiteSpace.PreLine
                               && rendered.Contains('\n')
                    ? rendered.Split('\n')
                    : [rendered];

                var (leading, trailing) = InlineBoxEdges(node, maxWidth, viewportHeight);
                if (leading != 0f) items.Add(EdgeItem(node, leading, trailing: false));
                for (var si = 0; si < segments.Length; si++)
                {
                    if (si > 0)
                        items.Add(new InlineItem(InlineItemKind.LineBreak, node, null, 0, lh,
                                   default, default, default, 0, lh, TextMeasure.ComputeAscent(font, lh)));
                    var (w, h, ascent) = TextMeasure.MeasureSingleLine(segments[si], font, lh, ls, wsp, node);
                    items.Add(new InlineItem(InlineItemKind.Text, node, segments[si], w, h,
                               default, default, default, w, h, ascent));
                }
                if (trailing != 0f) items.Add(EdgeItem(node, trailing, trailing: true));
            }
            else if (display == DisplayType.Inline && IsEmptyNonReplacedInline(node) &&
                     (node.Children.Count == 0 || node.Children.All(RendersNothingInline) ||
                      (HasNonZeroInlineEdge(node) && node.Children.All(HasNoInFlowInlineContent))))
            {
                // §10.8/§9.4.2: an EMPTY inline element is still an inline box — its horizontal
                // edges are laid out, its line-height enters the line box (an empty
                // 'line-height: 5' span makes the line 5em tall, empty-inline-003) and its
                // background and borders paint around its zero-width content area
                // (empty-inline-002). It emitted nothing at all.
                var (leading, trailing) = InlineBoxEdges(node, maxWidth, viewportHeight);
                // §9.4.2: a side whose margin, padding or border is non-zero keeps the line even
                // when its parts cancel to no width (margin-right-114's 200px border under a
                // -200px margin): its zero-width edge item is line content and folds the side.
                var (leftSide, rightSide) = NonZeroInlineEdgeSides(node);
                if (leading != 0f || leftSide) items.Add(EdgeItem(node, leading, trailing: false));
                using var strutFont = TextMeasure.CreateFont(node);
                var strutLh = node.GetLineHeight(node.GetFontSize());
                items.Add(new InlineItem(InlineItemKind.Strut, node, null, 0f, strutLh,
                           default, default, default, 0f, strutLh, TextMeasure.ComputeAscent(strutFont, strutLh)));
                // Its whitespace still collapses with its neighbours like any other (§16.6.1).
                if (node.Children.Count > 0)
                    CollectInlineItems(node.Children, items, maxWidth, viewportWidth, viewportHeight, containingBlockHeight);
                else if (HoldsOnlyCollapsibleSpace(node))
                {
                    // §16.6.1: '<span> </span>' holds one collapsible space. The parser trims a
                    // leaf's text as if it stood at a line edge, which left this box empty; its
                    // space is removed only at a line edge or after another collapsible space,
                    // and when it comes FIRST it is the one that survives — inside this box,
                    // with its background (white-space-normal-007: the lime space of a green
                    // span, not the red outer span's later one).
                    var (spaceLs, spaceWs) = TextMeasure.SpacingOf(node);
                    var (sw, sh, sa) = TextMeasure.MeasureSingleLine(" ", strutFont, strutLh, spaceLs, spaceWs, node);
                    items.Add(new InlineItem(InlineItemKind.Text, node, " ", sw, sh,
                               default, default, default, sw, sh, sa));
                }
                if (trailing != 0f || rightSide) items.Add(EdgeItem(node, trailing, trailing: true));
            }
            else if (node.Children.Count > 0)
            {
                var (leading, trailing) = InlineBoxEdges(node, maxWidth, viewportHeight);
                // §8.6 (bidi box model): when a 'direction: rtl' inline box is SPLIT across
                // lines, its fragments join on the sides MIRRORED from LTR (rtl-span-only):
                // the box's trailing decorations render at the FIRST line's end and the leading
                // ones at the LAST line's start, with the join sides empty. An UNSPLIT box
                // keeps its physical sides — side margins are unaffected by directionality on
                // one line (the bidi-box-model margins/padding families assert exactly that).
                var isRtlBox = node.GetDirection() == "rtl";
                if (!isRtlBox && leading != 0f) items.Add(EdgeItem(node, leading, trailing: false));
                var subtreeStart = items.Count;
                // §16.2/UAX #9: inside a reversed scope every level's child sequence reverses (the
                // scope's character stream reverses as a whole), while the box's own edge items
                // stay at its physical boundaries. Only an EDGE-BEARING scope keeps this legacy
                // whole-stream reversal: §8.6's physical-side reservation keys on it. An
                // edge-less scope routes to the paragraph-level pass, which reproduces the same
                // reversal from the UBA levels.
                var children = node.BidiReversesContentForLayout() ? node.Children.AsEnumerable().Reverse() : node.Children;
                CollectInlineItems(children, items, maxWidth, viewportWidth, viewportHeight, containingBlockHeight);
                if (!isRtlBox && trailing != 0f) items.Add(EdgeItem(node, trailing, trailing: true));
                if (isRtlBox && (leading != 0f || trailing != 0f))
                {
                    var subtreeEnd = items.Count;
                    var firstBreak = items.FindIndex(subtreeStart, subtreeEnd - subtreeStart,
                        static i => i.Kind == InlineItemKind.LineBreak);
                    if (firstBreak < 0)
                    {
                        // Unsplit: physical sides.
                        if (leading != 0f) items.Insert(subtreeStart, EdgeItem(node, leading, trailing: false));
                        if (trailing != 0f) items.Add(EdgeItem(node, trailing, trailing: true));
                    }
                    else
                    {
                        var lastBreak = items.FindLastIndex(subtreeEnd - 1, subtreeEnd - subtreeStart,
                            static i => i.Kind == InlineItemKind.LineBreak);
                        // Trailing decorations just before the first line's break...
                        if (trailing != 0f) items.Insert(firstBreak, EdgeItem(node, trailing, trailing: true));
                        // ...and leading decorations just after the last line's break (shifted
                        // one further by the insert above).
                        if (leading != 0f)
                            items.Insert(lastBreak + 1 + (trailing != 0f ? 1 : 0), EdgeItem(node, leading, trailing: false));
                    }
                }
            }
        }
    }

    /// <summary>
    /// Finds the baseline of the first in-flow line box under <paramref name="node"/>, as an
    /// absolute Y in whatever coordinate space <c>node</c>'s subtree was just laid out in (the
    /// caller subtracts its own reference point). Used for §17.5.3 ("the baseline of an
    /// inline-table is the baseline of the first row"), so this only looks at the FIRST
    /// baseline-contributing descendant in document order — display:none and out-of-flow nodes
    /// are skipped, but visibility:hidden ones still occupy space and so still count (visibility
    /// doesn't affect layout). Returns null if the subtree has no baseline content at all (e.g.
    /// empty cells), so callers can fall back to a bottom-edge alignment.
    /// </summary>
    internal static float? FindFirstBaselineY(LayoutNode node)
    {
        if (node.GetDisplay() == DisplayType.None) return null;
        var pos = node.GetPosition();
        if (pos == PositionType.Absolute || pos == PositionType.Fixed) return null;
        if (FormLayout.IsButton(node)) return node.Box.ContentBox.Top + FormLayout.ButtonBaseline(node, node.Box.ContentBox.Height);

        // A leaf with its own text (a bare-text element, or a synthesized #text node) got its own
        // Box set directly by ApplyInlineItem's Text case — its content-box top is the line top.
        if (!string.IsNullOrEmpty(node.DisplayText) && node.Children.Count == 0)
        {
            if (node.DisplayText.Trim().Length == 0) return null; // whitespace-only: no line box
            using var font = TextMeasure.CreateFont(node);
            var lh = node.GetLineHeight(node.GetFontSize());
            var (_, ascent) = TextMeasure.NormalLineMetrics(node.RenderedText(), font, lh, node);
            return node.Box.ContentBox.Top + ascent;
        }
        // Replaced elements have no baseline of their own — bottom margin edge (§10.8 fallback).
        if (IsReplacedImage(node))
            return node.Box.ContentBox.Bottom;

        foreach (var child in node.Children)
        {
            if (child.TagName == "#text" && string.IsNullOrWhiteSpace(child.DisplayText)) continue;
            // §17.4: a CAPTION sits in the table wrapper, outside the table box — it does not
            // set the table's baseline (§17.5.3; table-height-algorithm-031's nested table
            // aligned its sibling cell to the caption's text instead of its cell's).
            if (child.TagName == "CAPTION" || TableEngine.IsCaption(child)) continue;
            var y = FindFirstBaselineY(child);
            if (y.HasValue) return y;
        }
        return null;
    }

    /// <summary>The baseline of the LAST in-flow line box under <paramref name="node"/> (§10.8.1
    /// for inline-blocks), in the coordinate space its subtree was just laid out in; null when it
    /// has none. Floats and out-of-flow boxes do not count; visibility:hidden ones do.</summary>
    internal static float? FindLastBaselineY(LayoutNode node)
    {
        if (node.GetDisplay() == DisplayType.None) return null;
        var pos = node.GetPosition();
        if (pos == PositionType.Absolute || pos == PositionType.Fixed) return null;
        if (node.TagName != "#text" && node.GetFloat() != FloatType.None) return null;
        if (FormLayout.IsButton(node)) return node.Box.ContentBox.Top + FormLayout.ButtonBaseline(node, node.Box.ContentBox.Height);

        if (!string.IsNullOrEmpty(node.DisplayText) && node.Children.Count == 0)
        {
            if (node.DisplayText.Trim().Length == 0) return null;
            using var font = TextMeasure.CreateFont(node);
            var lh = node.GetLineHeight(node.GetFontSize());
            var (nh, ascent) = TextMeasure.NormalLineMetrics(node.RenderedText(), font, lh, node);
            if (node.InlineFragments is { Count: > 0 } fragments) return fragments[^1].Rect.Top + ascent;
            // A block's own wrapped text stacks its lines from the top: the last one ends the box.
            return node.GetDisplay() is DisplayType.Inline
                ? node.Box.ContentBox.Top + ascent
                : node.Box.ContentBox.Bottom - nh + ascent;
        }
        if (IsReplacedImage(node)) return node.Box.ContentBox.Bottom;

        for (var i = node.Children.Count - 1; i >= 0; i--)
        {
            var child = node.Children[i];
            if (child.TagName == "#text" && string.IsNullOrWhiteSpace(child.DisplayText)) continue;
            // A box whose 'overflow' is not 'visible' keeps its line boxes to itself and bases at
            // its bottom margin edge (§10.8.1) — inline-block or block alike, empty or not, as
            // browsers synthesize a scroll container's baseline (baseline-block-with-overflow-001
            // matches each block against an inline-block of the same shape).
            if (child.TagName != "#text" && child.GetOverflow() != OverflowType.Visible &&
                child.GetPosition() is not (PositionType.Absolute or PositionType.Fixed) &&
                child.GetDisplay() != DisplayType.None && child.GetFloat() == FloatType.None)
                return child.Box.MarginBox.Bottom;
            if (FindLastBaselineY(child) is { } y) return y;
        }
        return null;
    }

    private static void ApplyInlineItem(InlineItem item, float absX, float absY,
        float viewportWidth, float viewportHeight)
    {
        var node = item.Node;
        switch (item.Kind)
        {
            case InlineItemKind.InlineTable:
                {
                    var m = item.Margin;
                    var p = item.Padding;
                    var b = item.Border;
                    var contentX = absX + m.Left + b.Left + p.Left;
                    var contentY = absY + m.Top + b.Top + p.Top;
                    node.Box = new BoxDimensions
                    {
                        ContentBox = new SKRect(contentX, contentY,
                                                contentX + item.ContentW, contentY + item.ContentH),
                        Margin = m,
                        Padding = p,
                        Border = b,
                    };
                    // Re-run table layout at the resolved position so cells get their final boxes.
                    TableEngine.LayoutTable(node, contentX, contentY, item.ContentW, viewportWidth, viewportHeight);
                    break;
                }
            case InlineItemKind.InlineBlock:
                {
                    var m = item.Margin;
                    var p = item.Padding;
                    var b = item.Border;
                    var contentX = absX + m.Left + b.Left + p.Left;
                    var contentY = absY + m.Top + b.Top + p.Top;
                    node.Box = new BoxDimensions
                    {
                        ContentBox = new SKRect(contentX, contentY,
                                                contentX + item.ContentW, contentY + item.ContentH),
                        Margin = m,
                        Padding = p,
                        Border = b,
                    };
                    if (node.Children.Count > 0)
                        LayoutChildrenImpl(node.Children, contentX, contentY, item.ContentW,
                            viewportWidth, viewportHeight, item.ContentH, 0f, true,
                            new List<ActiveFloat>(), true, out _, out _, out _);
                    break;
                }
            case InlineItemKind.InlineFlex:
                {
                    var m = item.Margin;
                    var p = item.Padding;
                    var b = item.Border;
                    var contentX = absX + m.Left + b.Left + p.Left;
                    var contentY = absY + m.Top + b.Top + p.Top;
                    node.Box = new BoxDimensions
                    {
                        ContentBox = new SKRect(contentX, contentY,
                                                contentX + item.ContentW, contentY + item.ContentH),
                        Margin = m,
                        Padding = p,
                        Border = b,
                    };
                    // Re-invoke flex layout at the resolved position so children get correct boxes
                    FlexEngine.LayoutFlex(node, contentX, contentY, item.ContentW, item.ContentH, 0, 0);
                    break;
                }
            case InlineItemKind.OutOfFlow:
                {
                    // Records only — the box itself is laid out later by the positioned pass.
                    node.StaticX = absX;
                    node.StaticY = absY;
                    break;
                }
            case InlineItemKind.Strut:
                {
                    // An empty inline box: a zero-width content area of its own font about the
                    // baseline (§10.6.1), with its padding and border around it — what paints its
                    // background and borders.
                    // Geometry only: its background, padding and borders paint through the
                    // per-line wrapper fragments the strut folds (AccumulateWrapperFragment).
                    var (strutAscent, strutDescent) = ContentAreaMetrics(item.Look);
                    var strutBaseline = absY + item.Ascent;
                    if (node.Children.Count == 0)
                        node.Box = new BoxDimensions
                        {
                            ContentBox = new SKRect(absX, strutBaseline - strutAscent, absX, strutBaseline + strutDescent),
                        };
                    break;
                }
            case InlineItemKind.InlineEdge:
                // Pure advance. The inline box's own painted geometry comes from the fragments its
                // text children record, so writing a box here would overwrite it with a sliver.
                break;
            case InlineItemKind.Image:
                {
                    // The item spans the margin box; the node's own box starts inside the
                    // margin/border/padding edges so the bitmap lands on the content box and
                    // the decorations get a padding/border box to paint against.
                    var m = item.Margin;
                    var p = item.Padding;
                    var b = item.Border;
                    var contentX = absX + m.Left + b.Left + p.Left;
                    var contentY = absY + m.Top + b.Top + p.Top;
                    node.Box = new BoxDimensions
                    {
                        ContentBox = new SKRect(contentX, contentY,
                                                contentX + item.ContentW, contentY + item.ContentH),
                        Margin = m,
                        Padding = p,
                        Border = b,
                    };
                    break;
                }
            case InlineItemKind.Text:
            case InlineItemKind.LineBreak:
                {
                    // A re-measured item that wrapped paints one fragment per line, each
                    // anchored to its own band x (an indented span's background covers line 1
                    // from the margin edge, the rest from the band start — §8.3 first-fragment
                    // margins). The LineBreak case below stays as-is.
                    if (item.Kind == InlineItemKind.Text && item.WrappedLines is { Count: > 1 } wrapped)
                    {
                        var union = SKRect.Empty;
                        (node.InlineFragments ??= []).Clear();
                        var y = absY;
                        foreach (var (text, fx, fw, fh) in wrapped)
                        {
                            var fr = new SKRect(fx, y, fx + fw, y + fh);
                            (node.InlineFragments).Add((fr, text, 0f));
                            union = union.IsEmpty ? fr : SKRect.Union(union, fr);
                            y += fh;
                        }
                        node.Box = new BoxDimensions
                        {
                            ContentBox = union,
                            Padding = !HasOwnInlineEdges(node) ? default : node.GetPadding(0, 0, node.GetFontSize()),
                            Border = !HasOwnInlineEdges(node) ? default : node.GetBorderWidth(),
                        };
                        break;
                    }
                    var rect = new SKRect(absX, absY, absX + item.ContentW, absY + item.ContentH);
                    // Record every fragment, and let Box span them all: an inline box broken over
                    // two lines has one rect per line, and painting only the last one lost the
                    // background and borders of every line above it.
                    if (item.Kind == InlineItemKind.Text)
                    {
                        (node.InlineFragments ??= []).Add((rect, item.Text ?? "", item.WordGap));
                        if (item.FirstLine is { } look) (node.FirstLineLook, node.FirstLineFragments) = (look, node.InlineFragments.Count);
                        if (node.InlineFragments.Count > 1) rect = SKRect.Union(node.Box.ContentBox, rect);
                    }
                    // The line already reserved this box's horizontal padding and border (§8.4),
                    // so record them here too — the painter fills the PADDING box and draws the
                    // border around the border box, and without the edges both would stop short
                    // of the space the line gave the box. Anonymous boxes (#text) resolve their
                    // styles from the element that produced them, so taking edges there would
                    // apply the parent's a second time.
                    var noEdges = !HasOwnInlineEdges(node) || IsBrokenAroundInFlowBlock(node);
                    node.Box = new BoxDimensions
                    {
                        ContentBox = rect,
                        Padding = noEdges ? default : node.GetPadding(0, 0, node.GetFontSize()),
                        Border = noEdges ? default : node.GetBorderWidth(),
                    };
                    break;
                }
        }
    }

    // -------------------------------------------------------------------------
    // Inline item model
    // -------------------------------------------------------------------------

    /// <summary><see cref="OutOfFlow"/> is a zero-sized marker for an absolutely positioned box
    /// met inside an inline run: it occupies no space on the line but rides along with it, so the
    /// line position it lands on is the box's static position (§10.3.7 / §10.6.4).</summary>
    /// <summary><see cref="InlineEdge"/> is the leading or trailing margin+border+padding of a
    /// non-replaced inline box: it advances the line but has no height of its own (§8.4).</summary>
    private enum InlineItemKind { Text, Image, InlineBlock, InlineFlex, InlineTable, LineBreak, OutOfFlow, InlineEdge, Float, Strut }

    /// <summary><see cref="Ascent"/> is the distance from this item's own top (margin edge) down
    /// to the baseline it should align on (CSS 2.1 §10.8). Text uses the font's half-leading
    /// ascent; a replaced box (image) or one with no baseline of its own (inline-block,
    /// inline-flex) uses its full height, so 'baseline' alignment reduces to aligning its bottom
    /// margin edge with the line's baseline — the spec's fallback rule. inline-table uses the
    /// baseline of its first row (§17.5.3).
    /// <see cref="SpacesCollapsed"/> marks a text item the paragraph-level bidi pass emitted:
    /// its cross-boundary space collapse already ran on the LOGICAL order (§16.6.1 /
    /// css-text-3 phase I precede the bidi reordering), so the line loop must not collapse
    /// its leading space again against whatever visually precedes it.</summary>
    private record InlineItem(
        InlineItemKind Kind,
        LayoutNode Node,
        string? Text,
        float Width,
        float Height,
        EdgeSizes Margin,
        EdgeSizes Padding,
        EdgeSizes Border,
        float ContentW,
        float ContentH,
        float Ascent,
        bool TrailingEdge = false,
        IReadOnlyList<(string Text, float X, float Width, float Height)>? WrappedLines = null,
        bool SpacesCollapsed = false,
        IReadOnlyList<BidiRun>? BidiRuns = null,
        float WordGap = 0f,
        LayoutNode? FirstLine = null,
        string? RestText = null
    )
    {
        /// <summary>The node whose style the text has: its own, or on a ::first-line its stand-in.</summary>
        public LayoutNode Look => FirstLine ?? Node;
    }

    /// <summary>One homogeneous level run of a text item in the per-line bidi mode:
    /// <see cref="Start"/>/<see cref="Length"/> are char offsets into the item's CURRENT
    /// <see cref="InlineItem.Text"/> (the line loop's splits and trims re-slice them through
    /// <see cref="SliceRuns"/>), <see cref="Level"/> the resolved embedding level (UAX #9).</summary>
    private sealed record BidiRun(int Start, int Length, int Level);

    /// <summary>Slices an item's bidi level runs to a sub-range of its current text, keeping
    /// them aligned with the text they describe through the line loop's splits and trims.
    /// Returns the runs unchanged when the item carries none (not in the per-line bidi mode).</summary>
    private static IReadOnlyList<BidiRun>? SliceRuns(InlineItem item, int start, int length)
    {
        if (item.BidiRuns is not { Count: > 0 } runs) return item.BidiRuns;
        var end = start + length;
        List<BidiRun>? result = null;
        foreach (var r in runs)
        {
            var s = Math.Max(r.Start, start);
            var e = Math.Min(r.Start + r.Length, end);
            if (s >= e) continue;
            (result ??= []).Add(new BidiRun(s - start, e - s, r.Level));
        }
        return result;
    }
}
