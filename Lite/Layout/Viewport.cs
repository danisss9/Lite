using Lite.Extensions;
using Lite.Models;
using SkiaSharp;

namespace Lite.Layout;

internal class Viewport
{
    public float ScrollY { get; private set; }
    public float ScrollX { get; private set; }
    public float ContentHeight { get; set; }
    public float ContentWidth { get; set; }
    public float ViewportHeight { get; set; }
    public float ViewportWidth { get; set; }

    /// <summary>Paint the page without its scrollbars. Reftest comparisons render this way:
    /// page chrome is not part of what a reftest compares (WPT's reference renders draw no
    /// scrollbars), so a bar on one side only must not decide the match.</summary>
    public bool HideScrollbars { get; set; }

    /// <summary>The page's scrollbars lie over the content instead of beside it, so they take
    /// nothing from the initial containing block (§10.1, §11.1.1 leaves the mechanism to the UA).
    /// The authored-reference judge draws both pages this way: where a scrollbar goes is not part
    /// of the stated condition, and the independent browser it is checked in shows none.</summary>
    public bool OverlayScrollbars { get; set; }

    private float MaxScroll => Math.Max(0, ContentHeight - ViewportHeight);
    private float MaxScrollX => Math.Max(0, ContentWidth - ViewportWidth);

    public void ScrollBy(float delta) => ScrollTo(ScrollY + delta);

    public void ScrollTo(float y) => ScrollY = Math.Clamp(y, 0, MaxScroll);

    public void ScrollXTo(float x) => ScrollX = Math.Clamp(x, 0, MaxScrollX);

    // ── Scrollbar geometry (must match Drawer.DrawScrollbar constants) ──

    public const float BarWidth = 6f;
    public const float BarMargin = 2f;

    public bool HasScrollbar => ContentHeight > ViewportHeight;

    /// <summary>X coordinate of the scrollbar track's left edge.</summary>
    public float TrackX(float windowWidth) => windowWidth - BarWidth - BarMargin;

    public float ThumbHeight => HasScrollbar
        ? Math.Max(ViewportHeight * (ViewportHeight / ContentHeight), 24f)
        : 0f;

    public float ThumbTop => HasScrollbar
        ? ScrollY / ContentHeight * ViewportHeight
        : 0f;

    /// <summary>Returns true if the screen-space point (x, y) is inside the scrollbar thumb.</summary>
    public bool HitThumb(float x, float y, float windowWidth)
    {
        if (!HasScrollbar) return false;
        var tx = TrackX(windowWidth);
        var tt = ThumbTop + BarMargin;
        var th = ThumbHeight - BarMargin * 2;
        return x >= tx && x <= tx + BarWidth && y >= tt && y <= tt + th;
    }

    /// <summary>Returns true if the screen-space point is inside the scrollbar track area.</summary>
    public bool HitTrack(float x, float windowWidth)
    {
        if (!HasScrollbar) return false;
        return x >= TrackX(windowWidth);
    }

    /// <summary>
    /// Given a screen Y during a drag, converts it to a ScrollY value.
    /// <paramref name="grabOffset"/> is the Y offset within the thumb where the drag started.
    /// </summary>
    public float ScrollYFromThumbTop(float screenY, float grabOffset)
    {
        var thumbTop = screenY - grabOffset;
        // thumbTop / trackH == scrollY / contentHeight
        return thumbTop / ViewportHeight * ContentHeight;
    }

