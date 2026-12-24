using Lite.Extensions;
using Lite.Interaction;
using Lite.Layout;
using Lite.Models;
using Lite.Network;
using Lite.Rendering;
using SkiaSharp;

namespace Lite;

internal static partial class Drawer
{
    private static List<HitRegion> _hitRegions = [];
    /// <summary>In-flow atomic inline boxes (inline-block/table/flex) deferred by the current
    /// stacking-context root so they paint in Appendix-E step 5 (above in-flow block backgrounds).
    /// While non-null, <see cref="PaintNode"/> skips these during the block pass; the SC root paints
    /// them afterward. Saved/restored around each SC root's block pass so nesting is isolated.</summary>
    private static HashSet<LayoutNode>? _deferredInlines;
    /// <summary>Maps HitRegion index → select option index for dropdown options.</summary>
    internal static Dictionary<int, int> SelectOptionMap { get; } = [];
    /// <summary>Deferred dropdown to draw on top of everything.</summary>
    private static (LayoutNode node, SKRect rect, string selectedVal)? _pendingDropdown;
    /// <summary>Current viewport scroll Y — used for position:sticky calculations.</summary>
    private static float _viewportScrollY;
    /// <summary>Current viewport height — used for position:sticky calculations.</summary>
    private static float _viewportHeight;
    /// <summary>Current viewport width — used for fixed background-attachment positioning.</summary>
    private static float _viewportWidth;
    /// <summary>The accumulated SCROLLABLE-BOX scroll offsets of the paint context (the sum of
    /// every enclosing overflow:scroll element's scroll translate). A fixed background attaches
    /// to the VIEWPORT (§14.2.1) — its placement compensates this sum so scrolling an ancestor
    /// box does not drag the image (background-027's cat moved with the box's scroll).</summary>
    private static float _bgFixedScrollX;
    private static float _bgFixedScrollY;
    /// <summary>The canvas matrix of the viewport itself (device scale only, no scroll offset):
    /// a position:fixed box is laid out in viewport coordinates (§9.6.1), so it paints under
    /// this matrix wherever its stacking context reaches it (<see cref="PaintFixedItem"/>).</summary>
    private static SKMatrix _fixedBaseMatrix = SKMatrix.Identity;
    /// <summary>The BODY whose background propagated to the canvas (§14.2) — it paints no
    /// background of its own this frame. Null when the root painted its own background.</summary>
    private static LayoutNode? _propagatedBackgroundNode;

    /// <summary>Bitmap backing the pixel pointer returned by <see cref="Draw"/>; kept alive
    /// until the next Draw call so the Win32 blit never reads freed memory.</summary>
    private static SKBitmap? _lastBitmap;

    /// <summary>The device scale of the DrawToBitmap render in progress: nested iframes inherit
    /// it so every browsing context rasterizes at the same device resolution. Saved/restored
    /// around the recursive call like the other paint statics (see PaintIframe).</summary>
    private static float _renderScale = 1f;

    public static (IntPtr Pixels, List<HitRegion> HitRegions) Draw(int width, int height, LayoutNode root, Viewport viewport)
    {
        _lastBitmap?.Dispose();
        _lastBitmap = DrawToBitmap(width, height, root, viewport);
        return (_lastBitmap.GetPixels(), _hitRegions);
    }

    /// <summary>The DOM body in layout order. The table normalizers can wrap BODY in anonymous
    /// boxes (html display:table), so the propagation follows the DOM past layout wrappers —
    /// §14.2 propagates the first HTML BODY child of the root element, whatever holds it.</summary>
    private static LayoutNode? FindBody(LayoutNode root)
    {
        foreach (var child in root.Children)
        {
            if (child.TagName == "BODY") return child;
            if (child.TagName == "HEAD") continue;
            var found = FindBody(child);
            if (found is not null) return found;
        }
        return null;
    }

    /// <summary>Renders the page to a bitmap the caller owns. Used by the conformance
    /// harness for reftest pixel comparison. <paramref name="scale"/> is the device pixel
    /// ratio: the layout runs in CSS pixels at <paramref name="width"/>×<paramref name="height"/>
    /// and the bitmap rasterizes at scale× that size (a dpr option asks the harness for a
    /// device-scaled render; 1 is the live-window default).</summary>
    internal static SKBitmap DrawToBitmap(int width, int height, LayoutNode root, Viewport viewport, float scale = 1f, bool nested = false)
    {
        // Dynamic pseudo-class rules re-match once per frame: the DOM may have changed under
        // a cached match (a class toggled by script) even when the interaction state did not.
        Interaction.PseudoClassState.Invalidate();
        // Layout pass — compute node.Box for every node. A page that scrolls shows its bar in
        // a gutter the CONTENT does not occupy: the bar's width (height for the horizontal
        // bar) is taken out of the initial containing block (§10.1 — the ICB is the viewport
        // minus the classic bars, the same reservation an 'overflow: scroll' box's Scrollport
        // already makes for its own content). Whether the page scrolls is only known after a
        // layout, and reflowing narrower can change the page extent, so the decision settles
        // on the second pass: a page that still extends past the fold keeps the gutter; one
        // that now fits re-lays at the full window, which is the first pass's answer and
        // cannot oscillate.
        var layoutWidth = (float)width;
        var layoutHeight = (float)height;
        BoxEngine.Layout(root, layoutWidth, layoutHeight);
        if (!viewport.OverlayScrollbars && BoxEngine.ViewportOverflow(root) != OverflowType.Hidden)
        {
            var (pageRight0, pageBottom0) = BoxEngine.PageExtent(root);
            if (pageBottom0 > height || pageRight0 > width)
            {
                layoutWidth -= pageBottom0 > height ? BoxEngine.ScrollGutter : 0f;
                layoutHeight -= pageRight0 > width ? BoxEngine.ScrollGutter : 0f;
                BoxEngine.Layout(root, layoutWidth, layoutHeight);
            }
        }
        // Nested iframes inherit the device scale (read by PaintIframe during PaintNode);
        // every DrawToBitmap entry rewrites it, so no restore is needed on the way out.
        _renderScale = scale;

        var imageInfo = new SKImageInfo(Math.Max(1, (int)MathF.Ceiling(width * scale)),
            Math.Max(1, (int)MathF.Ceiling(height * scale)), SKColorType.Bgra8888, SKAlphaType.Premul);
        var bitmap = new SKBitmap(imageInfo);
        var canvas = new SKCanvas(bitmap);

        // Transparency is alpha 0 whatever the RGB: "transparent" computes to rgba(0, 0, 0, 0),
        // which never equalled SKColors.Transparent (#00FFFFFF) — so a transparent root never
        // propagated the body background and the canvas was cleared to nothing (background-root-*).
        // Propagate the root/body background to the viewport canvas (CSS 2.1 §14.2). When neither
        // sets a background the canvas is the UA default — white, as in browsers (not a grey wash).
        // When the root is fully transparent, the BODY's background — color AND image — becomes
        // the canvas background, positioned relative to the ROOT's padding box, and the body
        // paints no background of its own (its own box would place the image wrong).
        // §14.2: body background propagation applies only when the root element is an HTML 'HTML'
        // or XHTML 'html' element — not a generic XML root (background-20.xml).
        var body = root.TagName == "HTML" ? FindBody(root) ?? root : root;
        _propagatedBackgroundNode = null;
        var clearColor = root.GetBackgroundColor();
        if (clearColor.Alpha == 0 && !root.HasBackgroundImage())
        {
            clearColor = body.GetBackgroundColor();
            _propagatedBackgroundNode = body != root ? body : null;
        }
        // A nested page without a background of its own lets the page that holds it show through.
        if (clearColor.Alpha == 0) clearColor = nested ? SKColors.Transparent : SKColors.White;
        canvas.Clear(clearColor);
        // Device scale applies to every paint below — content, dropdown overlay, fixed nodes
        // and the scrollbar all rasterize at the scaled resolution (CSS coordinates unchanged).
        canvas.Scale(scale, scale);
        _fixedBaseMatrix = canvas.TotalMatrix;
        _hitRegions = [];
        _paintedFixed.Clear();
        // §18.1 with §14.2: the canvas beyond the root box belongs to the root element, so it
        // shows the root's cursor. Bottom-most and cursor-only (clicks there hit nothing, as
        // before), bounded to this frame's own canvas.
        _hitRegions.Add(CursorRegion(new SKRect(0, 0, Math.Max(width + viewport.ScrollX, root.Box.MarginBox.Right),
            Math.Max(height + viewport.ScrollY, root.Box.MarginBox.Bottom)), root) with { CursorOnly = true });
        SelectOptionMap.Clear();
        _pendingDropdown = null;
        _viewportScrollY = viewport.ScrollY;
        // The fixed-background positioning area is the LAYOUT viewport — the window less the
        // page bars' gutters (§14.2.1: the image sits at the viewport's bottom right, clear of
        // the bars — background-bg-pos-207's purple square painted 6px under the vertical bar).
        _viewportHeight = layoutHeight;
        _viewportWidth = layoutWidth;
        // A paint that throws mid-node (or any future early return) must not leak the previous
        // render's scrollable-box offsets into this one: the fixed-background placement would
        // land in mid-air (background-027-class cases render per test in a shared worker).
        _bgFixedScrollX = 0f;
        _bgFixedScrollY = 0f;

        canvas.Save();
        canvas.Translate(-viewport.ScrollX, -viewport.ScrollY);

        // The propagated background image paints at the root's padding box (its positioning area
        // is the canvas's origin), scrolling with the document, under all content.
        // §14.2: the canvas background "covers the entire canvas" — positioned against the root
        // box, painted (and repeated) over the whole page, not clipped to the root's box
        // (abspos-zero-width-001's 2000px image under a short root).
        var (canvasRight, canvasBottom) = BoxEngine.PageExtent(root);
        _canvasRoot = root;
        _canvasArea = new SKRect(MathF.Min(0f, root.Box.BorderBox.Left), MathF.Min(0f, root.Box.BorderBox.Top),
            MathF.Max(canvasRight, width + viewport.ScrollX), MathF.Max(canvasBottom, height + viewport.ScrollY));
        if (_propagatedBackgroundNode is { } bgNode)
        {
            if (bgNode.GetLinearGradient() is { } canvasGradient)
                DrawLinearGradient(canvas, root.Box, bgNode, canvasGradient, _canvasArea);
            DrawBackgroundImage(canvas, bgNode, root.Box, _canvasArea);
        }

        PaintNode(canvas, root, width);

        // Draw deferred dropdown overlay on top of all content (but within scroll context)
        if (_pendingDropdown is var (ddNode, ddRect, ddSelected))
            DrawDropdownOverlay(canvas, ddNode, ddRect, ddSelected);

        canvas.Restore();

        // The fixed boxes the root context did not reach paint after the tree, at the viewport.
        PaintFixedNodes(canvas, root, width);
        AddWrappedAnchorRegions(root);

        // §11.1.1: 'overflow: hidden' propagated to the viewport clips the canvas there — the
        // page offers no scrolling mechanism, so it has no scroll extent and draws no bar.
        // The page scrolls over everything it paints, absolutely positioned content included,
        // on both axes (BoxEngine.PageExtent).
        if (BoxEngine.ViewportOverflow(root) == OverflowType.Hidden)
        {
            viewport.ContentHeight = Math.Min(root.Box.MarginBox.Bottom, height);
            viewport.ContentWidth = Math.Min(root.Box.MarginBox.Right, width);
        }
        else
        {
            var (pageRight, pageBottom) = BoxEngine.PageExtent(root);
            viewport.ContentHeight = pageBottom;
            viewport.ContentWidth = pageRight;
        }
        DrawScrollbar(canvas, viewport, width, height);

        return bitmap;
    }

    /// <summary>Block children of an inline anchor can be hoisted into anonymous layout boxes.
    /// The anchor then has no box of its own, so use the rendered descendants as its hit area.</summary>
    private static void AddWrappedAnchorRegions(LayoutNode root)
    {
        var pending = new Stack<LayoutNode>();
        pending.Push(root);
        while (pending.TryPop(out var node))
        {
            if (node.Href is not null && node.Box.BorderBox.IsEmpty && node.GetDisplay() != DisplayType.None)
            {
                var descendants = new Stack<LayoutNode>();
                foreach (var child in node.Children) descendants.Push(child);
                while (descendants.TryPop(out var child))
                {
                    if (child.GetDisplay() == DisplayType.None) continue;
                    if (!child.Box.BorderBox.IsEmpty)
                        _hitRegions.Add(CursorRegion(child.Box.BorderBox, node, node.Href, node.NodeKey));
                    foreach (var grandchild in child.Children) descendants.Push(grandchild);
                }
            }
            foreach (var child in node.Children) pending.Push(child);
        }
    }

    // -------------------------------------------------------------------------
    // Scrollbar
    // -------------------------------------------------------------------------

    private static void DrawScrollbar(SKCanvas canvas, Viewport viewport, int width, int height)
    {
        if (viewport.HideScrollbars) return;
        const float barWidth = 6f;
        const float margin = 2f;
        using var paint = new SKPaint { Color = new SKColor(0, 0, 0, 80), IsAntialias = true };
        if (viewport.ContentHeight > viewport.ViewportHeight)
        {
            var ratio = viewport.ViewportHeight / viewport.ContentHeight;
            var trackH = viewport.ViewportHeight;
            var thumbH = Math.Max(trackH * ratio, 24f);
            var thumbTop = viewport.ScrollY / viewport.ContentHeight * trackH;
            var x = width - barWidth - margin;
            canvas.DrawRoundRect(x, thumbTop + margin, barWidth, thumbH - margin * 2, 3, 3, paint);
        }
        // §11.1.1: content overflowing the viewport sideways gets a horizontal scrolling
        // mechanism too (c5505-mrgn-002: "This page should have a horizontal scroll bar").
        if (viewport.ContentWidth > width + 0.5f)
        {
            var ratio = width / viewport.ContentWidth;
            var thumbW = Math.Max(width * ratio, 24f);
            var thumbLeft = viewport.ScrollX / viewport.ContentWidth * width;
            var y = height - barWidth - margin;
            canvas.DrawRoundRect(thumbLeft + margin, y, thumbW - margin * 2, barWidth, 3, 3, paint);
        }
    }

    /// <summary>Whether the box always shows its scrolling mechanism: 'overflow: scroll' on an
    /// element box (the root's and body's 'overflow' belongs to the viewport, §11.1.1).</summary>
    private static bool HasScrollMechanism(LayoutNode node) =>
        node.TagName is not ("HTML" or "BODY") && !node.TagName.StartsWith('#') &&
        node.GetOverflow() == OverflowType.Scroll && node.Box.PaddingBox.Width > 0 &&
        node.Box.PaddingBox.Height > 0 && OverflowAppliesTo(node);

    /// <summary>§11.1.1: the 'overflow' property applies to a block container. A table's row
    /// groups and rows (§17.4) are not block containers, so their declared 'overflow' is
    /// ignored; the table box takes its own 'overflow' (§11.1.1 erratum s.11.1.1b).</summary>
    private static bool OverflowAppliesTo(LayoutNode node) =>
        node.GetDisplay() is not (DisplayType.TableRowGroup or DisplayType.TableRow);

    /// <summary>The opaque trough a scroll box paints in each shown scrollbar's gutter.</summary>
    internal static readonly SKColor ScrollTrough = new(0xF0, 0xF0, 0xF0);

    private static void DrawElementScrollbar(SKCanvas canvas, LayoutNode node, ElementScrollState ss, bool always = false)
    {
        // Each shown bar (BoxEngine.ShownScrollbars: 'scroll' both, 'auto' an overflowing
        // axis's — a horizontal-only overflow grows no phantom vertical bar) owns its gutter
        // (§11.1.1: its space is taken out of the box's containing block, BoxEngine.ScrollGutter):
        // an opaque trough with a track, which the content (clipped to the scrollport) never
        // covers. The thumb marks an axis that can actually scroll, so a track without one is
        // an inactive scrollbar.
        var box = node.Box.PaddingBox;
        var barW = ElementScrollState.BarWidth;
        var barM = ElementScrollState.BarMargin;
        var (vertical, horizontal) = BoxEngine.ShownScrollbars(node);
        if (!vertical && !horizontal && !always) return;
        var gutter = BoxEngine.ScrollGutter;
        using (var trough = new SKPaint { Color = ScrollTrough, IsAntialias = false })
        {
            if (vertical)
                canvas.DrawRect(SKRect.Create(box.Right - gutter, box.Top, gutter, box.Height), trough);
            if (horizontal)
                canvas.DrawRect(SKRect.Create(box.Left, box.Bottom - gutter,
                    Math.Max(0f, box.Width - (vertical ? gutter : 0f)), gutter), trough);
        }
        using (var track = new SKPaint { Color = new SKColor(0, 0, 0, 28), IsAntialias = true })
        {
            if (vertical)
                canvas.DrawRoundRect(box.Right - barW - barM, box.Top + barM, barW, Math.Max(0f, box.Height - barW - barM * 3), 3, 3, track);
            if (horizontal)
                canvas.DrawRoundRect(box.Left + barM, box.Bottom - barW - barM, Math.Max(0f, box.Width - barW - barM * 3), barW, 3, 3, track);
        }
        using var paint = new SKPaint { Color = new SKColor(0, 0, 0, 80), IsAntialias = true };
        if (ss.NeedsScrollbar)
        {
            var thumbH = ss.ThumbHeight;
            var thumbTop = ss.ThumbTop(box.Top);
            canvas.DrawRoundRect(box.Right - barW - barM, thumbTop + barM, barW, thumbH - barM * 2, 3, 3, paint);
        }
        if (ss.NeedsHorizontalScrollbar)
        {
            var thumbW = ss.ContentWidth > 0
                ? Math.Max(20f, box.Width * (box.Width / ss.ContentWidth))
                : 0f;
            var trackW = Math.Max(0f, box.Width - thumbW);
            var thumbLeft = ss.MaxScrollX > 0 ? box.Left + trackW * (ss.ScrollX / ss.MaxScrollX) : box.Left;
            canvas.DrawRoundRect(thumbLeft, box.Bottom - barW - barM, Math.Max(thumbW - barM * 2, barW), barW, 3, 3, paint);
        }
    }

