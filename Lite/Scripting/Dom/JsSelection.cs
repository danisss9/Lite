using Lite.Models;
using Lite.Scripting.Runtime;

namespace Lite.Scripting.Dom;

/// <summary>The document's Selection (CSSOM View / DOM4 §5.2): a live facade over one anchor
/// and one focus boundary point, exposed through window.getSelection(). The engine holds one
/// selection per document; edits through execCommand read and update it.
///
/// State model: a freshly-constructed Selection has no range (rangeCount=0, anchorNode=null).
/// addRange/collapse/setPosition/selectAllChildren/setBaseAndExtent set a range (rangeCount=1).
/// removeAllRanges/empty/removeRange clear it (rangeCount=0, anchorNode=null). The added
/// range object is tracked by reference so removeRange can enforce the NotFoundError
/// contract (WPT removeRange.html: removing an equivalent-but-different Range throws).</summary>
public class JsSelection
{
    private readonly Engine _engine;
    internal LayoutNode? AnchorNodeField;
    internal int AnchorOffsetField;
    internal LayoutNode? FocusNodeField;
    internal int FocusOffsetField;
    internal bool DirectionBackward;

    /// <summary>Whether a range is currently set (rangeCount = _hasRange ? 1 : 0).</summary>
    private bool _hasRange;

    /// <summary>The range object most recently passed to addRange, tracked by reference so
    /// removeRange can distinguish the registered range from an equivalent-but-different
    /// Range (which must throw NotFoundError per DOM4 §5.2).</summary>
    private JsRange? _addedRange;

    /// <summary>Cached range object so getRangeAt(0) returns the same object across calls
    /// when the selection hasn't changed (WPT getRangeAt.html asserts identity).</summary>
    private JsRange? _cachedRange;

    internal JsSelection(Engine engine)
    {
        _engine = engine;
        AnchorNodeField = null;
        FocusNodeField = null;
        _hasRange = false;
    }

    private LayoutNode RootNode() => JsEngine.For(_engine)?.DocumentFacade?.RootNode
        ?? new LayoutNode(null, "#document-fragment", "", null!);

    public JsElement? anchorNode => Wrap(AnchorNodeField);
    public int anchorOffset => AnchorOffsetField;
    public JsElement? focusNode => Wrap(FocusNodeField);
    public int focusOffset => FocusOffsetField;
    public bool isCollapsed => !_hasRange ||
        (ReferenceEquals(AnchorNodeField, FocusNodeField) && AnchorOffsetField == FocusOffsetField);
    public int rangeCount => _hasRange ? 1 : 0;

    private JsElement? Wrap(LayoutNode? node) => node is null ? null : JsElement.For(JsEngine.For(_engine)!.RawEngine, node);

    private void InvalidateRange() => _cachedRange = null;

    /// <summary>Resolves a boundary-point argument that may be an element, a document,
    /// or null. Returns the LayoutNode and whether the argument was null.</summary>
    private LayoutNode ResolveNode(object? nodeArg)
    {
        return nodeArg switch
        {
            JsElement el => el.Node,
            JsDocument doc => doc.RootNode,
            null => RootNode(),
            _ => RootNode(),
        };
    }

    public JsRange getRangeAt(int index)
    {
        if (!_hasRange || index != 0)
            throw JsErrors.Dom(_engine, "IndexSizeError", "The selection has no range at that index.");
        if (_cachedRange is not null) return _cachedRange;
        var range = new JsRange(_engine);
        if (DirectionBackward)
        {
            range.StartNodeField = FocusNodeField!;
            range.StartOffsetField = FocusOffsetField;
            range.EndNodeField = AnchorNodeField!;
            range.EndOffsetField = AnchorOffsetField;
        }
        else
        {
            range.StartNodeField = AnchorNodeField!;
            range.StartOffsetField = AnchorOffsetField;
            range.EndNodeField = FocusNodeField!;
            range.EndOffsetField = FocusOffsetField;
        }
        _cachedRange = range;
        return range;
    }

    public void removeAllRanges()
    {
        AnchorNodeField = null;
        FocusNodeField = null;
        AnchorOffsetField = 0;
        FocusOffsetField = 0;
        DirectionBackward = false;
        _hasRange = false;
        _addedRange = null;
        InvalidateRange();
    }

    /// <summary>empty() — alias for removeAllRanges() (CSSOM View §8).</summary>
    public void empty() => removeAllRanges();