    /// <summary>CSSOM View §6: the bounding rectangle of the element's non-empty border-box
    /// fragments. A block-in-inline split (CSS 2.1 §9.2.1.1) leaves the DOM element's original
    /// inline wrapper without a Box of its own; its laid-out children still carry the fragments,
    /// including the block boxes hoisted out of it. Zero-area fragments do not widen the union.</summary>
    internal static SKRect BorderBoxForClientRects(LayoutNode node)
    {
        var own = node.Box.BorderBox;
        if (node.GetDisplay() != DisplayType.Inline) return own;
        var rect = own;
        var has = false;
        Add(own);
        if (node.InlineFragmentBoxes is { } boxes)
            foreach (var box in boxes) Add(box.BorderBox);
        if (node.InlineFragments is { } fragments)
            foreach (var (fragment, _, _) in fragments) Add(fragment);
        foreach (var child in node.Children)
        {
            if (child.GetDisplay() == DisplayType.None ||
                child.GetPosition() is PositionType.Absolute or PositionType.Fixed) continue;
            Add(BorderBoxForClientRects(child));
        }
        return has ? rect : own;

        void Add(SKRect r)
        {
            if (r.Width == 0f || r.Height == 0f) return;
            rect = has ? SKRect.Union(rect, r) : r;
            has = true;
        }
    }

    /// <summary>CSSOM View §5: returns the topmost element that would be a hit-testing target
    /// at a client-space point. The walk follows CSS 2.1 Appendix E (negative stacking contexts,
    /// in-flow blocks, floats, inline content, then non-negative positioned boxes), including
    /// relative offsets, overflow clips and element scroll offsets. Null when no box is hit.</summary>
    internal LayoutNode? HitTest(LayoutNode root, float clientX, float clientY)
    {
        var walk = new HitWalk(this, clientX, clientY);
        walk.Paint(root, new NodeState(0f, 0f, null), documentRoot: true);
        walk.PaintFixedPostPass(root);
        return walk.Top;
    }

    private readonly record struct NodeState(float Dx, float Dy, HitClip? Clip);
    private readonly record struct HitItem(LayoutNode Node, NodeState State);
    private sealed record HitClip(SKRect Rect, LayoutNode Owner, bool CssClip, HitClip? Parent);

    private sealed class HitWalk
    {
        private readonly Viewport _viewport;
        private readonly float _x;
        private readonly float _y;
        private readonly HashSet<LayoutNode> _paintedFixed = new(ReferenceEqualityComparer.Instance);
        private List<HitItem>? _stepFloats;
        private List<HitItem>? _stepInlines;
        internal LayoutNode? Top { get; private set; }

        internal HitWalk(Viewport viewport, float clientX, float clientY)
        {
            _viewport = viewport;
            _x = clientX + viewport.ScrollX;
            _y = clientY + viewport.ScrollY;
        }

        internal void Paint(LayoutNode node, NodeState state, bool documentRoot = false)
        {
            if (node.GetDisplay() == DisplayType.None) return;
            if (OwnPosition(node) == PositionType.Fixed) _paintedFixed.Add(node);
            state = Enter(node, state);
            Add(node, state);
            PaintChildren(node, state, documentRoot);
        }

        /// <summary>The transform and clips a box applies to itself and its descendants. The
        /// containing-block exception for overflow clips is decided per candidate in Add.</summary>
        private NodeState Enter(LayoutNode node, NodeState state)
        {
            var (dx, dy, clips) = state;
            var pos = OwnPosition(node);
            if (pos == PositionType.Fixed)
            {
                // Fixed boxes are laid out in viewport coordinates. The query point is in
                // content coordinates, so compensate the viewport scroll exactly once.
                (dx, dy) = (_viewport.ScrollX, _viewport.ScrollY);
            }
            else if (pos == PositionType.Relative)
            {
                var (rx, ry) = BoxEngine.RelativeOffset(node);
                dx += rx;
                dy += ry;
            }
            if (node.GetClipRect() is { } cssClip)
                clips = new HitClip(Offset(cssClip, dx, dy), node, true, clips);
            if (node.GetDisplay() is not (DisplayType.TableRowGroup or DisplayType.TableRow) &&
                node.GetOverflow() is OverflowType.Hidden or OverflowType.Scroll or OverflowType.Auto)
            {
                var ss = node.ScrollState;
                var active = ss is not null && (ss.NeedsScrollbar || ss.NeedsHorizontalScrollbar);
                var clip = active || node.GetOverflow() == OverflowType.Scroll
                    ? BoxEngine.ScrollportRect(node) : node.Box.PaddingBox;
                clips = new HitClip(Offset(clip, dx, dy), node, false, clips);
                if (active)
                {
                    dx -= ss!.ScrollX;
                    dy -= ss.ScrollY;
                }
            }
            return new NodeState(dx, dy, clips);
        }