    // -------------------------------------------------------------------------
    // Paint tree
    // -------------------------------------------------------------------------

    /// <summary>Paints the position:fixed boxes the document root's stacking context did not
    /// paint itself (<see cref="PaintFixedItem"/>): the root when it is fixed
    /// (abspos-containing-block-initial-004b), and a fixed box inside another stacking context
    /// or inside another fixed box. Those paint after the whole tree, at the viewport: a nested
    /// context may sit under an overflow clip the fixed box escapes (§11.1.1, clipping-006),
    /// and a canvas clip cannot be lifted mid-paint.</summary>
    private static void PaintFixedNodes(SKCanvas canvas, LayoutNode root, int viewportWidth)
    {
        if (root.GetPosition() == PositionType.Fixed)
        {
            PaintNodeInner(canvas, root, viewportWidth);
            return;
        }
        var stack = new Stack<LayoutNode>();
        var visited = new HashSet<LayoutNode>(ReferenceEqualityComparer.Instance);
        for (int i = root.Children.Count - 1; i >= 0; i--)
            stack.Push(root.Children[i]);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (!visited.Add(node)) continue;
            // §9.2.4: 'display: none' generates no box for the element or its descendants, and
            // §9.7 applies 'position' only when 'display' is not 'none' — a fixed box there, or
            // under such an ancestor, paints nothing (display-none-002).
            if (node.GetDisplay() == DisplayType.None) continue;
            if (node.GetPosition() == PositionType.Fixed && !_paintedFixed.Contains(node))
                PaintFixedItem(canvas, node, viewportWidth);
            // §10.1: a fixed box is NOT the containing block of its own position:fixed
            // descendants (only a transform/filter/perspective would be) — they anchor to the
            // viewport like this one, so the walk keeps descending (clipping-006: a fixed child
            // of a fixed overflow box was laid out and then painted by nobody).
            for (int i = node.Children.Count - 1; i >= 0; i--)
                stack.Push(node.Children[i]);
        }
    }

    /// <summary>The fixed boxes painted so far this frame (<see cref="PaintFixedItem"/>).</summary>
    private static readonly HashSet<LayoutNode> _paintedFixed = new(ReferenceEqualityComparer.Instance);

    /// <summary>Paints a position:fixed box as a stacking item. The document root's stacking
    /// context paints the fixed boxes it holds in its own Appendix E order (step 8 tree order
    /// for 'z-index: auto', or the box's z-index layer; <see cref="CollectStackingItems"/>). A
    /// post-pass after the whole tree let a fixed box cover every later positioned box
    /// (left/right-offset-position-fixed-001: the red fixed square over the green absolute one
    /// that follows it in the same context).
    /// <para>The box is laid out in viewport coordinates (§9.6.1; its static position already
    /// carries the relative shifts of its ancestors), so it paints under the viewport's own
    /// matrix: no page or box scroll offset, no ancestor relative offset. §11.1.1: no
    /// ancestor's overflow clip applies, since its containing block is the viewport
    /// (clipping-007). §11.1.2: the 'clip: rect()' of an absolutely or fixed positioned
    /// ancestor does (clipping-010: a fixed child of a clipped fixed parent).</para></summary>
    private static void PaintFixedItem(SKCanvas canvas, LayoutNode item, int viewportWidth)
    {
        _paintedFixed.Add(item);
        canvas.Save();
        canvas.SetMatrix(_fixedBaseMatrix);
        for (var a = item.Parent; a is not null; a = a.Parent)
            if (a.GetPosition() is PositionType.Absolute or PositionType.Fixed
                && a.GetClipRect() is { } cr)
                canvas.ClipRect(cr);
        // PaintNodeInner, not PaintNode: PaintNode skips fixed boxes so no in-flow pass paints one.
        PaintNodeInner(canvas, item, viewportWidth);
        canvas.Restore();
    }

    private static void PaintNode(SKCanvas canvas, LayoutNode node, int viewportWidth)
    {
        var display = node.GetDisplay();
        if (display == DisplayType.None) return;

        // Deferred to Appendix-E step 5 by an ancestor stacking-context root — painted later, above
        // in-flow block backgrounds. (Skipped only during the block pass, when the set is active.)
        if (_deferredInlines != null && _deferredInlines.Contains(node)) return;

        // Skip fixed nodes in the normal tree pass — painted separately after scroll restore
        if (node.GetPosition() == PositionType.Fixed) return;

        // A block hoisted out of a link broken around it (§9.2.1.1) is still link content.
        if (node.TagName != "A" && SplitLink(node) is { } link)
            _hitRegions.Add(CursorRegion(node.Box.BorderBox, link, link.Href, link.NodeKey));

        // position:relative — translate by offset, paint normally, then restore
        var pos = node.GetPosition();
        if (pos == PositionType.Relative)
        {
            var (dx, dy) = BoxEngine.RelativeOffset(node);
            if (dx != 0f || dy != 0f)
            {
                var hitStart = _hitRegions.Count;
                canvas.Save();
                canvas.Translate(dx, dy);
                PaintNodeInner(canvas, node, viewportWidth);
                canvas.Restore();
                // PaintNodeInner adds hit regions in layout coordinates. Move every region
                // created by this subtree to its visible position, including nested links.
                for (var i = hitStart; i < _hitRegions.Count; i++)
                {
                    var region = _hitRegions[i];
                    var box = region.Bounds;
                    _hitRegions[i] = region with
                    {
                        Bounds = new SKRect(box.Left + dx, box.Top + dy, box.Right + dx, box.Bottom + dy)
                    };
                }
                return;
            }
        }

        // position:sticky — behaves like relative but its offset is clamped to the scrollport
        // of the nearest scrolling ancestor (the viewport when there is none).
        if (pos == PositionType.Sticky)
        {
            var fontSize = node.GetFontSize();
            var stickyTop = node.GetOffsetTop(node.Box.ContentBox.Height, fontSize);
            if (!float.IsNaN(stickyTop))
            {
                // Node's layout position in content coordinates.
                var nodeY = node.Box.MarginBox.Top;
                // The scrollport's top and the ancestor content's scroll offset, both in layout
                // coordinates: page scroll cancels between them, while a nested scroll box
                // (the fieldset in sticky-content.html) is what the sticky offset is relative to.
                var (scrollY, scrollportTop) = StickyScrollOrigin(node);
                var targetY = scrollportTop + scrollY + stickyTop;
                var dy = 0f;
                if (nodeY < targetY)
                {
                    // Node has scrolled above its sticky threshold — push it down
                    dy = targetY - nodeY;
                    // Clamp to parent's bottom edge so sticky doesn't escape its container
                    if (node.Parent != null)
                    {
                        var parentBottom = node.Parent.Box.ContentBox.Bottom - node.Box.MarginBox.Height;
                        if (nodeY + dy > parentBottom) dy = Math.Max(0, parentBottom - nodeY);
                    }
                }
                if (dy > 0)
                {
                    canvas.Save();
                    canvas.Translate(0, dy);
                    PaintNodeInner(canvas, node, viewportWidth);
                    canvas.Restore();
                    return;
                }
            }
        }

        PaintNodeInner(canvas, node, viewportWidth);
    }

    /// <summary>The scroll offset and scrollport top (both in the sticky box's layout coordinate
    /// system) of the nearest scroll container ancestor: the viewport when there is none. A
    /// sticky box is clamped against its nearest scrollport, not the page, so a page offset would
    /// place it at the wrong band inside an overflowing element (sticky-content.html).</summary>
    private static (float ScrollY, float ScrollportTop) StickyScrollOrigin(LayoutNode node)
    {
        for (var parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent.TagName is "HTML" or "BODY" || parent.TagName.StartsWith('#')) continue;
            if (parent.GetOverflow() is not (OverflowType.Scroll or OverflowType.Auto or OverflowType.Hidden))
                continue;
            return (parent.ScrollState?.ScrollY ?? 0f, BoxEngine.ScrollportRect(parent).Top);
        }
        return (_viewportScrollY, 0f);
    }

    private static void PaintNodeInner(SKCanvas canvas, LayoutNode node, int viewportWidth)
    {
        var opacity = node.GetOpacity();
        var overflow = node.GetOverflow();
        // §11.1.1: 'overflow' "specifies whether content of a block container element is
        // clipped". A table's row groups and rows are not block containers, so a declared
        // 'overflow' does not clip (or scroll) them (§17.4; ui/overflow-applies-to-001..004).
        // The table itself does clip to its table box — see TableEngine.OverflowClipPath.
        var clip = OverflowAppliesTo(node)
                   && overflow is OverflowType.Hidden or OverflowType.Scroll or OverflowType.Auto;

        // CSS transform — apply around the node's transform-origin (default: center)
        var transform = node.GetTransform();
        if (transform != null)
        {
            canvas.Save();
            var box = node.Box.BorderBox;
            var ox = box.Left + box.Width / 2f;
            var oy = box.Top + box.Height / 2f;
            var m = SKMatrix.CreateTranslation(ox, oy);
            m = m.PostConcat(transform.Value);
            m = m.PostConcat(SKMatrix.CreateTranslation(-ox, -oy));
            canvas.Concat(in m);
        }

        // CSS filter — applied as a layer effect
        var filterPaint = BuildFilterPaint(node);
        if (filterPaint != null)
            canvas.SaveLayer(filterPaint);

        var (clipRx, clipRy) = clip
            ? node.GetBorderRadius(node.Box.PaddingBox.Width, node.Box.PaddingBox.Height)
            : (0f, 0f);

        // opacity < 1 — composite the subtree into a temporary layer at reduced alpha
        if (opacity < 1f)
        {
            using var alphaPaint = new SKPaint { Color = SKColors.Transparent.WithAlpha((byte)(opacity * 255)) };
            canvas.SaveLayer(alphaPaint);
        }
        else if (clip)
        {
            canvas.Save();
        }

        // CSS `clip: rect(...)` — clips an absolutely-positioned element to a rectangle
        // relative to its border box (CSS 2.1 §11.1.2), the element's own border included, so
        // it applies before the box's decorations; 'overflow' clips only what is inside.
        var cssClipRect = node.GetClipRect();
        bool cssClipped = cssClipRect is not null;
        if (cssClipped)
        {
            canvas.Save();
            canvas.ClipRect(cssClipRect!.Value);
        }

        // Appendix E step 10: the outlines of a stacking context's boxes — its own included —
        // paint once all of that context's content has painted. A context (and a positioned
        // 'z-index: auto' box, which step 8 paints "as if it generated a new stacking context")
        // queues every outline due while its content paints and draws the queue afterwards; a
        // box inside a context queues into the context's list (PaintOutline).
        var savedOutlines = _stepOutlines;
        var ownsOutlines = OwnsOutlinePhase(node);
        if (ownsOutlines) _stepOutlines = [];

        // §11.2: an invisible box paints nothing of its own, but still scrolls/clips its
        // descendants (which may be visibility:visible). Keep the translate, drop the paint.
        var invisible = node.IsInvisible();
        // §11.1.1: 'overflow' clips the box's CONTENT to its padding box; the box's own
        // background, border and outline sit outside that clip. They used to paint inside
        // it, so a clipping box never showed its border (overflow-scrollbar-001's blue border).
        var predecorated = clip && !invisible && PaintsAsBlock(node);
        if (predecorated)
        {
            PaintBlockDecorations(canvas, node);
            _predecorated.Add(node);
        }
        else if (clip && !invisible && node.GetDisplay() == DisplayType.TableCell
                 && !node.CollapsedByColumn && node.CollapsedColumnClip is not { Count: > 0 })
        {
            // A cell too; the outer half of its collapsed borders even lies beyond its own box
            // (§17.6.2), so the clip took the whole border (border-collapse-004).
            PaintBlockLayer(canvas, node, node.Box);
            _predecorated.Add(node);
            predecorated = true;
        }

        if (clip)
        {
            if (clipRx > 0 || clipRy > 0)
            {
                var rr = new SKRoundRect(node.Box.PaddingBox, clipRx, clipRy);
                canvas.ClipRoundRect(rr, antialias: true);
            }
            else if (TableEngine.OverflowClipPath(node) is { } tableClip)
            {
                // ┬º11.1.1 erratum s.11.1.1b: a table clips to its table box, not its wrapper.
                using (tableClip) canvas.ClipPath(tableClip);
            }
            else
            {
                canvas.ClipRect(node.Box.PaddingBox);
            }
        }

        // Apply per-element scroll offset
        var scrollState = node.ScrollState;
        if (scrollState != null && (scrollState.NeedsScrollbar || scrollState.NeedsHorizontalScrollbar))
        {
            // Draw background, borders, and shadows at their fixed layout position
            // before the scroll translate so they don't scroll away with the content.
            if (!invisible && !predecorated) PaintBlockDecorations(canvas, node);
            // The content scrolls within the scrollport: the padding box less the bars'
            // gutters (§11.1.1), so it never paints under its own scrollbars.
            canvas.Save();
            canvas.ClipRect(BoxEngine.ScrollportRect(node));
            canvas.Translate(-scrollState.ScrollX, -scrollState.ScrollY);
            // The content painted inside this translate (including fixed backgrounds of
            // descendants) compensates the box's scroll in its own placement (§14.2.1).
            _bgFixedScrollX += scrollState.ScrollX;
            _bgFixedScrollY += scrollState.ScrollY;
            PaintNodeContent(canvas, node, viewportWidth);
            _bgFixedScrollX -= scrollState.ScrollX;
            _bgFixedScrollY -= scrollState.ScrollY;
            canvas.Restore(); // undo the scroll offset and the scrollport clip for the bars
            if (!invisible) DrawElementScrollbar(canvas, node, scrollState, always: HasScrollMechanism(node));
        }
        else if (HasScrollMechanism(node))
        {
            canvas.Save();
            canvas.ClipRect(BoxEngine.ScrollportRect(node));
            PaintNodeContent(canvas, node, viewportWidth);
            canvas.Restore();
            // §11.1.1 'scroll': "if a scrolling mechanism is visible on the screen, it should be
            // displayed whether or not any of its content is clipped" — the bars of a box with
            // nothing to scroll are shown inactive (a track without a thumb).
            if (!invisible)
                DrawElementScrollbar(canvas, node, scrollState ?? new ElementScrollState(), always: true);
        }
        else
        {
            PaintNodeContent(canvas, node, viewportWidth);
        }

        if (ownsOutlines)
        {
            // Still inside the box's own opacity/filter layer and 'clip' rectangle, where its
            // outline painted before the queue existed; each queued outline brings back the
            // overflow clip it was due under.
            var outlines = _stepOutlines!;
            _stepOutlines = savedOutlines;
            foreach (var o in AncestorsLast(outlines))
                PaintDeferred(canvas, o, () => DrawOutline(canvas, o.Box, o.Node));
        }

        if (predecorated) _predecorated.Remove(node);
        if (cssClipped) canvas.Restore();
        if (opacity < 1f || clip) canvas.Restore();
        if (filterPaint != null) { canvas.Restore(); filterPaint.Dispose(); }
        if (transform != null) canvas.Restore();
    }

    /// <summary>Boxes whose own decorations PaintNodeInner painted before their overflow clip;
    /// PaintBlock skips those decorations for them.</summary>
    private static readonly HashSet<LayoutNode> _predecorated = new(ReferenceEqualityComparer.Instance);

    /// <summary>Whether the box's content paint goes through <see cref="PaintBlock"/> (whose
    /// decorations are <see cref="PaintBlockDecorations"/>): a block container that is not a
    /// tag-dispatched replaced/form/embedded element, a table, a table-internal box or a
    /// list item (those paint their own decorations).</summary>
    private static bool PaintsAsBlock(LayoutNode node) =>
        !node.TagName.StartsWith('#') && node.TagName is not ("HTML" or "BODY" or "A" or "IMG" or "OBJECT" or "INPUT" or "BUTTON"
            or "TEXTAREA" or "SELECT" or "PROGRESS" or "METER" or "HR" or "IFRAME" or "VIDEO" or "AUDIO" or "SVG" or "CANVAS")
        && !node.CollapsedByColumn && node.CollapsedColumnClip is not { Count: > 0 }
        && node.GetDisplay() is DisplayType.Block or DisplayType.InlineBlock or DisplayType.Flex or DisplayType.InlineFlex;

    /// <summary>Block-level replaced elements being painted in the step for block backgrounds, and in
    /// the one for inline content (Appendix E steps 4 and 7).</summary>
    private static readonly HashSet<LayoutNode> _replacedDecorationsOnly = new(ReferenceEqualityComparer.Instance);
    private static readonly HashSet<LayoutNode> _replacedContentOnly = new(ReferenceEqualityComparer.Instance);

    private static bool IsReplacedWithContent(LayoutNode node) =>
        node.TagName is "IMG" or "IFRAME" || node.TagName == "OBJECT" && BoxEngine.IsReplacedImage(node);

    private static void PaintReplaced(SKCanvas canvas, LayoutNode node, Action<SKCanvas, LayoutNode> content)
    {
        if (!_replacedContentOnly.Contains(node)) PaintBlockDecorations(canvas, node);
        if (!_replacedDecorationsOnly.Contains(node)) content(canvas, node);
    }

    private static void PaintNodeContent(SKCanvas canvas, LayoutNode node, int viewportWidth)
    {
        var display = node.GetDisplay();

        // §17.5.1: a cell whose every column is collapsed ('visibility: collapse' on a
        // column/column-group) is removed from the rendering — its background, borders, text
        // and descendants paint nothing, while the grid keeps its place.
        if (node.CollapsedByColumn) return;

        // §17.5.1 dynamic effects: a cell spanning a collapsed column paints only the visible
        // columns' slices — the intersecting slice is clipped out (the cell's own background
        // included). The full-collapsed case skips the paint entirely.
        var columnClip = node.CollapsedColumnClip;
        if (columnClip is { Count: > 0 })
        {
            canvas.Save();
            var borderLeft = node.Box.BorderBox.Left;
            var top = node.Box.BorderBox.Top;
            var bottom = node.Box.BorderBox.Bottom;
            canvas.ClipRect(new SKRect(borderLeft, top, node.Box.BorderBox.Right, bottom));
            foreach (var (start, end) in columnClip)
                canvas.ClipRect(new SKRect(borderLeft + start, top, borderLeft + end, bottom), SKClipOperation.Difference);
            try
            {
                PaintNodeContentBody(canvas, node, viewportWidth);
            }
            finally
            {
                canvas.Restore();
            }
            return;
        }

        // §17.5.1 dynamic effects, rows: a cell spanning a 'visibility: collapse' row paints
        // only the VISIBLE rows' slices — clip to their y-intervals, relative to the cell's
        // border-box top (row-visibility-003's red 'F' painted the collapsed slice in full).
        var rowClip = node.CollapsedRowClip;
        if (rowClip is { Count: > 0 })
        {
            canvas.Save();
            var borderLeft = node.Box.BorderBox.Left;
            var borderRight = node.Box.BorderBox.Right;
            var borderTop = node.Box.BorderBox.Top;
            canvas.ClipRect(new SKRect(borderLeft, borderTop, borderRight, node.Box.BorderBox.Bottom));
            foreach (var (start, end) in rowClip)
                canvas.ClipRect(new SKRect(borderLeft, borderTop + start, borderRight, borderTop + end), SKClipOperation.Intersect);
            try
            {
                PaintNodeContentBody(canvas, node, viewportWidth);
            }
            finally
            {
                canvas.Restore();
            }
            return;
        }

        PaintNodeContentBody(canvas, node, viewportWidth);
    }

    private static void PaintNodeContentBody(SKCanvas canvas, LayoutNode node, int viewportWidth)
    {
        var display = node.GetDisplay();

        // CSS 2.1 §11.2: 'visibility: hidden' suppresses this box's own rendering — background,
        // borders, text, replaced content and list marker — while the box keeps its place in the
        // layout. Descendants are NOT skipped: visibility is inherited, so a child normally
        // inherits 'hidden', but one that declares visibility:visible must still be painted.
        // Going straight to PaintChildrenSorted also drops the hit regions the per-control paint
        // helpers register, which is correct: an invisible box is not a hit-test target.
        if (node.IsInvisible())
        {
            PaintChildrenSorted(canvas, node, viewportWidth);
            return;
        }

        switch (node.TagName)
        {
            case { } h when h.StartsWith('H') && h.Length == 2 && char.IsDigit(h[1]):
            case "P":
            case "LABEL":
                PaintTextBlock(canvas, node, viewportWidth);
                PaintChildrenSorted(canvas, node, viewportWidth);
                return;

            // An anchor with 'display: list-item' is a list item box first (§12.5.1): the marker
            // painter owns its background, borders, text and children. PaintAnchor has no marker
            // path, so `a { display: list-item }` lost the bullet entirely
            // (list-style-applies-to-009).
            case "A" when node.GetDisplay() == DisplayType.ListItem:
                PaintListItem(canvas, node, viewportWidth);
                return;

            case "A":
                PaintAnchor(canvas, node, viewportWidth);
                return;

            case "IMG":
                // An image is a replaced box like any other: its own background, border and
                // outline paint under/around the bitmap. The inline path reserves room for those
                // edges, so skipping them here would leave a gap with nothing drawn in it.
                PaintReplaced(canvas, node, PaintImage);
                return;

            case "OBJECT":
                // A loaded <object> is a replaced element (paint its background/border, then the
                // image or the document it holds); an unloaded one renders its fallback child content.
                if (node.ChildPage is not null) PaintReplaced(canvas, node, PaintIframe);
                else if (node.Image != null || node.Vector != null)
                    PaintReplaced(canvas, node, PaintImage);
                else PaintChildrenSorted(canvas, node, viewportWidth);
                return;

            case "INPUT":
                PaintInput(canvas, node);
                return;

            case "BUTTON":
                PaintButton(canvas, node);
                return;

            case "TEXTAREA":
                PaintTextarea(canvas, node);
                return;

            case "SELECT":
                PaintSelect(canvas, node);
                return;

            case "PROGRESS":
                PaintProgress(canvas, node);
                return;

            case "METER":
                PaintMeter(canvas, node);
                return;

            case "HR":
                PaintHorizontalRule(canvas, node);
                return;

            case "IFRAME":
                PaintReplaced(canvas, node, PaintIframe);
                return;

            case "VIDEO":
            case "AUDIO":
                PaintMedia(canvas, node);
                return;

            case "SVG":
                // An <svg> root is a replaced box (§10.3.2): its own background, border and
                // padding paint around the drawing like an IMG's (§8.3–§8.5;
                // inline-svg-margin-padding-border's green 10px border was missing).
                PaintBlockDecorations(canvas, node);
                SvgRenderer.Render(canvas, node);
                return;

            case "CANVAS":
                // A canvas is a replaced box (§10.3.2): its own background and border paint
                // under/around the bitmap like an IMG's (clear-on-replaced-element's green
                // content-box background).
                PaintBlockDecorations(canvas, node);
                CanvasRenderer.Render(canvas, node);
                return;
        }

        // Generated 'content: url(...)' (§12.2): the pseudo box is a replaced element — its own
        // background/border/outline paint under/around the bitmap, exactly like an IMG.
        if (Layout.BoxEngine.IsReplacedImage(node) && node.TagName.StartsWith("#pseudo"))
        {
            PaintBlockDecorations(canvas, node);
            PaintImage(canvas, node);
            return;
        }

        if (display == DisplayType.ListItem)
        {
            PaintListItem(canvas, node, viewportWidth);
            return;
        }

        // inline-block belongs here with the other atomic inline-level boxes: it is a block
        // CONTAINER, so it paints a background, borders and a background-image over its padding
        // box. Leaving it out sent an inline-block with no text straight to the child recursion,
        // which paints nothing at all — an empty sized inline-block was simply invisible — and
        // one with text to the generic-inline branch, which fills only the content box and draws
        // no border. (Form controls never reach here; they are dispatched by tag name above.)
        if (display == DisplayType.Block || display == DisplayType.Flex || display == DisplayType.InlineFlex
            || display == DisplayType.Table || display == DisplayType.InlineTable
            || display == DisplayType.InlineBlock
            || display == DisplayType.TableRowGroup || display == DisplayType.TableRow || display == DisplayType.TableCell)
        {
            PaintBlock(canvas, node, viewportWidth);
            return;
        }

        // §12.2/§9.7: an out-of-flow generated box with no text is still a real box with its own
        // background and borders. Its used box comes from the positioned layout (a fixed
        // 'content:""' pseudo is 50x100), but the inline paint path below is keyed on text, so it
        // painted nothing at all (before-after-positioned-002/003's blue square).
        if (node.TagName.StartsWith("#pseudo", StringComparison.Ordinal) &&
            string.IsNullOrEmpty(node.DisplayText) && node.Children.Count == 0 &&
            node.Box.PaddingBox.Width > 0 && node.Box.PaddingBox.Height > 0)
        {
            PaintBlockDecorations(canvas, node);
            return;
        }

        // A positioned inline element with its own text paints here rather than with its line; its
        // borders and outline are the same (text-decoration-relative-001's second blue box).
        if (!string.IsNullOrEmpty(node.DisplayText) && node.GetDisplay() == DisplayType.Inline
            && (!node.TagName.StartsWith('#') || BoxEngine.IsBeforeAfterBox(node)))
        {
            PaintInlineBoxOwnContent(canvas, node);
            return;
        }

        // Generic inline: if this node carries text (e.g. <strong>, <em>, <mark>, <code>, #TEXT)
        if (!string.IsNullOrEmpty(node.DisplayText))
        {
            // §9.2.1.1 / §6.2.1: an anonymous inline box (synthesized #text) inherits the
            // inheritable properties of its parent but takes the INITIAL value for every
            // non-inherited one — its background is transparent, not the host's. Resolving the
            // shared style object's 'background-color' here painted the host's colour over each
            // line fragment, erasing the block's background image under every text run
            // (c548-ln-ht-003's glyph-row stripes). A §9.2.1.1 block-in-inline PIECE keeps the
            // legacy paint: the piece is the continuation of the same inline box, no paint path
            // lays a background of the piece's own behind its content yet, and its text
            // children carrying the box's background is visually equivalent.
            // The ::first-letter box is a real box with its own (reset, then declared) background
            // (§5.12.2), so it paints it over the padding box the line reserved.
            var paintsOwnBackground = !node.TagName.StartsWith('#') || node.TagName is "#pseudo-marker" or "#pseudo-first-letter" ||
                                      node.Parent?.SplitFrom is not null;
            var bgColor = paintsOwnBackground ? node.GetBackgroundColor() : SKColors.Transparent;
            var look = node.LookOfFragment((node.InlineFragments?.Count ?? 1) - 1);
            using var font = TextMeasure.CreateFont(look);
            using var paint = new SKPaint { Color = look.GetColor(), IsAntialias = true };

            // An inline box broken over several line boxes has one fragment per line, each with
            // the slice of text drawn there. Painting node.Box alone covered only the last line,
            // so a preformatted <span> spanning two lines showed one background, not two.
            if (node.InlineFragments is { Count: > 1 } fragments)
            {
                for (var fi = 0; fi < fragments.Count; fi++)
                {
                    var (rect, text, gap) = fragments[fi];
                    var fragmentBox = BoxEngine.InlineContentArea(node.LookOfFragment(fi), rect);
                    if (bgColor != SKColors.Transparent)
                    {
                        using var fragBg = new SKPaint { Color = bgColor };
                        canvas.DrawRect(fragmentBox, fragBg);
                    }
                    // §14.2: a background image paints and repeats over the inline box's
                    // content area, one area per line fragment (element inlines only — an
                    // anonymous #text box paints no background layers of its own, §9.2.1.1).
                    if (paintsOwnBackground) DrawBackgroundImageIn(canvas, node, fragmentBox);
                    DrawFragmentText(canvas, node, fi, text, rect, gap);
                }
                return;
            }

            var inlineBox = BoxEngine.InlineContentArea(look, node.Box);
            if (bgColor != SKColors.Transparent)
            {
                // §14.2: a background paints over the PADDING box. For an inline box that is the
                // text plus whatever horizontal padding the line reserved for it (§8.4).
                using var bgPaint = new SKPaint { Color = bgColor };
                canvas.DrawRect(inlineBox.PaddingBox, bgPaint);
            }
            // §14.2: the background image is positioned against the same padding box and tiles
            // over it; the inline box has no block decoration pass, so it paints here
            // (element inlines only — an anonymous #text box paints no background layers, §9.2.1.1).
            if (paintsOwnBackground) DrawBackgroundImageIn(canvas, node, inlineBox.PaddingBox);
            // NOTE: an inline box's BORDERS are still not drawn. Reserving room for them in the
            // line and stroking them here was measured against the CSS 2.1 suite and came out
            // flat: it fixes the tests that expect a visible inline border, and breaks the same
            // number of block-in-inline ones, where an inline box broken around a block needs one
            // fragment box per piece before its edges can land in the right places.
            // The fragment rect is LINE-POSITIONED: the line assembler already shifted the whole
            // line for text-align over every item's width. Re-applying the alignment inside the
            // rect would shift the ink again whenever the item's width (which counts a trailing
            // collapsible space — it advances the pen, §16.6.1) differs from the wrapped ink
            // width, landing right/center-aligned text one space off (bidi-box-model-019).
            // The painted string is the FRAGMENT text — the laid-out visual slice, which also
            // carries the §16.6.1 line-start strip the raw RenderedText has not been through
            // (an XML-served document keeps " First " raw; layout laid out "First ").
            var paintedText = node.InlineFragments is { Count: > 0 } fs ? fs[^1].Text : node.RenderedText();
            if (!TryPaintCounterBullet(canvas, node, font, paint))
                DrawWrappedText(canvas, look, paintedText,
                    node.Box.ContentBox.Left, node.Box.ContentBox.Top,
                    node.InlineFragments is { Count: > 0 } ? SliceWidth(look, paintedText, font, node.Box.ContentBox.Width) : node.Box.ContentBox.Width,
                    font, paint, lineAligned: true, wordGap: node.InlineFragments is { Count: > 0 } gs ? gs[^1].WordGap : 0f);
            return;
        }

// A boxless inline wrapper reached through this generic node path — a positioned inline
        // (Appendix E step 8 paints it via PaintNode) or an in-flow inline inside a full-paint
        // context (a float, an atomic inline) — never passed through PaintInlineBoxOwnContent,
        // so its per-line fragment background/borders, the only decoration geometry a boxless
        // inline has (§8.4/§8.6), were dropped: abspos-inline-007's position:relative span laid
        // out its border fragments correctly but painted no border at all. Paint the fragment
        // decorations here exactly as the in-flow path does, then recurse as before.
        if (node.GetDisplay() == DisplayType.Inline && (!node.TagName.StartsWith('#') || Layout.BoxEngine.IsBeforeAfterBox(node)))
            PaintWrapperFragments(canvas, node);

        // Inline container with children (e.g. <span>, <a> wrappers) — recurse
        PaintChildrenSorted(canvas, node, viewportWidth);
    }

    /// <summary>The background, borders and outline of an inline box whose content is other boxes,
    /// on each of its line fragments.</summary>
    private static void PaintWrapperFragments(SKCanvas canvas, LayoutNode node)
    {
        if (node.InlineFragmentBoxes is not { Count: > 0 } fragmentBoxes) return;
        var fragmentBg = node.GetBackgroundColor();
        if (fragmentBg != SKColors.Transparent)
        {
            using var wrapperBg = new SKPaint { Color = fragmentBg };
            foreach (var wrapperBox in fragmentBoxes)
            {
                canvas.DrawRect(wrapperBox.PaddingBox, wrapperBg);
                DrawBackgroundImageIn(canvas, node, wrapperBox.PaddingBox);
            }
        }
        foreach (var wrapperBox in fragmentBoxes)
            DrawBorders(canvas, wrapperBox, node);
        foreach (var wrapperBox in fragmentBoxes)
            PaintOutline(canvas, wrapperBox, node);
    }

    // -------------------------------------------------------------------------
    // Block containers
    // -------------------------------------------------------------------------

    private static void PaintBlockDecorations(SKCanvas canvas, LayoutNode node)
    {
        var box = node.GetDisplay() is DisplayType.Table or DisplayType.InlineTable
            ? TableEngine.ExcludeCaptionBands(node, node.Box)
            : node.Box;
        DrawBoxShadows(canvas, box, node);
        // §14.2: a body whose background propagated to the canvas paints no background here.
        var bgColor = node != _propagatedBackgroundNode ? node.GetBackgroundColor() : SKColors.Transparent;
        if (bgColor != SKColors.Transparent)
        {
            // §14.2: the background style covers the content, padding AND border areas — a
            // transparent border shows the background through (the table-backgrounds bs/bc
            // suites' transparent table borders over an aqua table). Positioning of background
            // images keeps the padding-box origin; only the colour's painted area is the border box.
            var (rx, ry) = node.GetBorderRadius(box.BorderBox.Width, box.BorderBox.Height);
            // A square background is snapped to whole device pixels (no anti-aliasing), which is
            // what a browser does and what replaced content already does here. Anti-aliasing a
            // box that lands on a fractional y left a half-covered fringe row, so a background
            // and an image of the same size in the same place did not paint the same pixels.
            using var bgPaint = new SKPaint { Color = bgColor, IsAntialias = rx > 0 || ry > 0 };
            if (rx > 0 || ry > 0) canvas.DrawRoundRect(box.BorderBox, rx, ry, bgPaint);
            else canvas.DrawRect(box.BorderBox, bgPaint);
        }
        PaintFirstLineBackground(canvas, node);
        var gradient = node.GetLinearGradient();
        if (gradient != null && node != _propagatedBackgroundNode)
            DrawLinearGradient(canvas, box, node, gradient);
        if (node != _propagatedBackgroundNode)
            DrawBackgroundImage(canvas, node, box);
        DrawBorders(canvas, box, node);
        PaintOutline(canvas, box, node);
    }

    /// <summary>CSS 2.1 §5.12.1: a <c>::first-line</c> rule's 'background' paints that line's
    /// band. Layout already records the band's edges (<see cref="LayoutNode.FirstLineEdges"/>,
    /// relative to the block container's content box) and the painter already applies the
    /// pseudo-element's colour and font to the run; nothing painted its background, so
    /// `first-line-selector-016`'s `div:first-line { background: green }` produced no green at
    /// all. The band is the line's INLINE CONTENT extent, not the whole line box: §5.12.1's
    /// background box is the one the line's text occupies.</summary>
    private static void PaintFirstLineBackground(SKCanvas canvas, LayoutNode node)
    {
        if (node.FirstLineStyles is not { } styles || node.FirstLineEdges is not { } edges) return;
        if (FirstLineBackgroundColour(styles) is not { } colour || colour == SKColors.Transparent) return;
        var origin = node.Box.ContentBox;
        var left = origin.Left + Math.Min(edges.ContentLeft, edges.ContentRight);
        var right = origin.Left + Math.Max(edges.ContentLeft, edges.ContentRight);
        if (right - left < 1f || edges.Height < 1f) return;
        var top = origin.Top + edges.BoxTop;
        using var paint = new SKPaint { Color = colour, IsAntialias = false };
        canvas.DrawRect(new SKRect(left, top, right, top + edges.Height), paint);
    }

    /// <summary>The colour a <c>::first-line</c> rule paints, from either the longhand or the
    /// 'background' shorthand ('background' is what the suite writes for this pseudo-element).</summary>
    private static SKColor? FirstLineBackgroundColour(Dictionary<string, string> styles)
    {
        if (styles.TryGetValue("background-color", out var direct))
            return Rendering.SvgRenderer.ParseColor(direct.Trim());
        if (!styles.TryGetValue("background", out var shorthand)) return null;
        foreach (var token in shorthand.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (Rendering.SvgRenderer.ParseColor(token) is { } colour && colour != SKColors.Transparent)
                return colour;
        return null;
    }

    /// <summary>CSS 2.1 §17.6.1.1: with <c>empty-cells: hide</c>, a table cell with no in-flow
    /// content paints neither background nor borders. Only the separated-borders model honours
    /// the property; in the collapsing model every cell paints.</summary>
    internal static bool IsEmptyCellHidden(LayoutNode node)
    {
        if (node.GetDisplay() != DisplayType.TableCell) return false;
        var ec = node.TryResolveStyle("empty-cells", out var v) ? v : node.Style.GetPropertyValueSafe("empty-cells");
        if (ec?.Trim() != "hide") return false;
        var collapse = false;
        for (var a = node.Parent; a is not null; a = a.Parent)
            if (a.GetDisplay() is DisplayType.Table or DisplayType.InlineTable)
                { collapse = TableEngine.IsBorderCollapse(a); break; }
        if (collapse) return false;
        bool content = TextRenders(node.DisplayText, node)
            || node.Children.Any(c => c.TagName != "#text" || TextRenders(c.DisplayText, c));
        return !content;
    }

    /// <summary>Whether a text run renders anything under <paramref name="node"/>'s collapsing:
    /// CSS white space is only space/tab/LF/CR/FF (§4.1.1), so an NBSP run is content even
    /// though string.IsNullOrWhiteSpace answers yes (empty-cells-005); under pre/pre-wrap even
    /// white-space-only runs render (empty-cells-006, empty-cells-exceptions-004).</summary>
    internal static bool TextRenders(string? text, LayoutNode node)
    {
        if (string.IsNullOrEmpty(text)) return false;
        if (node.GetWhiteSpace() is WhiteSpace.Pre or WhiteSpace.PreWrap) return true;
        foreach (var ch in text)
            if (ch is not (' ' or '\t' or '\n' or '\r' or '\f')) return true;
        return false;
    }

    /// <summary>A block, table or table part's own background, borders and outline;
    /// 'empty-cells: hide' (§17.6.1.1) leaves a cell without any.</summary>
    private static void PaintBlockLayer(SKCanvas canvas, LayoutNode node, BoxDimensions box)
    {
        // In a collapsed table the row/group boxes paint NO borders of their own — the cells
        // carry the §17.6.2.1 resolved winners, and a row border painted at the row's box
        // would draw an inner duplicate line (border-conflict-element-003/004/012). Only the
        // borders and outline are suppressed: the row's own §17.5.1 background layer (whose
        // edges sit on the grid lines there — table-backgrounds-bc-row-001) still paints, and
        // the row's children (the cells) paint in full.
        var suppressTableLayerBorders = false;
        // §17.6.1: in the separated model too, "rows, columns, row groups, and column groups
        // cannot have borders (i.e., user agents must ignore the border properties for those
        // elements)". Their outline still paints there. A green 'div { border }' painted around
        // every display:table-row div of before-after-table-parts-001's reference, which its
        // generated rows (no border) did not have.
        var ignoreTableLayerBorders = false;
        if (!IsEmptyCellHidden(node))
        {
            var propagated = node == _propagatedBackgroundNode;
            LayoutNode? ownerTable = null;
            if (node.GetDisplay() is DisplayType.TableRow or DisplayType.TableRowGroup
                || TableEngine.IsColumn(node) || TableEngine.IsColumnGroup(node))
            {
                for (var a = node.Parent; a is not null; a = a.Parent)
                {
                    if (a.GetDisplay() != DisplayType.Table) continue;
                    ownerTable = a;
                    suppressTableLayerBorders = TableEngine.IsBorderCollapse(a);
                    ignoreTableLayerBorders = true;
                    break;
                }
            }
            // §17.5.1, separated borders model: a row/group/column background "covers exactly
            // the full area of the cells that originate" in it, so the border-spacing gaps
            // (the table's layer, §17.6.1) show through. TableEngine records the per-cell
            // rects; a collapsed table paints its full band and gets none.
            IReadOnlyList<SKRect>? cellArea =
                ownerTable is not null && TableEngine.TryGetCellAreaBackgrounds(ownerTable, node, out var rects)
                    ? rects : null;
            {
                if (!propagated && !suppressTableLayerBorders) DrawBoxShadows(canvas, box, node);
                if (!propagated) DrawBoxShadows(canvas, box, node);

                // Background — a body whose background propagated to the canvas (§14.2) paints
                // no background of its own; borders and outline still draw.
                if (!propagated)
                {
                    var bgColor = node.GetBackgroundColor();
                    if (bgColor != SKColors.Transparent)
                    {
                        // §14.2: the background paints the content, padding AND border areas —
                        // a transparent border shows the colour through (table-backgrounds bs/bc
                        // tables). Images and gradients keep the padding-box origin.
                        if (cellArea is not null)
                        {
                            using var bgPaint = new SKPaint { Color = bgColor };
                            foreach (var rect in cellArea) canvas.DrawRect(rect, bgPaint);
                        }
                        else
                        {
                            var (rx, ry) = node.GetBorderRadius(box.BorderBox.Width, box.BorderBox.Height);
                            using var bgPaint = new SKPaint { Color = bgColor, IsAntialias = rx > 0 || ry > 0 };
                            if (rx > 0 || ry > 0) canvas.DrawRoundRect(box.BorderBox, rx, ry, bgPaint);
                            else canvas.DrawRect(box.BorderBox, bgPaint);
                        }
                    }

                    // Linear gradient background
                    var gradient = node.GetLinearGradient();
                    if (gradient != null)
                        DrawLinearGradient(canvas, box, node, gradient);

                    // Background image — clipped to the cells' area like the colour.
                    if (cellArea is not null)
                    {
                        canvas.Save();
                        using var clipPath = new SKPath();
                        foreach (var rect in cellArea) clipPath.AddRect(rect);
                        canvas.ClipPath(clipPath);
                        DrawBackgroundImage(canvas, node, box, Bounds(cellArea));
                        canvas.Restore();
                    }
                    else
                        DrawBackgroundImage(canvas, node, box);

                    if (node.GetDisplay() is DisplayType.Table or DisplayType.InlineTable)
                        PaintColumnBackgrounds(canvas, node);

                    PaintFirstLineBackground(canvas, node);
                }

                // In a collapsed table the TABLE's own border does not paint either: its
                // §17.6.2 contribution is already one of the resolved winners the cells draw
                // in the outer band, and painting it separately drew the losing border over
                // the winner at the frame (border-conflict-element-039's red sides).
                var suppressTableBorder = node.GetDisplay() is DisplayType.Table or DisplayType.InlineTable
                                          && TableEngine.IsBorderCollapse(node);
                if (!suppressTableBorder && !suppressTableLayerBorders && !ignoreTableLayerBorders) DrawBorders(canvas, box, node);
                if (!suppressTableLayerBorders) PaintOutline(canvas, box, node);
            }
        }
    }

    private static void PaintBlock(SKCanvas canvas, LayoutNode node, int viewportWidth)
    {
        var box = node.GetDisplay() is DisplayType.Table or DisplayType.InlineTable
            ? TableEngine.ExcludeCaptionBands(node, node.Box)
            : node.Box;

        // Decorations are drawn before the scroll translate for scrollable elements, and before
        // the overflow clip for clipping ones; skip them here to avoid painting them twice.
        if (!_predecorated.Contains(node) && node.ScrollState?.NeedsScrollbar != true)
            PaintBlockLayer(canvas, node, box);

        if (!node.GetPointerEventsNone())
        {
            _hitRegions.Add(CursorRegion(box.BorderBox, node, nodeKey: node.NodeKey));
        }

        // Draw own text content (block elements like <div>Text</div> with no child nodes).
        // Children that render nothing (display:none, e.g. a layout-probing <script> inside a
        // float) don't count: layout's own-text height path (BoxEngine) measures the folded text
        // whenever no child contributes height, so a script child must not mute the paint.
        // During the Appendix-E step-3 descent the text belongs to step 5: collect the node so
        // PaintInlineContent draws the run after the SC's floats.
        if (!string.IsNullOrEmpty(node.DisplayText) &&
            (node.Children.Count == 0 || node.Children.All(c => c.GetDisplay() == DisplayType.None)))
        {
            if (_stepFloats != null && node.GetDisplay() is not (DisplayType.Flex or DisplayType.InlineFlex))
            {
                Defer(_stepInlines!, canvas, node);
                return;
            }
            using var font = TextMeasure.CreateFont(node);
            using var paint = new SKPaint { Color = node.GetColor(), IsAntialias = true };

            var textX = box.ContentBox.Left;
            var textY = box.ContentBox.Top;

            // Flex containers with direct text: apply justify-content / align-items
            var nodeDisplay = node.GetDisplay();
            var isFlex = nodeDisplay == DisplayType.Flex || nodeDisplay == DisplayType.InlineFlex;
            var textMaxW = box.ContentBox.Width;
            if (isFlex)
            {
                var ws = node.GetWhiteSpace();
                var lh = node.GetLineHeight(node.GetFontSize());
                var lines = TextMeasure.WrapText(node.RenderedText(), Math.Max(box.ContentBox.Width, 1f), font, ws, lh, node: node);
                var textH = lines.Sum(l => l.Height);
                var textW = lines.Count > 0 ? lines.Max(l => l.Width) : 0f;

                var dir = node.GetFlexDirection();
                var isRow = dir == FlexDirection.Row || dir == FlexDirection.RowReverse;

                if (isRow)
                {
                    // justify-content controls horizontal, align-items controls vertical
                    textX += node.GetJustifyContent() switch
                    {
                        JustifyContent.Center => (box.ContentBox.Width - textW) / 2f,
                        JustifyContent.FlexEnd => box.ContentBox.Width - textW,
                        JustifyContent.SpaceAround => (box.ContentBox.Width - textW) / 2f,
                        JustifyContent.SpaceEvenly => (box.ContentBox.Width - textW) / 2f,
                        _ => 0f,
                    };
                    textY += node.GetAlignItems() switch
                    {
                        AlignItems.Center => (box.ContentBox.Height - textH) / 2f,
                        AlignItems.FlexEnd => box.ContentBox.Height - textH,
                        _ => 0f,
                    };
                }
                else
                {
                    // Column: justify-content controls vertical, align-items controls horizontal
                    textY += node.GetJustifyContent() switch
                    {
                        JustifyContent.Center => (box.ContentBox.Height - textH) / 2f,
                        JustifyContent.FlexEnd => box.ContentBox.Height - textH,
                        JustifyContent.SpaceAround => (box.ContentBox.Height - textH) / 2f,
                        JustifyContent.SpaceEvenly => (box.ContentBox.Height - textH) / 2f,
                        _ => 0f,
                    };
                    textX += node.GetAlignItems() switch
                    {
                        AlignItems.Center => (box.ContentBox.Width - textW) / 2f,
                        AlignItems.FlexEnd => box.ContentBox.Width - textW,
                        _ => 0f,
                    };
                }
                // Use measured text width so DrawWrappedText doesn't add its own alignment offset
                textMaxW = textW;
            }

            DrawWrappedText(canvas, node, node.BidiVisualBlockText(textMaxW, font),
                            textX, textY, textMaxW, font, paint);
        }

        PaintChildrenSorted(canvas, node, viewportWidth);
    }

    /// <summary>
    /// An element establishes a stacking context (painted atomically, ordered by z-index within
    /// its parent context) when it is a relatively or absolutely positioned box with an integer
    /// 'z-index' (CSS 2.1 §9.9.1: "'auto' … The box does not establish a new local stacking
    /// context"), a sticky box, or has opacity &lt; 1 or a transform. position:fixed is excluded
    /// here — <see cref="CollectStackingItems"/> and <see cref="PaintFixedNodes"/> place it, and
    /// <see cref="PaintFixedItem"/> paints it.
    /// <para>A positioned box with 'z-index: auto' is a stacking ITEM without being a context
    /// (<see cref="IsStackingItem"/>): Appendix E step 8 paints it "as if it generated a new
    /// stacking context, but any positioned descendants and descendants which actually create a
    /// new stacking context should be considered part of the parent stacking context, not this
    /// new one". Treating it as a context sealed its z-index:-1 children above its own
    /// background (z-index-abspos-001's red square over the green one).</para>
    /// </summary>
    private static bool EstablishesStackingContext(LayoutNode n)
    {
        var pos = OwnPosition(n);
        if (pos is PositionType.Absolute or PositionType.Relative && !IsAutoZIndex(n)) return true;
        if (pos is PositionType.Sticky) return true;
        if (!IsSynthesized(n) || n.TryResolveStyle("opacity", out _))
            if (n.GetOpacity() < 1f) return true;
        if (!IsSynthesized(n) || n.TryResolveStyle("transform", out _))
            if (n.GetTransform() != null) return true;
        return false;
    }

    /// <summary>A box the stacking-context walk paints in its own layer (Appendix E steps 2, 8
    /// and 9): every stacking context plus every relatively/absolutely positioned box, whatever
    /// its 'z-index'. The in-flow phases skip these.</summary>
    private static bool IsStackingItem(LayoutNode n) =>
        OwnPosition(n) is PositionType.Absolute or PositionType.Relative or PositionType.Sticky
        || EstablishesStackingContext(n);

    /// <summary>Synthesized nodes (<c>#text</c>, <c>#pseudo-*</c>, anonymous boxes) share their
    /// host element's <see cref="LayoutNode.Style"/> object, so the host's non-inherited
    /// 'position', 'opacity' and 'transform' read back as their own unless they carry their own
    /// override (a generated box's declared 'position').</summary>
    private static bool IsSynthesized(LayoutNode n) => n.TagName.Length > 0 && n.TagName[0] == '#';

    private static PositionType OwnPosition(LayoutNode n) =>
        IsSynthesized(n) && !n.TryResolveStyle("position", out _)
            ? PositionType.Static
            : n.GetPosition();

    /// <summary>§9.9.1: 'z-index' is 'auto' unless it is an integer.</summary>
    private static bool IsAutoZIndex(LayoutNode n)
    {
        var raw = n.TryResolveStyle("z-index", out var ov)
            ? ov : n.Style.GetPropertyValueSafe("z-index");
        return !int.TryParse(raw?.Trim(), out _);
    }

    /// <summary>Collects the stacking items of <paramref name="node"/>'s stacking context in
    /// document order (Appendix E). The walk descends through in-flow boxes and through
    /// positioned 'z-index: auto' boxes — whose positioned descendants belong to this context,
    /// not to theirs — but stops at (and includes) each real stacking context.
    /// <para>A position:fixed box is a positioned item too (Appendix E step 8 for 'z-index:
    /// auto', steps 2/9 by its z-index). The document root's context (<paramref
    /// name="documentContext"/>) takes it atomically, as a context root of its own; any other
    /// context skips it and <see cref="PaintFixedNodes"/> paints it.</para></summary>
    private static void CollectStackingItems(LayoutNode node, List<LayoutNode> items, bool documentContext = false)
    {
        foreach (var child in node.Children)
        {
            if (child.GetDisplay() == DisplayType.None) continue;
            if (OwnPosition(child) == PositionType.Fixed)
            {
                if (documentContext) items.Add(child);
                continue;
            }
            if (EstablishesStackingContext(child)) items.Add(child); // atomic — don't descend
            else
            {
                if (IsStackingItem(child)) items.Add(child);         // z-index:auto, step 8
                CollectStackingItems(child, items, documentContext);
            }
        }
    }

    /// <summary>An in-flow inline-level atomic box (inline-block / inline-table / inline-flex).
    /// Per CSS 2.1 Appendix E these paint in step 5 — ABOVE in-flow block-level backgrounds
    /// and borders (step 3), unlike Lite's default single doc-order pass.</summary>
    private static bool IsAtomicInlineBox(LayoutNode n)
        => n.GetDisplay() is DisplayType.InlineBlock or DisplayType.InlineTable or DisplayType.InlineFlex;

    /// <summary>Appendix E: a float (step 4) or an atomic inline box (step 7.2.1.4) paints its
    /// own content as if it generated a stacking context, without owning one.</summary>
    private static bool PaintsAsPseudoStackingContext(LayoutNode n)
        => (n.TagName != "#text" && n.GetFloat() != FloatType.None) || IsAtomicInlineBox(n);

    /// <summary>
    /// Paints a node's descendants per CSS 2.1 Appendix E. The node's own background/borders are
    /// already painted by the caller, so the order here is: negative-z stacking contexts → in-flow
    /// non-positioned content → zero/positive-z stacking contexts (and positioned descendants).
    /// <para>The in-flow content itself splits into the Appendix E steps of the NEAREST stacking
    /// context: step 3 paints in-flow block-level descendants (backgrounds, borders, replaced
    /// content), step 4 paints every float subtree, and step 5 paints the inline content — each
    /// phase over the whole stacking-context subtree, so a float covers later in-flow block
    /// backgrounds but sits under inline text (stack-floats-*, floats-008). Blocks reached during
    /// the step-3 descent collect their own text into the step-5 list instead of drawing it.</para>
    /// </summary>
    private static void PaintChildrenSorted(SKCanvas canvas, LayoutNode node, int viewportWidth)
    {
        var isFlex = node.GetDisplay() is DisplayType.Flex or DisplayType.InlineFlex;
        IEnumerable<LayoutNode> ordered = isFlex ? node.Children.OrderBy(c => c.GetOrder()) : node.Children;

        // The root element (no parent), any stacking-context-establishing box, and any
        // position:fixed box are roots: a fixed box paints atomically (PaintFixedItem), so its
        // positioned descendants have no enclosing context to be collected by — the context
        // walk stops at fixed boxes and PaintNodeInner's child pass skips stacking items
        // (containing-block-010's abspos square under a fixed div was laid out but orphaned,
        // painted by nobody).
        bool isScRoot = node.Parent is null || EstablishesStackingContext(node)
                        || OwnPosition(node) == PositionType.Fixed;

        void SplitInFlowNode(LayoutNode child)
        {
            if (OwnPosition(child) == PositionType.Fixed) return;              // PaintFixedItem
            if (IsStackingItem(child)) return;                                 // handled by SC root
            if (_stepFloats == null)
            {
                // No step-3 descent active (a full-paint context: float subtree, z pass,
                // atomic inline) — document order, exactly as before the phase split.
                PaintNode(canvas, child, viewportWidth);
                return;
            }
            if (child.TagName != "#text" && child.GetFloat() != FloatType.None)
            {
                Defer(_stepFloats, canvas, child);                             // step 4
                return;
            }
            if (IsInlineLevelContent(child))
            {
                Defer(_stepInlines!, canvas, child);                           // step 5
                // An inline box's BLOCK descendants are step-3 content: descend through the
                // inline box (stack-floats-001's red block inside the inline paints under the
                // float). Its inline-level descendants are NOT collected — they paint through
                // this box's own step-5 recursion; collecting them here would paint them twice.
                if (!IsAtomicInlineBox(child) && child.TagName != "IMG")
                    foreach (var gc in child.Children)
                        DescendForBlocks(gc);
                return;
            }
            PaintInFlowBlock(child);                                           // step 3
        }

        void DescendForBlocks(LayoutNode child)
        {
            if (OwnPosition(child) == PositionType.Fixed) return;              // PaintFixedItem
            if (IsStackingItem(child)) return;                                 // handled by SC root
            if (child.TagName != "#text" && child.GetFloat() != FloatType.None)
            {
                Defer(_stepFloats!, canvas, child);                            // step 4
                return;
            }
            if (IsInlineLevelContent(child))
            {
                if (!IsAtomicInlineBox(child) && child.TagName != "IMG")
                    foreach (var gc in child.Children)
                        DescendForBlocks(gc);
                return;
            }
            PaintInFlowBlock(child);                                           // step 3
        }

        // Appendix E step 7: a block-level replaced element's content paints with the inline content,
        // after the backgrounds and borders of every in-flow block (cross-domain-iframe-paint-order).
        void PaintInFlowBlock(LayoutNode child)
        {
            var split = _stepInlines is not null && !child.IsInvisible() && IsReplacedWithContent(child);
            if (split) _replacedDecorationsOnly.Add(child);
            try { PaintNode(canvas, child, viewportWidth); }
            finally { _replacedDecorationsOnly.Remove(child); }
            if (split) Defer(_stepInlines!, canvas, child);
        }

        void SplitInFlow()
        {
            foreach (var child in ordered)
                SplitInFlowNode(child);
        }

        // Appendix E step 8: a positioned 'z-index: auto' box paints "as if it generated a new
        // stacking context" — its own in-flow content in the step 3/4/5 order — while its
        // positioned descendants were collected by the enclosing context, so it has no z lists.
        // Appendix E steps 4 and 7.2.1.4: a float and an inline-block (inline-table) paint
        // "as if it created a new stacking context", except that positioned descendants and
        // descendant contexts still belong to the parent context. So their own in-flow content
        // splits into steps 3/4/5 too, with no z lists of their own. Painting them in document
        // order (the old full-paint path) sent their inline boxes through the generic node path,
        // which never draws an inline box's borders (bidi-010a's floats; §8.5).
        bool isAutoZRoot = !isScRoot && (IsStackingItem(node) || PaintsAsPseudoStackingContext(node));
        if (!isScRoot && !isAutoZRoot)
        {
            SplitInFlow();
            return;
        }

        var items = new List<LayoutNode>();
        if (isScRoot) CollectStackingItems(node, items, documentContext: node.Parent is null);
        // OrderBy is stable, so equal z-indices keep document order.
        var negativeZ = items.Where(c => c.GetZIndex() < 0).OrderBy(c => c.GetZIndex()).ToList();
        var nonNegativeZ = items.Where(c => c.GetZIndex() >= 0).OrderBy(c => c.GetZIndex()).ToList();
        foreach (var c in negativeZ) PaintStackingItem(canvas, node, c, viewportWidth);         // step 2

        var savedFloats = _stepFloats;
        var savedInlines = _stepInlines;
        var savedDeferred = _deferredInlines;
        _deferredInlines = null; // subsumed by the step-5 list
        _stepFloats = [];
        _stepInlines = [];
        SplitInFlow();                                                         // step 3
        // Deactivate the collectors BEFORE flushing: painting a float or an inline item runs
        // full-paint paths whose text blocks must draw directly, not re-enqueue mid-iteration.
        var step4Floats = _stepFloats;
        var step5Items = _stepInlines;
        _stepFloats = savedFloats;
        _stepInlines = savedInlines;
        _deferredInlines = savedDeferred;
        foreach (var f in step4Floats) PaintDeferred(canvas, f, () => PaintNode(canvas, f.Node, viewportWidth));                    // step 4
        foreach (var i in step5Items)                                                                                     // step 5
        {
            var contentOnly = !IsInlineLevelContent(i.Node) && IsReplacedWithContent(i.Node);
            if (contentOnly) _replacedContentOnly.Add(i.Node);
            try { PaintDeferred(canvas, i, () => PaintInlineContent(canvas, i.Node, viewportWidth)); }
            finally { _replacedContentOnly.Remove(i.Node); }
        }

        foreach (var c in nonNegativeZ) PaintStackingItem(canvas, node, c, viewportWidth);      // steps 6/7
    }

    private static void PaintStackingItem(SKCanvas canvas, LayoutNode root, LayoutNode item, int viewportWidth)
    {
        if (OwnPosition(item) == PositionType.Fixed) PaintFixedItem(canvas, item, viewportWidth);
        else PaintThroughClippers(canvas, root, item, viewportWidth);
    }


    /// <summary>Paints a stacking item from its stacking-context root under the clip and scroll
    /// offset of every non-'visible' overflow box between the root and the item — the state
    /// the in-flow pass applied inside those boxes, which a root-level paint would otherwise
    /// skip (overflow-003: an abspos square inside a scrolled 'overflow: scroll' box painted
    /// outside it, unclipped and unscrolled). §11.1.1: the clip covers descendants "except
    /// those whose containing block is the viewport or an ancestor of the element", so an
    /// absolutely positioned item passes only through boxes that contain its containing block.
    /// <para>A 'z-index: auto' positioned ancestor between the root and the item (whose
    /// positioned descendants join the root's context, Appendix E) still moves its subtree:
    /// its relative offset (§9.4.3) is replayed here as well, outermost first, interleaved with
    /// the clips in tree order. So is an absolutely positioned ancestor's 'clip: rect()'
    /// (§11.1.2), which clips the box's descendants too; a 'z-index: auto' box with a clip no
    /// longer paints those positioned descendants itself (clipping-009's red abspos child
    /// painted outside its clipped parent).</para></summary>
    private static void PaintThroughClippers(SKCanvas canvas, LayoutNode root, LayoutNode item, int viewportWidth)
    {
        List<(LayoutNode Box, bool Clip, SKRect? CssClip, float Dx, float Dy)>? chain = null;
        var absolute = OwnPosition(item) == PositionType.Absolute;
        LayoutNode? containingBlock = null;
        if (absolute)
            for (var a = item.Parent; a is not null && !ReferenceEquals(a, root); a = a.Parent)
                if (OwnPosition(a) != PositionType.Static) { containingBlock = a; break; }
        float shiftX = 0f, shiftY = 0f;
        for (var a = item.Parent; a is not null && !ReferenceEquals(a, root); a = a.Parent)
        {
            var clips = a.GetOverflow() != OverflowType.Visible
                        && (!absolute || IsSelfOrDescendant(containingBlock, a));
            var aPos = OwnPosition(a);
            var (dx, dy) = aPos == PositionType.Relative ? BoxEngine.RelativeOffset(a) : (0f, 0f);
            // §11.1.2: 'clip' applies only to absolutely positioned elements (fixed included).
            var cssClip = aPos is PositionType.Absolute or PositionType.Fixed ? a.GetClipRect() : null;
            if (!clips && cssClip is null && dx == 0f && dy == 0f) continue;
            (chain ??= []).Add((a, clips, cssClip, dx, dy));
            shiftX += dx;
            shiftY += dy;
        }
        if (chain is null)
        {
            PaintNode(canvas, item, viewportWidth);
            return;
        }
        var hitStart = _hitRegions.Count;
        canvas.Save();
        for (var i = chain.Count - 1; i >= 0; i--)  // outermost first
        {
            var (a, clips, cssClip, dx, dy) = chain[i];
            if (dx != 0f || dy != 0f) canvas.Translate(dx, dy);
            // The 'clip' rectangle is relative to the border box, so it applies before (outside)
            // the box's own overflow clip, as PaintNode orders them.
            if (cssClip is { } cr) canvas.ClipRect(cr);
            if (!clips) continue;
            if (TableEngine.OverflowClipPath(a) is { } tableClip)
                using (tableClip) canvas.ClipPath(tableClip);  // ┬º11.1.1 erratum s.11.1.1b
            else
                canvas.ClipRect(BoxEngine.ScrollportRect(a));
            if (a.ScrollState is { } ss && (ss.NeedsScrollbar || ss.NeedsHorizontalScrollbar))
                canvas.Translate(-ss.ScrollX, -ss.ScrollY);
        }
        PaintNode(canvas, item, viewportWidth);
        canvas.Restore();
        // Hit regions are recorded in layout coordinates; move the ones this subtree made by
        // the relative offsets replayed above (PaintNode does the same for the item's own).
        if (shiftX != 0f || shiftY != 0f)
            for (var i = hitStart; i < _hitRegions.Count; i++)
            {
                var region = _hitRegions[i];
                var box = region.Bounds;
                _hitRegions[i] = region with
                {
                    Bounds = new SKRect(box.Left + shiftX, box.Top + shiftY, box.Right + shiftX, box.Bottom + shiftY)
                };
            }
    }

    private static bool IsSelfOrDescendant(LayoutNode? node, LayoutNode ancestor)
    {
        for (var n = node; n is not null; n = n.Parent)
            if (ReferenceEquals(n, ancestor)) return true;
        return false;
    }

    private static List<DeferredPaint>? _stepFloats;
    private static List<DeferredPaint>? _stepInlines;

    /// <summary>A step-4/5 item with the canvas state it was collected under. The phases paint
    /// from the stacking-context root, outside the clips and translations of the boxes between
    /// it and the item — an 'overflow: hidden' table cell's clip (overflow-applies-to-*), a
    /// scrolled container's offset — so the item replays that state when it finally paints.</summary>
    private readonly record struct DeferredPaint(LayoutNode Node, SKMatrix Matrix, SKRectI DeviceClip);

    private static void Defer(List<DeferredPaint> list, SKCanvas canvas, LayoutNode node)
    {
        foreach (var d in list)
            if (ReferenceEquals(d.Node, node)) return;
        list.Add(new DeferredPaint(node, canvas.TotalMatrix, canvas.DeviceClipBounds));
    }

    private static void PaintDeferred(SKCanvas canvas, DeferredPaint item, Action paint)
        => PaintInState(canvas, item.Matrix, item.DeviceClip, paint);

    private static void PaintDeferred(SKCanvas canvas, DeferredOutline item, Action paint)
        => PaintInState(canvas, item.Matrix, item.DeviceClip, paint);

    private static void PaintInState(SKCanvas canvas, SKMatrix matrix, SKRectI deviceClip, Action paint)
    {
        canvas.Save();
        canvas.ResetMatrix();
        canvas.ClipRect(SKRect.Create(deviceClip.Left, deviceClip.Top,
            deviceClip.Width, deviceClip.Height));
        canvas.SetMatrix(matrix);
        paint();
        canvas.Restore();
    }

    /// <summary>The outlines queued for the stacking context being painted (Appendix E step 10;
    /// <see cref="PaintOutline"/>).</summary>
    private static List<DeferredOutline>? _stepOutlines;

    private readonly record struct DeferredOutline(LayoutNode Node, BoxDimensions Box, SKMatrix Matrix, SKRectI DeviceClip);

    /// <summary>The queued outlines in paint order: a box's own outline goes over those of the
    /// boxes inside it, as in browsers (outline-width-095: the outer box's outline covers the
    /// equal one of its child).</summary>
    private static IEnumerable<DeferredOutline> AncestorsLast(List<DeferredOutline> outlines)
    {
        if (outlines.Count < 2) return outlines;
        // The place of the last outline queued for the box or anything inside it.
        var last = new Dictionary<LayoutNode, int>(ReferenceEqualityComparer.Instance);
        foreach (var o in outlines) last[o.Node] = 0;
        for (var i = 0; i < outlines.Count; i++)
            for (var n = outlines[i].Node; n is not null; n = n.Parent)
                if (last.ContainsKey(n)) last[n] = i;
        int Depth(LayoutNode? n) { var depth = 0; for (; n is not null; n = n.Parent) depth++; return depth; }
        return outlines.OrderBy(o => last[o.Node]).ThenByDescending(o => Depth(o.Node));
    }

    /// <summary>A box that paints an outline phase of its own (Appendix E step 10): the document
    /// root, any stacking context, and a positioned box with 'z-index: auto' (step 8, painted "as
    /// if it generated a new stacking context"). position:fixed included: it is a stacking context
    /// that <see cref="PaintFixedItem"/> paints through PaintNodeInner.</summary>
    private static bool OwnsOutlinePhase(LayoutNode node) =>
        node.Parent is null || OwnPosition(node) == PositionType.Fixed || IsStackingItem(node);

    /// <summary>Appendix E step 10: an outline paints after all of its stacking context's
    /// content, not with its own box's decorations. Painting it in place put span1's 50px white
    /// outline under the red text of the inline after it (outline-layout-002), and an in-flow
    /// block's outline under the float, the inline content and the positioned boxes that follow
    /// it (z-index-020). While a context paints, the outline is queued with the canvas state it
    /// was due under; outside one it paints now (<see cref="PaintFixedItem"/> reaches the fixed
    /// boxes through PaintNodeInner, which opens their phase itself).</summary>
    private static void PaintOutline(SKCanvas canvas, BoxDimensions box, LayoutNode node)
    {
        if (_stepOutlines is not { } pending || node.GetOutlineStyle() == BorderStyle.None
            || node.GetOutlineWidth() <= 0f)
        {
            DrawOutline(canvas, box, node);
            return;
        }
        // Not de-duplicated: an inline split over lines queues one outline per fragment.
        pending.Add(new(node, box, canvas.TotalMatrix, canvas.DeviceClipBounds));
    }

    /// <summary>An in-flow, inline-level box or text run: Appendix-E step-5 content.
    /// Atomic inlines (inline-block/-table/-flex, images) and text are inline-level; so is
    /// display:inline. Everything in-flow that is not inline-level, a float, or positioned is
    /// a step-3 block.</summary>
    private static bool IsInlineLevelContent(LayoutNode n)
        => n.TagName == "#text"
           || n.GetDisplay() is DisplayType.Inline or DisplayType.InlineBlock
               or DisplayType.InlineTable or DisplayType.InlineFlex;

    /// <summary>Appendix-E step 5: paints one collected piece of inline content.
    /// Atomic inlines paint whole; #text and blocks collected for their own text draw their
    /// text runs; an inline box paints its own background/borders over its fragments and then
    /// recurses into inline-level children only — its block children painted at step 3.</summary>
    private static void PaintInlineContent(SKCanvas canvas, LayoutNode node, int viewportWidth)
    {
        if (node.GetDisplay() == DisplayType.None) return;
        // §11.2: 'visibility: hidden' suppresses the box's own background, borders and text.
        // PaintNodeContentBody draws the same line for a box painted whole, but step-5 inline
        // content is collected and painted here, past that check: a hidden inline's red
        // background and its text painted anyway (visibility-005, visibility-applies-to-008,
        // and the reference of position-relative-032, whose hidden spans showed). Descendants
        // are not skipped — one that declares visibility:visible still paints.
        if (node.IsInvisible())
        {
            foreach (var child in node.Children)
            {
                if (child.GetDisplay() == DisplayType.None) continue;
                if (child.GetPosition() == PositionType.Fixed) continue;
                if (IsStackingItem(child)) continue;
                if (child.TagName != "#text" && child.GetFloat() != FloatType.None) continue;
                if (!IsInlineLevelContent(child)) continue;
                PaintInlineContent(canvas, child, viewportWidth);
            }
            return;
        }
        // A generated 'content: url(...)' box is a replaced element too (§12.2): its bitmap
        // paints through PaintNode's replaced-image path, not the text path (content-004).
        if (IsAtomicInlineBox(node) || Layout.BoxEngine.IsReplacedImage(node) || node.TagName is "IMG" or "BR"
            || node.GetPosition() is PositionType.Absolute or PositionType.Fixed
            || node.TagName is "A" or "LABEL" or "BUTTON" or "INPUT" or "SELECT" or "TEXTAREA"
                or "OBJECT" or "IFRAME" or "VIDEO" or "AUDIO" or "SVG" or "CANVAS" or "PROGRESS" or "METER")
        {
            // Elements with dedicated paint paths — hit regions, controls, replaced content —
            // paint whole. A block-in-inline inside an anchor then paints at step 5 rather than
            // step 3: an accepted deviation that keeps links clickable.
            PaintNode(canvas, node, viewportWidth);
            return;
        }

        bool isBlockWithOwnText = !IsInlineLevelContent(node) && node.TagName != "#text";
        if (isBlockWithOwnText)
        {
            // A step-3 block collected for its own text: the background/borders painted in the
            // block pass; only the text runs belong here.
            DrawNodeText(canvas, node);
            return;
        }

        // An inline box: own background/borders/text, then inline-level children only.
        if (PaintInlineBoxOwnContent(canvas, node))
            return; // the per-line fragments carried the whole subtree's text (old early-return)
        foreach (var child in node.Children)
        {
            if (child.GetDisplay() == DisplayType.None) continue;
            if (child.GetPosition() == PositionType.Fixed) continue;
            if (IsStackingItem(child)) continue;               // z passes own it
            if (child.TagName != "#text" && child.GetFloat() != FloatType.None) continue; // step 4
            if (!IsInlineLevelContent(child)) continue;        // step 3 painted it
            PaintInlineContent(canvas, child, viewportWidth);
        }
    }

    /// <summary>The text of one of an inline box's line fragments, in the style it has on its line.</summary>
    private static void DrawFragmentText(SKCanvas canvas, LayoutNode node, int index, string text, SKRect rect, float gap)
    {
        var look = node.LookOfFragment(index);
        using var font = TextMeasure.CreateFont(look);
        using var paint = new SKPaint { Color = look.GetColor(), IsAntialias = true };
        DrawWrappedText(canvas, look, text, rect.Left, rect.Top, SliceWidth(look, text, font, rect.Width), font, paint, lineAligned: true, wordGap: gap);
    }

    /// <summary>An inline box's own painting: background over the padding box (or per-line
    /// fragments), borders where the fragments carry them, and its own text run. Returns true
    /// when per-line fragments were drawn — they carry the text of the whole inline subtree,
    /// so the caller must not recurse into the (differently-boxed) text children.</summary>
    private static bool PaintInlineBoxOwnContent(SKCanvas canvas, LayoutNode node)
    {
        var bgColor = node.GetBackgroundColor();
        var look = node.LookOfFragment((node.InlineFragments?.Count ?? 1) - 1);
        using var paint = new SKPaint { Color = look.GetColor(), IsAntialias = true };
        using var font = TextMeasure.CreateFont(look);
        // Anonymous boxes (synthesized text, markers) resolve their styles from the element
        // that produced them — painting "their" borders would paint the HOST's border as an
        // inner ring (content-white-space-001's bordered div around a :before).
        var isElement = !node.TagName.StartsWith('#');
        // §12.1: a ::before/::after box is not anonymous — the parser resets its borrowed
        // geometry to the initial values and then applies its own declarations, so its borders,
        // background and outline are its own ('div:before { border-style: solid }' paints a
        // medium border in the box's colour, before/after-inheritable-002).
        var paintsOwnBorders = isElement || Layout.BoxEngine.IsBeforeAfterBox(node);
        // §9.2.1.1 / §6.2.1: an anonymous #text box takes the INITIAL value for every
        // non-inherited property — its background is transparent, not the host's. The host's
        // colour painted here covered each fragment's content area, wiping the block's
        // background image under every text run (c548-ln-ht-003). A §9.2.1.1 block-in-inline
        // piece's text keeps the legacy paint: no path paints the piece's own background behind
        // its content yet, and the piece is the continuation of the same inline box.
        // The ::first-letter box owns its (reset, then declared) background (§5.12.2).
        var paintsOwnBackground = paintsOwnBorders || node.TagName is "#pseudo-marker" or "#pseudo-first-letter" ||
                                  node.Parent?.SplitFrom is not null;
        // §14.2: a boxless inline wrapper's BACKGROUND paints over each line fragment's padding
        // box too — it was never painted, so an inline whose content is another inline showed
        // no background at all, not even under its child's margin (inline-formatting-context-002:
        // the black stripe left of 'Filler Text').
        var wrapperBackground = paintsOwnBorders && bgColor != SKColors.Transparent &&
                                node.InlineFragmentBoxes is { Count: > 0 };
        if (wrapperBackground)
        {
            using var wrapperBg = new SKPaint { Color = bgColor };
            foreach (var wrapperBox in node.InlineFragmentBoxes!)
            {
                canvas.DrawRect(wrapperBox.PaddingBox, wrapperBg);
                DrawBackgroundImageIn(canvas, node, wrapperBox.PaddingBox);
            }
        }
        // §8.4/§8.6: a boxless inline wrapper's borders paint per line from the fragments line
        // layout assembled (side masks included) — this is the only border geometry a wrapper
        // has, since its painted geometry lives in its content rather than its own Box.
        if (paintsOwnBorders)
            foreach (var wrapperBox in node.InlineFragmentBoxes ?? [])
                DrawBorders(canvas, wrapperBox, node);
        // An inline element is a hit target over its own fragments (its cursor, §18.1, and
        // the innermost element for pointer events); anonymous boxes belong to their host.
        var hitTarget = isElement && !node.GetPointerEventsNone();
        if (hitTarget)
            foreach (var wrapperBox in node.InlineFragmentBoxes ?? [])
                _hitRegions.Add(CursorRegion(wrapperBox.BorderBox, node, nodeKey: node.NodeKey));
        if (node.InlineFragments is { Count: > 1 } fragments)
        {
            // §8.4: an inline box split over lines paints its left border at the FIRST fragment's
            // left, the right border at the LAST fragment's right, and the top/bottom borders on
            // EVERY fragment (a fragment's join sides stay empty). Zero-width sides are skipped
            // inside DrawBorderSide, so masking through the Border edges is the whole rule.
            // Anonymous boxes (#text) resolve styles from their parent element: they have no
            // padding or border of their own (taking the parent's 3em padding spread each line's
            // background over the line above it, background-root-017-ref).
            var fragPadding = paintsOwnBorders ? node.GetPadding(0, 0, node.GetFontSize()) : default;
            var fragBorder = paintsOwnBorders ? node.GetBorderWidth() : default;
            // §9.10 / §8.4: the split sides are the box's START and END, and 'direction: rtl'
            // puts the start on the right — so a fragment split of an RTL inline draws its
            // 'border-right' on the FIRST fragment and its 'border-left' on the last.
            // Reversed, rtl-borders-001's first line showed the blue left border and its last
            // line the orange right one, the opposite of both the assert and every browser.
            var rtlSplit = node.GetDirection() == "rtl";
            // The join sides carry no PADDING either: line 1 of a split padded span ends at its
            // text and line 2 starts at its text (inline-formatting-context-022 drew both join
            // sides 1em too wide). The background covers each fragment's padding box (§14.2).
            BoxDimensions FragmentBox(int fi, SKRect area) => new()
            {
                ContentBox = area,
                Padding = new EdgeSizes
                {
                    Top = fragPadding.Top,
                    Bottom = fragPadding.Bottom,
                    Left = fi == 0 ? fragPadding.Left : 0f,
                    Right = fi == fragments.Count - 1 ? fragPadding.Right : 0f,
                },
                Border = new EdgeSizes
                {
                    Top = fragBorder.Top,
                    Bottom = fragBorder.Bottom,
                    Left = (rtlSplit ? fi == fragments.Count - 1 : fi == 0) ? fragBorder.Left : 0f,
                    Right = (rtlSplit ? fi == 0 : fi == fragments.Count - 1) ? fragBorder.Right : 0f,
                },
            };
            for (var fi = 0; fi < fragments.Count; fi++)
            {
                var (rect, text, gap) = fragments[fi];
                if (hitTarget) _hitRegions.Add(CursorRegion(rect, node, nodeKey: node.NodeKey));
                var box = FragmentBox(fi, BoxEngine.InlineContentArea(node.LookOfFragment(fi), rect));
                if (paintsOwnBackground && bgColor != SKColors.Transparent)
                {
                    using var fragBg = new SKPaint { Color = bgColor };
                    canvas.DrawRect(box.PaddingBox, fragBg);
                }
                // §14.2: the background image positions and repeats against each fragment's
                // padding box, like the colour (the inline box has no block decoration pass).
                if (paintsOwnBorders) DrawBackgroundImageIn(canvas, node, box.PaddingBox);
                DrawBorders(canvas, box, node);
                DrawFragmentText(canvas, node, fi, text, rect, gap);
            }
            // §18.4: an inline element's outline is drawn around each line fragment (the
            // UA may also draw the union; per-fragment is the common rendering).
            if (paintsOwnBorders)
                for (var fi = 0; fi < fragments.Count; fi++)
                    PaintOutline(canvas, FragmentBox(fi, BoxEngine.InlineContentArea(node.LookOfFragment(fi), fragments[fi].Rect)), node);
            return true;
        }
        var decorated = string.IsNullOrEmpty(node.DisplayText) ? node.Box : BoxEngine.InlineContentArea(look, node.Box);
        if (paintsOwnBackground && bgColor != SKColors.Transparent && !wrapperBackground)
        {
            using var bgPaint = new SKPaint { Color = bgColor };
            canvas.DrawRect(decorated.PaddingBox, bgPaint);
        }
        // §14.2: an inline element's background image covers the padding box it was laid out
        // over; anonymous #text boxes resolve their host's style but paint no background of
        // their own (as with borders).
        if (paintsOwnBorders && !wrapperBackground) DrawBackgroundImageIn(canvas, node, decorated.PaddingBox);
        if (hitTarget && !node.Box.BorderBox.IsEmpty)
            _hitRegions.Add(CursorRegion(node.Box.BorderBox, node, nodeKey: node.NodeKey));
        // §8.4: the borders of an unsplit inline box paint around its border box — the box the
        // line layout recorded (borders were laid out but never painted: a 90px border on
        // display:inline painted nothing, border-width-applies-to-008). A boxless inline wrapper
        // (its geometry lives in its fragments) carries zero Border edges and paints nothing here.
        DrawBorders(canvas, decorated, node);
        // An element holding only a space has no text of its own, yet the line gave it that space
        // and the block's underline goes on under it (§16.3.1, c543-txt-decor-000).
        if (!string.IsNullOrEmpty(node.DisplayText) || isElement && node.InlineFragments is [{ Text: " " }])
        {
            // Line-positioned rect (see the generic inline path): no re-alignment, and the
            // FRAGMENT text — the laid-out slice with the §16.6.1 line-start strip applied —
            // not the raw RenderedText an XML-served document still carries.
            var paintedText = node.InlineFragments is { Count: > 0 } fs ? fs[^1].Text : node.RenderedText();
            if (!TryPaintCounterBullet(canvas, node, font, paint))
                DrawWrappedText(canvas, look, paintedText,
                    node.Box.ContentBox.Left, node.Box.ContentBox.Top,
                    node.InlineFragments is { Count: > 0 } ? SliceWidth(look, paintedText, font, node.Box.ContentBox.Width) : node.Box.ContentBox.Width,
                    font, paint, lineAligned: true, wordGap: node.InlineFragments is { Count: > 0 } gs ? gs[^1].WordGap : 0f);
        }
        // §18.4 outlines apply to inline elements too (outline-pseudo-selector-002's hovered
        // span): around the unsplit border box, or each fragment a boxless wrapper assembled.
        if (paintsOwnBorders)
        {
            if (node.InlineFragmentBoxes is { Count: > 0 } wrapperBoxes)
                foreach (var wrapperBox in wrapperBoxes) PaintOutline(canvas, wrapperBox, node);
            else if (!node.Box.BorderBox.IsEmpty)
                PaintOutline(canvas, decorated, node);
        }
        return false;
    }

    // -------------------------------------------------------------------------
    // Anchor
    // -------------------------------------------------------------------------

    private static void PaintAnchor(SKCanvas canvas, LayoutNode node, int viewportWidth)
    {
        // A piece of an anchor broken around a block (§9.2.1.1) is a clone without attributes:
        // it links through the anchor it was split from.
        var link = SplitLink(node) ?? node;
        _hitRegions.Add(CursorRegion(node.Box.BorderBox, node, link.Href, link.NodeKey));

        // An inline link is an ordinary inline box (§8.4, §14.2): its background and borders
        // paint under its text — per line fragment when it was split over lines. The dedicated
        // link path used to skip them, so 'a:hover { background-color: green }' painted
        // nothing (dynamic-pseudo-classes-000). Block-level links got theirs in the block pass.
        if (node.GetDisplay() == DisplayType.Inline && !node.IsInvisible())
        {
            var background = node.GetBackgroundColor();
            if (background != SKColors.Transparent)
            {
                using var backgroundPaint = new SKPaint { Color = background };
                if (node.InlineFragments is { Count: > 1 } fragments)
                    foreach (var (rect, _, _) in fragments) canvas.DrawRect(rect, backgroundPaint);
                else if (!node.Box.PaddingBox.IsEmpty)
                    canvas.DrawRect(node.Box.PaddingBox, backgroundPaint);
            }
            DrawBorders(canvas, node.Box, node);
        }

        if (!string.IsNullOrEmpty(node.DisplayText))
        {
            var box = node.Box;
            using var font = TextMeasure.CreateFont(node);
            using var paint = new SKPaint { Color = node.GetColor(), IsAntialias = true };
            // A link over several lines paints each line's own slice where layout put it, like any
            // inline box; wrapping the whole text again inside their union started line 1 at the
            // left edge of line 2.
            if (node.GetDisplay() == DisplayType.Inline && node.InlineFragments is { Count: > 0 } slices)
            {
                foreach (var (rect, text, gap) in slices)
                    DrawWrappedText(canvas, node, text, rect.Left, rect.Top, SliceWidth(node, text, font, rect.Width),
                                    font, paint, lineAligned: true, wordGap: gap);
                if (!box.BorderBox.IsEmpty) PaintOutline(canvas, box, node);
                return;
            }
            // A one-line inline anchor has already been measured by layout. Allow a small
            // floating-point margin so the painter does not wrap its final word into the next
            // table row when both measurements sit on the same pixel boundary.
            var lineHeight = node.GetLineHeight(node.GetFontSize());
            var paintWidth = box.ContentBox.Height <= lineHeight + 0.5f
                ? SliceWidth(node, node.RenderedText(), font, box.ContentBox.Width) + 1f : box.ContentBox.Width;
            DrawWrappedText(canvas, node, node.RenderedText(), box.ContentBox.Left, box.ContentBox.Top,
                            paintWidth, font, paint, lineAligned: true);
            if (!box.BorderBox.IsEmpty) PaintOutline(canvas, box, node);
            return;
        }

        // The box of a link around other elements lies in its line fragments (active-selector-002's
        // '<a><span>'); its own Box is empty.
        if (node.GetDisplay() == DisplayType.Inline && !node.IsInvisible() && node.Box.BorderBox.IsEmpty)
            PaintWrapperFragments(canvas, node);
        // Anchor wraps child nodes (e.g. #TEXT created by parser for mixed content)
        PaintChildrenSorted(canvas, node, viewportWidth);
        // §18.4: a focused link's 'a:focus { outline: ... }' (outline-pseudo-selector-001).
        if (!node.Box.BorderBox.IsEmpty) PaintOutline(canvas, node.Box, node);
    }

    /// <summary>The link a split piece or hoisted block belongs to: the nearest anchor with an
    /// href among the inlines it was broken out of and their ancestors, or null.</summary>
    private static LayoutNode? SplitLink(LayoutNode node)
    {
        for (var n = node.SplitFrom; n is not null; n = n.SplitFrom ?? n.Parent)
            if (n.TagName == "A" && n.Href is not null) return n;
        return null;
    }

    // -------------------------------------------------------------------------
    // Image
    // -------------------------------------------------------------------------

    private static void PaintImage(SKCanvas canvas, LayoutNode node)
    {
        var destRect = node.Box.ContentBox;

        if (node.Image != null)
        {
            canvas.DrawBitmap(node.Image, destRect);
        }
        else if (node.Vector is { } vector)
        {
            // A vector image is drawn into its used content box: its viewport is that box
            // (CSS 2.1 §10.3.2 sized it), rasterized at device size.
            if (destRect.Width > 0 && destRect.Height > 0)
                canvas.DrawBitmap(vector.Rasterize(destRect.Width, destRect.Height), destRect);
        }
        else
        {
            using var borderPaint = new SKPaint { Color = SKColors.Gray, Style = SKPaintStyle.Stroke, StrokeWidth = 1 };
            canvas.DrawRect(destRect, borderPaint);

            if (!string.IsNullOrEmpty(node.Alt))
            {
                using var altPaint = new SKPaint { Color = SKColors.Gray, IsAntialias = true };
                using var altFont = new SKFont { Size = 12 };
                canvas.DrawText(node.Alt, destRect.Left + 4, destRect.Top + 14, SKTextAlign.Left, altFont, altPaint);
            }
        }
    }

    // -------------------------------------------------------------------------
    // Media (audio / video)
    // -------------------------------------------------------------------------

    /// <summary>The poster image of a media element: the parse-time fetch when the attribute was
    /// present in the markup, or a lazily resolved one when the poster was assigned through the
    /// DOM after load (the same lazily-fetched pattern the background painter uses; the session
    /// image cache means one request per URL, and a reload reruns this).
    /// </summary>
    private static SKBitmap? Poster(LayoutNode node)
    {
        if (node.Image is not null) return node.Image;
        if (node.Attributes.GetValueOrDefault("poster") is not { Length: > 0 } poster) return null;
        return Lite.Network.ResourceLoader.FetchImage(poster, node.DocumentState?.BaseUrl, node.DocumentState?.Session);
    }

    /// <summary>Whether a media element has a resource to present at all: an <c>src</c>, a picked
    /// <c>&lt;source&gt;</c> child (the parser records the resolved URL), or a poster.</summary>
    private static bool PresentsMediaResource(LayoutNode node) =>
        node.Attributes.GetValueOrDefault("_currentSrc") is { Length: > 0 } ||
        node.Attributes.GetValueOrDefault("src") is { Length: > 0 } ||
        node.Attributes.GetValueOrDefault("poster") is { Length: > 0 } ||
        node.Children.Any(static c => c.TagName is "SOURCE" or "TRACK");

    /// <summary>Paints an &lt;audio&gt;/&lt;video&gt; element: a video frame/poster (or a black box),
    /// then a controls overlay (play/pause glyph + progress bar + time) when <c>controls</c> is set.
    /// The progress reflects the backend's live currentTime/duration.</summary>
    private static void PaintMedia(SKCanvas canvas, LayoutNode node)
    {
        var box = node.Box.ContentBox;
        bool isVideo = node.TagName == "VIDEO";

        if (isVideo)
        {
            // Decoded frame (real backend) → poster image → black letterbox. The letterbox is
            // only for an element that actually has something to present: HTML §4.8.6 makes a
            // media element with neither an src, a picked <source> child nor a poster
            // "represent nothing", and a replaced element that represents nothing paints
            // nothing — a bare <video> is transparent, not black (video_content_text/image,
            // video_dynamic_poster_*).
            var frame = node.Media?.CurrentFrame ?? Poster(node);
            if (frame is not null)
                canvas.DrawBitmap(frame, box);
            else if (PresentsMediaResource(node))
            {
                using var bg = new SKPaint { Color = new SKColor(20, 20, 20) };
                canvas.DrawRect(box, bg);
            }
        }

        if (!node.Attributes.ContainsKey("controls")) return;

        // ---- controls bar ----
        float barH = Math.Min(40f, box.Height);
        var bar = new SKRect(box.Left, box.Bottom - barH, box.Right, box.Bottom);
        using (var barPaint = new SKPaint { Color = new SKColor(0, 0, 0, isVideo ? (byte)150 : (byte)235) })
            canvas.DrawRect(bar, barPaint);

        var cur = node.Media?.CurrentTime ?? 0;
        var dur = node.Media?.Duration ?? 0;
        bool paused = node.Media?.Paused ?? true;

        // Play/pause glyph at the left.
        float pad = 10f, glyph = 14f;
        float gx = bar.Left + pad, gy = bar.MidY;
        using (var fg = new SKPaint { Color = SKColors.White, IsAntialias = true })
        {
            if (paused)
            {
                using var path = new SKPath();
                path.MoveTo(gx, gy - glyph / 2);
                path.LineTo(gx, gy + glyph / 2);
                path.LineTo(gx + glyph * 0.85f, gy);
                path.Close();
                canvas.DrawPath(path, fg);
            }
            else
            {
                canvas.DrawRect(gx, gy - glyph / 2, glyph * 0.32f, glyph, fg);
                canvas.DrawRect(gx + glyph * 0.55f, gy - glyph / 2, glyph * 0.32f, glyph, fg);
            }
        }

        // Time label at the right.
        using var timeFont = new SKFont { Size = 11 };
        using var timePaint = new SKPaint { Color = SKColors.White, IsAntialias = true };
        var label = $"{FormatTime(cur)} / {FormatTime(dur)}";
        float labelW = timeFont.MeasureText(label);
        canvas.DrawText(label, bar.Right - pad - labelW, bar.MidY + 4, SKTextAlign.Left, timeFont, timePaint);

        // Progress track + fill between the glyph and the time label.
        float trackLeft = gx + glyph + pad;
        float trackRight = bar.Right - pad - labelW - pad;
        if (trackRight > trackLeft)
        {
            float ty = bar.MidY, th = 4f;
            using var track = new SKPaint { Color = new SKColor(255, 255, 255, 70), IsAntialias = true };
            canvas.DrawRoundRect(trackLeft, ty - th / 2, trackRight - trackLeft, th, 2, 2, track);
            float ratio = dur > 0 ? (float)Math.Clamp(cur / dur, 0, 1) : 0f;
            using var fill = new SKPaint { Color = new SKColor(0, 150, 255), IsAntialias = true };
            canvas.DrawRoundRect(trackLeft, ty - th / 2, (trackRight - trackLeft) * ratio, th, 2, 2, fill);
        }

        // Hit region toggles play/pause (the whole bar) so the controls work in the live window.
        _hitRegions.Add(new HitRegion(bar, CursorType.Pointer, NodeKey: node.NodeKey, InputAction: InputAction.MediaToggle));
    }

    private static string FormatTime(double seconds)
    {
        if (double.IsNaN(seconds) || seconds < 0) seconds = 0;
        int total = (int)Math.Floor(seconds);
        return $"{total / 60}:{total % 60:00}";
    }

    // -------------------------------------------------------------------------
    // Iframe (nested browsing context)
    // -------------------------------------------------------------------------

    /// <summary>Paints an &lt;iframe&gt;'s content: the child Page rendered
    /// into a sub-bitmap sized to the content box and clipped into place. The nested DrawToBitmap
    /// resets the shared paint statics, so they're snapshotted and restored around it.</summary>
    private static void PaintIframe(SKCanvas canvas, LayoutNode node)
    {
        var page = node.ChildPage;
        if (page is null) return;
        var content = node.Box.ContentBox;
        int cw = Math.Max(1, (int)Math.Round(content.Width));
        int ch = Math.Max(1, (int)Math.Round(content.Height));
        // The child page's viewport state must match the frame box it paints into: left at its
        // default 0, DrawScrollbar saw ContentHeight (8px of collapsed body margins) exceed the
        // "viewport" and painted a phantom thumb into every frame (absolute-replaced-height-*).
        page.Viewport.ViewportHeight = ch;

        // Snapshot the parent's paint statics — the recursive DrawToBitmap clobbers them.
        var savedHit = _hitRegions;
        var savedScrollY = _viewportScrollY;
        var savedH = _viewportHeight;
        var savedW = _viewportWidth;
        var savedSelect = new Dictionary<int, int>(SelectOptionMap);
        var savedDropdown = _pendingDropdown;

        SKBitmap childBmp;
        List<HitRegion> childRegions;
        try
        {
            childBmp = DrawToBitmap(cw, ch, page.Root, page.Viewport, _renderScale, nested: true);
            childRegions = _hitRegions.ToList();
        }
        finally
        {
            _hitRegions = savedHit;
            _viewportScrollY = savedScrollY;
            _viewportHeight = savedH;
            _viewportWidth = savedW;
            _pendingDropdown = savedDropdown;
            SelectOptionMap.Clear();
            foreach (var (k, v) in savedSelect) SelectOptionMap[k] = v;
        }

        using (childBmp)
        {
            canvas.Save();
            canvas.ClipRect(content);
            // The child rasterizes at the same device scale as this canvas, so its bitmap holds
            // scale× cw×ch device pixels: draw it into the frame's CSS box and the scaled canvas
            // maps it 1:1 onto device pixels (at scale 1 this is the natural-size draw).
            canvas.DrawBitmap(childBmp, new SKRect(content.Left, content.Top, content.Left + cw, content.Top + ch));
            canvas.Restore();
        }
        foreach (var region in childRegions)
        {
            var left = Math.Max(content.Left, content.Left + region.Bounds.Left);
            var top = Math.Max(content.Top, content.Top + region.Bounds.Top - page.Viewport.ScrollY);
            var right = Math.Min(content.Right, content.Left + region.Bounds.Right);
            var bottom = Math.Min(content.Bottom, content.Top + region.Bounds.Bottom - page.Viewport.ScrollY);
            if (right <= left || bottom <= top) continue;
            _hitRegions.Add(region with
            {
                Bounds = new SKRect(left, top, right, bottom),
                OwnerPage = region.OwnerPage ?? page,
                OwnerOffsetX = content.Left + region.OwnerOffsetX,
                OwnerOffsetY = content.Top - page.Viewport.ScrollY + region.OwnerOffsetY,
            });
        }
    }

    // -------------------------------------------------------------------------
    // Input
    // -------------------------------------------------------------------------

    /// <summary>A text control's text colour: the 'color' declared on the control itself (an author,
    /// user or dynamic rule — focus-selector-001's 'textarea:focus { color: green }'), else the
    /// UA's field text black; a control does not take the page's inherited text colour.</summary>
    private static SKColor ControlTextColor(LayoutNode node) =>
        node.TryResolveStyle("color", out var own) && own.Trim() is { Length: > 0 } value &&
        !value.Equals("inherit", StringComparison.OrdinalIgnoreCase) ? node.GetColor() : SKColors.Black;

    private static void PaintInput(SKCanvas canvas, LayoutNode node)
    {
        var rect = node.Box.ContentBox;
        var inputType = node.Attributes.TryGetValue("type", out var t) ? t.ToLowerInvariant() : "text";

        switch (inputType)
        {
            case "submit":
            case "reset":
            case "button":
            case "image":
                PaintButton(canvas, node);
                return;
            case "checkbox":
                PaintCheckbox(canvas, node, rect);
                return;
            case "radio":
                PaintRadio(canvas, node, rect);
                return;
            case "range":
                PaintRange(canvas, node, rect);
                return;
            case "file":
                PaintFileInput(canvas, node, rect);
                return;
        }

        // Text-like inputs: text, password, number, email, etc.
        var isFocused = FormState.FocusedInput == node.NodeKey;
        var isPassword = inputType == "password";

        PaintTextControlFace(canvas, node, rect, isFocused);

        node.Attributes.TryGetValue("value", out var defaultVal);
        var text = FormState.GetTextValue(node.NodeKey, defaultVal);
        var displayText = isPassword && !string.IsNullOrEmpty(text)
            ? new string('\u2022', text.Length)
            : text;

        if (string.IsNullOrEmpty(text) && node.Attributes.TryGetValue("placeholder", out var ph))
        {
            using var phPaint = new SKPaint { Color = new SKColor(170, 170, 170), IsAntialias = true };
            using var phFont = TextMeasure.CreateFont(node);
            canvas.DrawText(ph, rect.Left + 4, rect.MidY + phFont.Size * 0.35f, SKTextAlign.Left, phFont, phPaint);
        }
        else if (!string.IsNullOrEmpty(displayText))
        {
            using var textPaint = new SKPaint { Color = ControlTextColor(node), IsAntialias = true };
            using var textFont = TextMeasure.CreateFont(node);
            canvas.DrawText(displayText, rect.Left + 4, rect.MidY + textFont.Size * 0.35f, SKTextAlign.Left, textFont, textPaint);
        }

        // Number input: draw up/down arrows with separate hit regions
        if (inputType == "number")
        {
            var arrowW = 16f;
            var arrowX = rect.Right - arrowW;

            // Divider line
            using var divPaint = new SKPaint { Color = new SKColor(200, 200, 200), StrokeWidth = 1 };
            canvas.DrawLine(arrowX, rect.Top, arrowX, rect.Bottom, divPaint);
            canvas.DrawLine(arrowX, rect.MidY, rect.Right, rect.MidY, divPaint);

            using var arrowPaint = new SKPaint { Color = new SKColor(100, 100, 100), IsAntialias = true, Style = SKPaintStyle.Fill };
            // Up arrow
            var upPath = new SKPath();
            upPath.MoveTo(arrowX + 4, rect.MidY - 2);
            upPath.LineTo(arrowX + arrowW - 4, rect.MidY - 2);
            upPath.LineTo(arrowX + arrowW / 2f, rect.Top + 3);
            upPath.Close();
            canvas.DrawPath(upPath, arrowPaint);
            // Down arrow
            var downPath = new SKPath();
            downPath.MoveTo(arrowX + 4, rect.MidY + 2);
            downPath.LineTo(arrowX + arrowW - 4, rect.MidY + 2);
            downPath.LineTo(arrowX + arrowW / 2f, rect.Bottom - 3);
            downPath.Close();
            canvas.DrawPath(downPath, arrowPaint);

            // Hit regions: up arrow, down arrow (added before the text input region so they take priority)
            var upRect = new SKRect(arrowX, rect.Top, rect.Right, rect.MidY);
            var downRect = new SKRect(arrowX, rect.MidY, rect.Right, rect.Bottom);
            _hitRegions.Add(new HitRegion(upRect, CursorType.Pointer, NodeKey: node.NodeKey, InputAction: InputAction.NumberUp));
            _hitRegions.Add(new HitRegion(downRect, CursorType.Pointer, NodeKey: node.NodeKey, InputAction: InputAction.NumberDown));
        }

        if (isFocused)
        {
            using var caretFont = TextMeasure.CreateFont(node);
            var caretX = rect.Left + 4 + caretFont.MeasureText(displayText ?? "");
            using var caretPaint = new SKPaint { Color = SKColors.Black, StrokeWidth = 1 };
            canvas.DrawLine(caretX, rect.Top + 3, caretX, rect.Bottom - 3, caretPaint);
        }

        var textHitRect = inputType == "number"
            ? new SKRect(rect.Left, rect.Top, rect.Right - 16f, rect.Bottom)
            : rect;
        _hitRegions.Add(new HitRegion(textHitRect, CursorType.Text, NodeKey: node.NodeKey, InputAction: InputAction.TextInput));
    }

    private static void PaintCheckbox(SKCanvas canvas, LayoutNode node, SKRect rect)
    {
        using var bgPaint = new SKPaint { Color = SKColors.White };
        canvas.DrawRect(rect, bgPaint);

        using var borderPaint = new SKPaint { Color = new SKColor(150, 150, 150), Style = SKPaintStyle.Stroke, StrokeWidth = 1, IsAntialias = true };
        canvas.DrawRect(rect, borderPaint);

        var defaultChecked = node.Attributes.ContainsKey("checked");
        if (FormState.IsChecked(node.NodeKey, defaultChecked))
        {
            using var checkPaint = new SKPaint { Color = SKColors.Black, StrokeWidth = 1.5f, IsAntialias = true, Style = SKPaintStyle.Stroke };
            canvas.DrawLine(rect.Left + 2, rect.MidY, rect.MidX - 1, rect.Bottom - 3, checkPaint);
            canvas.DrawLine(rect.MidX - 1, rect.Bottom - 3, rect.Right - 2, rect.Top + 3, checkPaint);
        }

        _hitRegions.Add(new HitRegion(rect, CursorType.Pointer, NodeKey: node.NodeKey, InputAction: InputAction.Checkbox));
    }

    private static void PaintRadio(SKCanvas canvas, LayoutNode node, SKRect rect)
    {
        // Register in radio group
        var groupName = node.Attributes.GetValueOrDefault("name", "default");
        FormState.RegisterRadio(node.NodeKey, groupName);

        var cx = rect.MidX;
        var cy = rect.MidY;
        var radius = Math.Min(rect.Width, rect.Height) / 2f;

        using var bgPaint = new SKPaint { Color = SKColors.White, IsAntialias = true };
        canvas.DrawCircle(cx, cy, radius, bgPaint);

        using var borderPaint = new SKPaint { Color = new SKColor(150, 150, 150), Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, IsAntialias = true };
        canvas.DrawCircle(cx, cy, radius, borderPaint);

        var defaultChecked = node.Attributes.ContainsKey("checked");
        if (FormState.IsChecked(node.NodeKey, defaultChecked))
        {
            using var dotPaint = new SKPaint { Color = new SKColor(0, 120, 215), IsAntialias = true };
            canvas.DrawCircle(cx, cy, radius * 0.45f, dotPaint);
        }

        _hitRegions.Add(new HitRegion(rect, CursorType.Pointer, NodeKey: node.NodeKey, InputAction: InputAction.Radio));
    }

    private static void PaintRange(SKCanvas canvas, LayoutNode node, SKRect rect)
    {
        // Track
        var trackY = rect.MidY;
        var trackH = 4f;
        using var trackPaint = new SKPaint { Color = new SKColor(200, 200, 200), IsAntialias = true };
        canvas.DrawRoundRect(rect.Left, trackY - trackH / 2, rect.Width, trackH, 2, 2, trackPaint);

        // Thumb position based on value (use FormState if available, else attribute)
        node.Attributes.TryGetValue("min", out var minStr);
        node.Attributes.TryGetValue("max", out var maxStr);
        node.Attributes.TryGetValue("value", out var valStr);
        float.TryParse(minStr ?? "0", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var min);
        float.TryParse(maxStr ?? "100", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var max);

        var currentVal = FormState.GetTextValue(node.NodeKey, valStr ?? "50");
        float.TryParse(currentVal, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var val);
        val = Math.Clamp(val, min, max);
        var ratio = max > min ? (val - min) / (max - min) : 0.5f;
        var thumbX = rect.Left + ratio * rect.Width;

        // Filled portion
        using var fillPaint = new SKPaint { Color = new SKColor(0, 120, 215), IsAntialias = true };
        canvas.DrawRoundRect(rect.Left, trackY - trackH / 2, thumbX - rect.Left, trackH, 2, 2, fillPaint);

        // Thumb
        using var thumbPaint = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var thumbBorder = new SKPaint { Color = new SKColor(0, 120, 215), Style = SKPaintStyle.Stroke, StrokeWidth = 2, IsAntialias = true };
        canvas.DrawCircle(thumbX, trackY, 7, thumbPaint);
        canvas.DrawCircle(thumbX, trackY, 7, thumbBorder);

        _hitRegions.Add(new HitRegion(rect, CursorType.Pointer, NodeKey: node.NodeKey, InputAction: InputAction.Range));
    }

    /// <summary>&lt;input type=file&gt;: a "Choose File" button plus the chosen filename(s) summary.</summary>
    private static void PaintFileInput(SKCanvas canvas, LayoutNode node, SKRect rect)
    {
        var btnW = 90f;
        var btnRect = new SKRect(rect.Left, rect.Top, rect.Left + Math.Min(btnW, rect.Width), rect.Bottom);

        using var btnBg = new SKPaint { Color = new SKColor(0xE1, 0xE1, 0xE1), IsAntialias = true };
        canvas.DrawRect(btnRect, btnBg);
        using var btnBorder = new SKPaint { Color = new SKColor(0x9A, 0x9A, 0x9A), Style = SKPaintStyle.Stroke, StrokeWidth = 1, IsAntialias = true };
        canvas.DrawRect(btnRect, btnBorder);

        using var textPaint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        using var font = new SKFont { Size = 12 };
        canvas.DrawText("Choose File", btnRect.Left + 6, btnRect.MidY + 4, SKTextAlign.Left, font, textPaint);

        var files = FormState.GetFiles(node.NodeKey);
        var label = files.Count == 0 ? "No file chosen"
            : files.Count == 1 ? files[0].Name
            : $"{files.Count} files";
        using var labelPaint = new SKPaint { Color = new SKColor(0x40, 0x40, 0x40), IsAntialias = true };
        canvas.DrawText(label, btnRect.Right + 8, rect.MidY + 4, SKTextAlign.Left, font, labelPaint);

        _hitRegions.Add(new HitRegion(btnRect, CursorType.Pointer, NodeKey: node.NodeKey, InputAction: InputAction.FileOpen));
    }

    private static float ParseAttrFloat(LayoutNode node, string name, float fallback)
    {
        if (node.Attributes.TryGetValue(name, out var s) &&
            float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v))
            return v;
        return fallback;
    }

    /// <summary>HTMLProgressElement: a track with a determinate filled portion (value/max).
    /// A progress with no <c>value</c> attribute is indeterminate and paints only the track.</summary>
    private static void PaintProgress(SKCanvas canvas, LayoutNode node)
    {
        var rect = node.Box.ContentBox;
        var track = new SKColor(0xC8, 0xC8, 0xC8);
        var fill = new SKColor(0x00, 0x78, 0xD7);

        using var trackPaint = new SKPaint { Color = track, IsAntialias = false };
        canvas.DrawRect(rect, trackPaint);

        // Indeterminate when there is no value attribute (the bar position is unknown).
        if (!node.Attributes.ContainsKey("value")) return;

        var max = ParseAttrFloat(node, "max", 1f);
        if (max <= 0) max = 1f;
        var value = Math.Clamp(ParseAttrFloat(node, "value", 0f), 0f, max);
        var ratio = value / max;

        using var fillPaint = new SKPaint { Color = fill, IsAntialias = false };
        canvas.DrawRect(new SKRect(rect.Left, rect.Top, rect.Left + rect.Width * ratio, rect.Bottom), fillPaint);
    }

    /// <summary>HTMLMeterElement: a gauge whose filled portion is value within [min,max], coloured
    /// green/yellow/red by how far the value sits from the optimum region (HTML §4.10.14).</summary>
    private static void PaintMeter(SKCanvas canvas, LayoutNode node)
    {
        var rect = node.Box.ContentBox;
        using var trackPaint = new SKPaint { Color = new SKColor(0xE6, 0xE6, 0xE6), IsAntialias = false };
        canvas.DrawRect(rect, trackPaint);

        var min = ParseAttrFloat(node, "min", 0f);
        var max = ParseAttrFloat(node, "max", 1f);
        if (max < min) max = min;
        var value = Math.Clamp(ParseAttrFloat(node, "value", 0f), min, max);
        var low = Math.Clamp(ParseAttrFloat(node, "low", min), min, max);
        var high = Math.Clamp(ParseAttrFloat(node, "high", max), low, max);
        var optimum = Math.Clamp(ParseAttrFloat(node, "optimum", (min + max) / 2f), min, max);

        var fill = MeterColor(value, low, high, optimum);
        var span = max - min;
        var ratio = span > 0 ? (value - min) / span : 0f;

        using var fillPaint = new SKPaint { Color = fill, IsAntialias = false };
        canvas.DrawRect(new SKRect(rect.Left, rect.Top, rect.Left + rect.Width * ratio, rect.Bottom), fillPaint);
    }

    /// <summary>Picks the meter bar colour: green when the value is in the same band as the optimum,
    /// yellow one band away, red two bands away (the bands are [min,low], (low,high], (high,max]).</summary>
    private static SKColor MeterColor(float value, float low, float high, float optimum)
    {
        var green = new SKColor(0x4C, 0xAF, 0x50);
        var yellow = new SKColor(0xE6, 0xC2, 0x29);
        var red = new SKColor(0xD9, 0x3A, 0x2B);

        int Band(float v) => v <= low ? 0 : v <= high ? 1 : 2;
        var optBand = Band(optimum);
        var valBand = Band(value);
        var dist = Math.Abs(valBand - optBand);
        return dist == 0 ? green : dist == 1 ? yellow : red;
    }

    /// <summary>The face and frame of a text input or text area: the author's background and
    /// border, else the native ones. CSS 2.1 §8.1 / §14.2 + CSS UI §7.1: an author background paints
    /// to the padding edge, over the native white face. Animation-origin alone (without an author
    /// background-color declaration) does not disable native appearance
    /// (appearance-animation-002).</summary>
    private static void PaintTextControlFace(SKCanvas canvas, LayoutNode node, SKRect rect, bool isFocused)
    {
        var authoredBg = node.DynamicStyles()?.GetValueOrDefault("background-color")
            ?? (node.MediaOverrides.TryGetValue("background-color", out var mb) ? mb : null)
            ?? (node.StyleOverrides.TryGetValue("background-color", out var sb) ? sb : null)
            ?? node.Style.GetPropertyValueSafe("background-color");
        var hasAuthorBackground = !string.IsNullOrWhiteSpace(authoredBg)
            && !authoredBg.Equals("transparent", StringComparison.OrdinalIgnoreCase)
            && !authoredBg.Replace(" ", "").Equals("rgba(0,0,0,0)", StringComparison.OrdinalIgnoreCase);
        using var bgPaint = new SKPaint { Color = hasAuthorBackground ? node.GetBackgroundColor() : SKColors.White };
        canvas.DrawRect(hasAuthorBackground ? node.Box.PaddingBox : rect, bgPaint);

        var authorBorder = node.GetBorderWidth().Top > 0f;
        using var borderPaint = new SKPaint
        {
            Color = isFocused ? new SKColor(0, 120, 215) : new SKColor(150, 150, 150),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = isFocused ? 2f : 1f,
            IsAntialias = true,
        };
        if (authorBorder && !isFocused) DrawBorders(canvas, node.Box, node);
        else canvas.DrawRect(authorBorder ? node.Box.BorderBox : rect, borderPaint);
    }

    private static void PaintTextarea(SKCanvas canvas, LayoutNode node)
    {
        var rect = node.Box.ContentBox;
        var isFocused = FormState.FocusedInput == node.NodeKey;

        PaintTextControlFace(canvas, node, rect, isFocused);

        node.Attributes.TryGetValue("value", out var defaultVal);
        var text = FormState.GetTextValue(node.NodeKey, defaultVal);

        if (string.IsNullOrEmpty(text) && node.Attributes.TryGetValue("placeholder", out var ph))
        {
            using var phPaint = new SKPaint { Color = new SKColor(170, 170, 170), IsAntialias = true };
            using var phFont = new SKFont(TextMeasure.SystemTypeface(PlatformFonts.Monospace), 13);
            canvas.DrawText(ph, rect.Left + 4, rect.Top + 16, SKTextAlign.Left, phFont, phPaint);
        }
        else if (!string.IsNullOrEmpty(text))
        {
            using var textPaint = new SKPaint { Color = ControlTextColor(node), IsAntialias = true };
            using var textFont = new SKFont(TextMeasure.SystemTypeface(PlatformFonts.Monospace), 13);
            var lineHeight = node.GetLineHeight(node.GetFontSize());
            var metrics = textFont.Metrics;
            // Each line's text is centred in its line box, so 'rows' lines fit the area exactly.
            var baseline = (lineHeight - metrics.Descent - metrics.Ascent) / 2f;
            var lineTop = rect.Top;
            foreach (var line in text.Split('\n'))
            {
                if (lineTop + baseline > rect.Bottom) break;
                canvas.DrawText(line, rect.Left + 4, lineTop + baseline, SKTextAlign.Left, textFont, textPaint);
                lineTop += lineHeight;
            }
        }

        _hitRegions.Add(new HitRegion(rect, CursorType.Text, NodeKey: node.NodeKey, InputAction: InputAction.TextInput));
    }

    private static void PaintSelect(SKCanvas canvas, LayoutNode node)
    {
        var rect = node.Box.ContentBox;

        using var bgPaint = new SKPaint { Color = SKColors.White };
        canvas.DrawRect(rect, bgPaint);

        using var borderPaint = new SKPaint
        {
            Color = new SKColor(150, 150, 150),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1f,
            IsAntialias = true,
        };
        canvas.DrawRect(rect, borderPaint);

        // Display selected option text
        node.Attributes.TryGetValue("value", out var defaultVal);
        node.Attributes.TryGetValue("_options", out var optionsStr);
        node.Attributes.TryGetValue("_optionValues", out var optValStr);

        var selectedVal = FormState.GetTextValue(node.NodeKey, defaultVal);
        var displayText = selectedVal;
        if (optionsStr != null && optValStr != null)
        {
            var opts = optionsStr.Split('|');
            var vals = optValStr.Split('|');
            for (int i = 0; i < vals.Length; i++)
            {
                if (vals[i] == selectedVal && i < opts.Length) { displayText = opts[i]; break; }
            }
        }

        using var textPaint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        using var textFont = new SKFont { Size = 13 };
        canvas.DrawText(displayText, rect.Left + 4, rect.MidY + 5, SKTextAlign.Left, textFont, textPaint);

        // Drop-down arrow
        var arrowX = rect.Right - 16;
        using var arrowPaint = new SKPaint { Color = new SKColor(100, 100, 100), IsAntialias = true, Style = SKPaintStyle.Fill };
        var path = new SKPath();
        path.MoveTo(arrowX, rect.MidY - 3);
        path.LineTo(arrowX + 10, rect.MidY - 3);
        path.LineTo(arrowX + 5, rect.MidY + 4);
        path.Close();
        canvas.DrawPath(path, arrowPaint);

        _hitRegions.Add(new HitRegion(rect, CursorType.Pointer, NodeKey: node.NodeKey, InputAction: InputAction.SelectDropdown));

        // Defer dropdown overlay to draw on top of everything
        if (FormState.OpenDropdown == node.NodeKey)
            _pendingDropdown = (node, rect, selectedVal);
    }

    private static void DrawDropdownOverlay(SKCanvas canvas, LayoutNode node, SKRect rect, string selectedVal)
    {
        node.Attributes.TryGetValue("_options", out var optionsStr);
        node.Attributes.TryGetValue("_optionValues", out var optValStr);
        if (optionsStr == null || optValStr == null) return;

        var opts = optionsStr.Split('|');
        var vals = optValStr.Split('|');
        var itemH = 24f;
        var dropW = rect.Width;
        var dropH = opts.Length * itemH;
        var dropRect = new SKRect(rect.Left, rect.Bottom, rect.Left + dropW, rect.Bottom + dropH);

        // Shadow
        using var shadowPaint = new SKPaint { Color = new SKColor(0, 0, 0, 40), IsAntialias = true };
        canvas.DrawRect(new SKRect(dropRect.Left + 2, dropRect.Top + 2, dropRect.Right + 2, dropRect.Bottom + 2), shadowPaint);

        // Background
        using var dropBg = new SKPaint { Color = SKColors.White };
        canvas.DrawRect(dropRect, dropBg);
        using var dropBorder = new SKPaint { Color = new SKColor(150, 150, 150), Style = SKPaintStyle.Stroke, StrokeWidth = 1 };
        canvas.DrawRect(dropRect, dropBorder);

        using var optFont = new SKFont { Size = 13 };
        for (int i = 0; i < opts.Length; i++)
        {
            var optY = dropRect.Top + i * itemH;
            var optRect = new SKRect(dropRect.Left, optY, dropRect.Right, optY + itemH);

            // Highlight selected
            if (vals[i] == selectedVal)
            {
                using var hlPaint = new SKPaint { Color = new SKColor(0, 120, 215, 30) };
                canvas.DrawRect(optRect, hlPaint);
            }

            using var optPaint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
            canvas.DrawText(opts[i], optRect.Left + 4, optRect.Top + 17, SKTextAlign.Left, optFont, optPaint);

            // Each option is a clickable hit region — store index in SelectOptionMap
            _hitRegions.Add(new HitRegion(optRect, CursorType.Pointer, NodeKey: node.NodeKey,
                InputAction: InputAction.SelectDropdown));
            SelectOptionMap[_hitRegions.Count - 1] = i;
        }
    }

    // -------------------------------------------------------------------------
    // Button
    // -------------------------------------------------------------------------

    private static void PaintButton(SKCanvas canvas, LayoutNode node)
    {
        var box = node.Box;
        var rect = box.ContentBox;

        // ButtonLabel reads RenderedText, which keeps the label consistent with layout
        // (text-transform, and the §16.2 subset reversal inside an RTL override scope).
        var btnLabel = FormLayout.ButtonLabel(node);

        DrawBoxShadows(canvas, box, node);

        var bgColor = node.GetBackgroundColor();
        var hasAuthorBackground = node.TryResolveStyle("background-color", out var authoredBackground)
            ? !string.IsNullOrWhiteSpace(authoredBackground)
            : !string.IsNullOrWhiteSpace(node.Style.GetPropertyValueSafe("background-color"));
        if (bgColor.Alpha == 0 && !hasAuthorBackground)
            bgColor = new SKColor(225, 225, 225);
        using var bgPaint = new SKPaint { Color = bgColor, IsAntialias = true };
        var (brx, bry) = node.GetBorderRadius(box.PaddingBox.Width, box.PaddingBox.Height);
        if (brx > 0 || bry > 0) canvas.DrawRoundRect(box.PaddingBox, brx, bry, bgPaint);
        else canvas.DrawRect(box.PaddingBox, bgPaint);

        DrawBorders(canvas, node.Box, node);

        using var btnFont = TextMeasure.CreateFont(node);
        var textColor = node.GetColor();
        using var textPaint = new SKPaint { Color = textColor, IsAntialias = true };
        canvas.DrawText(btnLabel, rect.Left + Math.Max(0f, (rect.Width - btnFont.MeasureText(btnLabel)) / 2f),
                        SnapToDevicePixelY(canvas, rect.Top + FormLayout.ButtonBaseline(node, rect.Height)),
                        SKTextAlign.Left, btnFont, textPaint);

        _hitRegions.Add(new HitRegion(box.BorderBox, CursorType.Pointer, NodeKey: node.NodeKey, InputAction: InputAction.Button));
    }

    // -------------------------------------------------------------------------
    // Horizontal rule
    // -------------------------------------------------------------------------

    private static void PaintHorizontalRule(SKCanvas canvas, LayoutNode node)
    {
        var box = node.Box;
        var y = box.BorderBox.Top + box.Border.Top / 2f;
        var color = node.GetBorderTopColor();
        var thick = box.Border.Top > 0 ? box.Border.Top : 1f;

        using var paint = new SKPaint { Color = color, StrokeWidth = thick, IsAntialias = false };
        canvas.DrawLine(box.BorderBox.Left, y, box.BorderBox.Right, y, paint);
    }
}