    /// <summary>removeRange(range) — removes the registered range. Throws NotFoundError
    /// when the argument is not the same Range object that was added (DOM4 §5.2;
    /// WPT removeRange.html asserts this with an equivalent-but-different Range).</summary>
    public void removeRange(JsRange range)
    {
        if (range is null)
            throw JsErrors.Native(_engine, "TypeError", "removeRange requires a Range argument.");
        if (!_hasRange || !ReferenceEquals(range, _addedRange))
            throw JsErrors.Dom(_engine, "NotFoundError", "The given range is not in the selection.");
        removeAllRanges();
    }

    public void addRange(JsRange range)
    {
        // The DOM4 shape: the range's start becomes the anchor, the end the focus, and the
        // selection keeps the range's direction (a backward range sets the focus first).
        AnchorNodeField = range.StartNodeField;
        AnchorOffsetField = range.StartOffsetField;
        FocusNodeField = range.EndNodeField;
        FocusOffsetField = range.EndOffsetField;
        DirectionBackward = false;
        _hasRange = true;
        _addedRange = range;
        InvalidateRange();
    }

    public void collapse(JsElement? node, int offset = 0) => CollapseInternal(ResolveNode(node), offset);

    /// <summary>collapse() overload for Document boundary points (WPT passes `document`).</summary>
    public void collapse(JsDocument doc, int offset = 0) => CollapseInternal(doc.RootNode, offset);

    private void CollapseInternal(LayoutNode node, int offset)
    {
        AnchorNodeField = node;
        AnchorOffsetField = Math.Max(0, offset);
        FocusNodeField = node;
        FocusOffsetField = AnchorOffsetField;
        DirectionBackward = false;
        _hasRange = true;
        _addedRange = null;
        InvalidateRange();
    }

    public void setPosition(JsElement? node, int offset = 0) => collapse(node, offset);

    public void selectAllChildren(JsElement node) => SelectAllChildrenInternal(node.Node);

    /// <summary>selectAllChildren() overload for Document nodes.</summary>
    public void selectAllChildren(JsDocument doc) => SelectAllChildrenInternal(doc.RootNode);

    private void SelectAllChildrenInternal(LayoutNode node)
    {
        AnchorNodeField = node;
        AnchorOffsetField = 0;
        FocusNodeField = node;
        FocusOffsetField = node.Children.Count;
        DirectionBackward = false;
        _hasRange = true;
        _addedRange = null;
        InvalidateRange();
    }

    public void extend(JsElement node, int offset) => ExtendInternal(node.Node, offset);

    /// <summary>extend() overload for Document boundary points.</summary>
    public void extend(JsDocument doc, int offset) => ExtendInternal(doc.RootNode, offset);

    private void ExtendInternal(LayoutNode node, int offset)
    {
        if (!_hasRange)
            throw JsErrors.Dom(_engine, "InvalidStateError", "The selection has no range to extend.");
        // extend() moves only the focus: the direction flips when the new focus precedes the
        // anchor (DOM4 §5.2 extend steps).
        FocusNodeField = node;
        FocusOffsetField = Math.Max(0, offset);
        DirectionBackward = JsRange.DocumentOrder(AnchorNodeField!, AnchorOffsetField, FocusNodeField!, FocusOffsetField) > 0;
        _addedRange = null;
        InvalidateRange();
    }

    /// <summary>setBaseAndExtent(anchorNode, anchorOffset, focusNode, focusOffset) —
    /// sets both boundary points in one call (DOM4 §5.2).</summary>
    public void setBaseAndExtent(JsElement anchorNode, int anchorOffset, JsElement focusNode, int focusOffset)
        => SetBaseAndExtentInternal(anchorNode.Node, anchorOffset, focusNode.Node, focusOffset);

    /// <summary>setBaseAndExtent() overload for Document boundary points.</summary>
    public void setBaseAndExtent(JsDocument anchorDoc, int anchorOffset, JsDocument focusDoc, int focusOffset)
        => SetBaseAndExtentInternal(anchorDoc.RootNode, anchorOffset, focusDoc.RootNode, focusOffset);