        private void PaintChildren(LayoutNode node, NodeState state, bool documentRoot)
        {
            var isFlex = node.GetDisplay() is DisplayType.Flex or DisplayType.InlineFlex;
            IEnumerable<LayoutNode> ordered = isFlex ? node.Children.OrderBy(c => c.GetOrder()) : node.Children;
            var isContext = node.Parent is null || EstablishesStackingContext(node) ||
                            OwnPosition(node) == PositionType.Fixed;
            var isPseudoContext = !isContext &&
                (IsStackingItem(node) || PaintsAsPseudoStackingContext(node));

            void SplitInFlowNode(LayoutNode child)
            {
                if (OwnPosition(child) != PositionType.Fixed) AddSplitWrapper(child, state);
                if (OwnPosition(child) == PositionType.Fixed || IsStackingItem(child)) return;
                if (_stepFloats is null)
                {
                    Paint(child, state); // a full-paint context: document order
                    return;
                }
                if (child.TagName != "#text" && child.GetFloat() != FloatType.None)
                {
                    _stepFloats.Add(new HitItem(child, state)); // Appendix E step 4
                    return;
                }
                if (IsInlineLevelContent(child))
                {
                    _stepInlines!.Add(new HitItem(child, state)); // Appendix E step 5
                    if (!IsAtomicInlineBox(child) && child.TagName != "IMG")
                        foreach (var grandchild in child.Children) DescendForBlocks(grandchild);
                    return;
                }
                Paint(child, state); // Appendix E step 3
            }
            void DescendForBlocks(LayoutNode child)
            {
                if (OwnPosition(child) != PositionType.Fixed) AddSplitWrapper(child, state);
                if (OwnPosition(child) == PositionType.Fixed || IsStackingItem(child)) return;
                if (child.TagName != "#text" && child.GetFloat() != FloatType.None)
                {
                    _stepFloats!.Add(new HitItem(child, state));
                    return;
                }
                if (IsInlineLevelContent(child))
                {
                    if (!IsAtomicInlineBox(child) && child.TagName != "IMG")
                        foreach (var grandchild in child.Children) DescendForBlocks(grandchild);
                    return;
                }
                Paint(child, state);
            }
            void SplitInFlow()
            {
                foreach (var child in ordered) SplitInFlowNode(child);
            }

            var items = new List<HitItem>();
            if (isContext) CollectStackingItems(node, state, items, documentRoot);
            if (!isContext && !isPseudoContext)
            {
                SplitInFlow();
                return;
            }

            foreach (var item in items.Where(i => i.Node.GetZIndex() < 0).OrderBy(i => i.Node.GetZIndex()))
                Paint(item.Node, item.State); // step 2

            // As in Drawer, collect steps 4 and 5 over the WHOLE stacking-context subtree,
            // then restore the outer collectors before flushing so the deferred paint does not
            // enqueue itself again. Each item carries the transform and clip it was met under.
            var savedFloats = _stepFloats;
            var savedInlines = _stepInlines;
            _stepFloats = [];
            _stepInlines = [];
            SplitInFlow(); // step 3
            var step4 = _stepFloats;
            var step5 = _stepInlines;
            _stepFloats = savedFloats;
            _stepInlines = savedInlines;
            foreach (var item in step4) Paint(item.Node, item.State); // step 4
            foreach (var item in step5) PaintInline(item.Node, item.State); // step 5
            foreach (var item in items.Where(i => i.Node.GetZIndex() >= 0).OrderBy(i => i.Node.GetZIndex()))
                Paint(item.Node, item.State); // steps 6/7/8
        }

        private void CollectStackingItems(LayoutNode node, NodeState state,
            List<HitItem> items, bool documentRoot)
        {
            foreach (var child in node.Children)
            {
                if (child.GetDisplay() == DisplayType.None) continue;
                if (OwnPosition(child) == PositionType.Fixed)
                {
                    if (documentRoot) items.Add(new HitItem(child, state));
                    continue;
                }
                if (EstablishesStackingContext(child))
                {
                    items.Add(new HitItem(child, state)); // atomic context
                    continue;
                }
                if (IsStackingItem(child)) items.Add(new HitItem(child, state));
                CollectStackingItems(child, Enter(child, state), items, documentRoot);
            }
        }

        private void PaintInline(LayoutNode node, NodeState state)
        {
            if (node.GetDisplay() == DisplayType.None) return;
            if (IsAtomicInlineBox(node) || BoxEngine.IsReplacedImage(node) || node.TagName is "IMG" or "BR"
                || node.GetPosition() is PositionType.Absolute or PositionType.Fixed
                || node.TagName is "A" or "LABEL" or "BUTTON" or "INPUT" or "SELECT" or "TEXTAREA"
                    or "OBJECT" or "IFRAME" or "VIDEO" or "AUDIO" or "SVG" or "CANVAS" or "PROGRESS" or "METER")
            {
                Paint(node, state);
                return;
            }
            Add(node, state);
            foreach (var child in node.Children)
            {
                if (child.GetDisplay() == DisplayType.None || OwnPosition(child) == PositionType.Fixed
                    || IsStackingItem(child) || child.TagName != "#text" && child.GetFloat() != FloatType.None)
                    continue;
                if (IsInlineLevelContent(child)) PaintInline(child, state);
            }
        }

        private void Add(LayoutNode node, NodeState state)
        {
            if (node.CollapsedByColumn || node.IsInvisible() || node.TagName.StartsWith('#') ||
                node.DomNode is null && node.SplitFrom is null || IsClipped(node, state)) return;
            if (Hits(node, node.Box.BorderBox, state)) Top = node;
        }

        /// <summary>CSS 2.1 §9.2.1.1: a block broken out of an inline sits in an anonymous block
        /// box that belongs to the inline, so the inline is the target over the block's margin
        /// area (block-in-inline-hittest-margin). The wrapper is an in-flow block of the inline's
        /// formatting context and is met at Appendix E step 3 even when the block itself paints
        /// elsewhere: a 'position: relative; z-index: -1' block (step 2) stays inside the link
        /// (block-in-inline-hittest-relpos-zindex). The block's own border box is added after
        /// this, so it wins inside that box (block-in-inline-hittest-002).</summary>
        private void AddSplitWrapper(LayoutNode block, NodeState state)
        {
            if (block.SplitFrom is not { } inline || inline.GetDisplay() != DisplayType.Inline
                || block.GetDisplay() == DisplayType.Inline || block.TagName.StartsWith('#')
                || block.GetFloat() != FloatType.None // a hoisted float has no anonymous wrapper
                || inline.IsInvisible() || IsClipped(block, state)) return;
            var box = Offset(block.Box.MarginBox, state.Dx, state.Dy);
            if (box.Width > 0f && box.Height > 0f && box.Contains(_x, _y)) Top = inline;
        }

        private bool Hits(LayoutNode node, SKRect box, NodeState state)
        {
            box = Offset(box, state.Dx, state.Dy);
            if (box.Width <= 0f || box.Height <= 0f || !box.Contains(_x, _y)) return false;
            if (node.InlineFragmentBoxes is { Count: > 0 } boxes)
                return boxes.Any(b => Offset(b.BorderBox, state.Dx, state.Dy).Contains(_x, _y));
            if (node.InlineFragments is { Count: > 1 } fragments)
                return fragments.Any(f => Offset(f.Rect, state.Dx, state.Dy).Contains(_x, _y));
            return true;
        }