    private void SetBaseAndExtentInternal(LayoutNode anchorNode, int anchorOffset, LayoutNode focusNode, int focusOffset)
    {
        AnchorNodeField = anchorNode;
        AnchorOffsetField = Math.Max(0, anchorOffset);
        FocusNodeField = focusNode;
        FocusOffsetField = Math.Max(0, focusOffset);
        DirectionBackward = JsRange.DocumentOrder(AnchorNodeField, AnchorOffsetField, FocusNodeField, FocusOffsetField) > 0;
        _hasRange = true;
        _addedRange = null;
        InvalidateRange();
    }

    /// <summary>collapseToStart() — collapses the selection to the start of its range.
    /// Throws InvalidStateError when there is no range (DOM4 §5.2).</summary>
    public void collapseToStart()
    {
        if (!_hasRange)
            throw JsErrors.Dom(_engine, "InvalidStateError", "The selection has no range.");
        var range = getRangeAt(0);
        CollapseInternal(range.StartNodeField, range.StartOffsetField);
    }

    /// <summary>collapseToEnd() — collapses the selection to the end of its range.
    /// Throws InvalidStateError when there is no range (DOM4 §5.2).</summary>
    public void collapseToEnd()
    {
        if (!_hasRange)
            throw JsErrors.Dom(_engine, "InvalidStateError", "The selection has no range.");
        var range = getRangeAt(0);
        CollapseInternal(range.EndNodeField, range.EndOffsetField);
    }

    /// <summary>deleteFromDocument() — deletes the contents of the current range from
    /// the DOM and collapses the selection to the deletion point. No-op when collapsed.
    /// Throws InvalidStateError when there is no range (DOM4 §5.2).</summary>
    public void deleteFromDocument()
    {
        if (!_hasRange)
            throw JsErrors.Dom(_engine, "InvalidStateError", "The selection has no range.");
        var range = getRangeAt(0);
        if (range.collapsed) return;
        var startNode = range.StartNodeField;
        var startOffset = range.StartOffsetField;
        range.deleteContents();
        AnchorNodeField = startNode;
        AnchorOffsetField = startOffset;
        FocusNodeField = startNode;
        FocusOffsetField = startOffset;
        DirectionBackward = false;
        _addedRange = null;
        InvalidateRange();
    }

    /// <summary>containsNode(node, allowPartial) — whether the selection contains the
    /// given node (DOM4 §5.2). DocumentOrder(a, b) returns negative when a precedes b.
    /// Full containment: range start precedes node start AND range end follows node end.
    /// Partial containment: the range and node boundary points intersect.</summary>
    public bool containsNode(JsElement node, bool allowPartial = false)
    {
        if (!_hasRange) return false;
        var range = getRangeAt(0);
        var nodeLayout = node.Node;
        var nodeEndOffset = nodeLayout.TagName == "#text"
            ? (nodeLayout.Text?.Length ?? 0)
            : nodeLayout.Children.Count;

        // cmp(rBoundary, nBoundary): negative when the range boundary precedes the node boundary.
        var startToNodeStart = JsRange.DocumentOrder(range.StartNodeField, range.StartOffsetField, nodeLayout, 0);
        var endToNodeEnd = JsRange.DocumentOrder(range.EndNodeField, range.EndOffsetField, nodeLayout, nodeEndOffset);

        if (!allowPartial)
        {
            // Full: range start <= node start AND range end >= node end.
            return startToNodeStart <= 0 && endToNodeEnd >= 0;
        }
        // Partial: range start <= node end AND range end >= node start.
        var startToNodeEnd = JsRange.DocumentOrder(range.StartNodeField, range.StartOffsetField, nodeLayout, nodeEndOffset);
        var endToNodeStart = JsRange.DocumentOrder(range.EndNodeField, range.EndOffsetField, nodeLayout, 0);
        return startToNodeEnd <= 0 && endToNodeStart >= 0;
    }

    public string toString()
    {
        if (!_hasRange || isCollapsed) return "";
        return getRangeAt(0).toString();
    }

    /// <summary>The editing commands read the selection's single range (collapsed → an insertion
    /// point at the focus). Falls back to the document root when no range is set.</summary>
    internal JsRange EditingRange()
    {
        if (!_hasRange || isCollapsed)
        {
            var r = new JsRange(_engine);
            var node = FocusNodeField ?? RootNode();
            r.SetStartDirect(node, FocusNodeField is null ? 0 : FocusOffsetField);
            r.collapse(true);
            return r;
        }
        return getRangeAt(0);
    }
}