        private bool IsClipped(LayoutNode node, NodeState state)
        {
            for (var clip = state.Clip; clip is not null; clip = clip.Parent)
            {
                // §11.1.1: overflow clips the box's CONTENT, not its own decorations.
                if (!clip.CssClip && ReferenceEquals(clip.Owner, node)) continue;
                if (clip.Rect.Contains(_x, _y)) continue;
                if (clip.CssClip) return true;
                var pos = OwnPosition(node);
                if (pos == PositionType.Fixed) continue; // §11.1.1: the viewport contains it
                LayoutNode? containingBlock = null;
                for (var a = node.Parent; a is not null; a = a.Parent)
                    if (OwnPosition(a) != PositionType.Static) { containingBlock = a; break; }
                if (pos == PositionType.Absolute && containingBlock is null) continue;
                if (containingBlock is not null && !IsSelfOrDescendant(containingBlock, clip.Owner)) continue;
                return true;
            }
            return false;
        }

        internal void PaintFixedPostPass(LayoutNode root)
        {
            var stack = new Stack<LayoutNode>();
            var visited = new HashSet<LayoutNode>(ReferenceEqualityComparer.Instance);
            stack.Push(root);
            while (stack.Count > 0)
            {
                var node = stack.Pop();
                if (!visited.Add(node) || node.GetDisplay() == DisplayType.None) continue;
                if (OwnPosition(node) == PositionType.Fixed && !_paintedFixed.Contains(node))
                {
                    HitClip? clips = null;
                    for (var a = node.Parent; a is not null; a = a.Parent)
                        if (OwnPosition(a) is PositionType.Absolute or PositionType.Fixed
                            && a.GetClipRect() is { } rect)
                            clips = new HitClip(rect, a, true, clips);
                    Paint(node, new NodeState(_viewport.ScrollX, _viewport.ScrollY, clips));
                }
                for (var i = node.Children.Count - 1; i >= 0; i--) stack.Push(node.Children[i]);
            }
        }

        private static bool IsSelfOrDescendant(LayoutNode node, LayoutNode ancestor)
        {
            for (var n = node; n is not null; n = n.Parent)
                if (ReferenceEquals(n, ancestor)) return true;
            return false;
        }

        private static SKRect Offset(SKRect rect, float dx, float dy) =>
            new(rect.Left + dx, rect.Top + dy, rect.Right + dx, rect.Bottom + dy);

        private static bool IsSynthesized(LayoutNode node) => node.TagName.Length > 0 && node.TagName[0] == '#';

        private static PositionType OwnPosition(LayoutNode node) =>
            IsSynthesized(node) && !node.TryResolveStyle("position", out _)
                ? PositionType.Static : node.GetPosition();

        private static bool IsAutoZIndex(LayoutNode node)
        {
            var raw = node.TryResolveStyle("z-index", out var value)
                ? value : node.Style.GetPropertyValueSafe("z-index");
            return !int.TryParse(raw?.Trim(), out _);
        }

        private static bool EstablishesStackingContext(LayoutNode node)
        {
            var pos = OwnPosition(node);
            if (pos is PositionType.Absolute or PositionType.Relative && !IsAutoZIndex(node)) return true;
            if (pos == PositionType.Sticky) return true;
            if (!IsSynthesized(node) || node.TryResolveStyle("opacity", out _))
                if (node.GetOpacity() < 1f) return true;
            if (!IsSynthesized(node) || node.TryResolveStyle("transform", out _))
                if (node.GetTransform() is not null) return true;
            return false;
        }

        private static bool IsStackingItem(LayoutNode node) =>
            OwnPosition(node) is PositionType.Absolute or PositionType.Relative or PositionType.Sticky
            || EstablishesStackingContext(node);

        private static bool IsAtomicInlineBox(LayoutNode node) =>
            node.GetDisplay() is DisplayType.InlineBlock or DisplayType.InlineTable or DisplayType.InlineFlex;

        private static bool PaintsAsPseudoStackingContext(LayoutNode node) =>
            node.TagName != "#text" && node.GetFloat() != FloatType.None || IsAtomicInlineBox(node);

        private static bool IsInlineLevelContent(LayoutNode node) =>
            node.TagName == "#text" || node.GetDisplay() is DisplayType.Inline or DisplayType.InlineBlock
                or DisplayType.InlineTable or DisplayType.InlineFlex;
    }
}
