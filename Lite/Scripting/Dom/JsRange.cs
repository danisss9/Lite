using Lite.Models;
using Lite.Scripting.Runtime;
using AngleSharp.Dom;

namespace Lite.Scripting.Dom;

/// <summary>DOM Range (DOM4 §5). The boundary points and every mutation run through the
/// authoritative DOM when the range lives over a real document (DOM §5.5's algorithms
/// verbatim — node length, boundary-point position, delete/extract/clone/insert), with the
/// projection re-derived after mutations through the shared re-projection path. The
/// LayoutNode walk is the fallback for synthetic-root engines where no mirror exists; the
/// stored boundaries remain LayoutNodes either way (they are identity-stable across
/// re-projection and are what the editing commands consume).</summary>
public class JsRange
{
    private readonly Engine _engine;
    internal LayoutNode StartNodeField;
    internal int StartOffsetField;
    internal LayoutNode EndNodeField;
    internal int EndOffsetField;

    internal JsRange(Engine engine) : this(engine, null) { }

    internal JsRange(Engine engine, LayoutNode? initialRoot)
    {
        _engine = engine;
        var root = initialRoot ?? FindDocumentRoot();
        StartNodeField = root;
        EndNodeField = root;
    }

    private LayoutNode FindDocumentRoot()
    {
        var jsEngine = JsEngine.For(_engine);
        return jsEngine?.DocumentFacade?.DocumentBoundaryNode ?? new LayoutNode(null, "#document-fragment", "", null!);
    }

    internal (LayoutNode Node, int Offset) Start => (StartNodeField, StartOffsetField);
    internal (LayoutNode Node, int Offset) End => (EndNodeField, EndOffsetField);

    // ---- DOM-authority resolution ----

    /// <summary>The IDocument the range operates on, when both boundaries carry authoritative
    /// DOM nodes (the document-rooted facade boundary maps to the document itself).</summary>
    private IDocument? DomDocument()
    {
        var jsEngine = JsEngine.For(_engine);
        if (jsEngine?.SourceDocument is not { } document) return null;
        if (DomNodeOf(StartNodeField) is null || DomNodeOf(EndNodeField) is null) return null;
        return document;
    }

    /// <summary>The authoritative INode a stored boundary refers to: DocumentBoundaryNode carries
    /// the IDocument itself, every other projection carries its own DOM node.</summary>
    private INode? DomNodeOf(LayoutNode node) => node.DomNode;

    /// <summary>DOM §4.2's node length: doctype/attr 0, CharacterData its data length, else
    /// the child count.</summary>
    private static int NodeLength(INode node) => node switch
    {
        IDocumentType or IAttr => 0,
        ICharacterData data => data.Length,
        _ => node.ChildNodes.Length,
    };

    public object? startContainer => Wrap(StartNodeField);
    public int startOffset => StartOffsetField;
    public object? endContainer => Wrap(EndNodeField);
    public int endOffset => EndOffsetField;
    public bool collapsed => ReferenceEquals(StartNodeField, EndNodeField) && StartOffsetField == EndOffsetField;

    public object? commonAncestorContainer
    {
        get
        {
            if (DomDocument() is not null)
            {
                var common = CommonAncestorDom(DomNodeOf(StartNodeField)!, DomNodeOf(EndNodeField)!);
                if (common is not null) return WrapDom(common);
            }
            var chain = new List<LayoutNode>();
            for (var p = (LayoutNode?)StartNodeField; p != null; p = p.Parent) chain.Add(p);
            for (var p = (LayoutNode?)EndNodeField; p != null; p = p.Parent)
                if (chain.Contains(p)) return Wrap(p);
            return Wrap(FindDocumentRoot());
        }
    }

    /// <summary>The boundary-point container wrapper: a document-rooted position presents the
    /// document facade itself (DOM4 §5's startContainer "the Document"), other nodes wrap as
    /// elements.</summary>
    internal object? Wrap(LayoutNode node)
    {
        var jsEngine = JsEngine.For(_engine)!;
        if (node.DomNode is IDocument doc)
        {
            if (ReferenceEquals(doc, jsEngine.SourceDocument)) return jsEngine.DocumentFacade;
            return jsEngine.FacadeFor(doc) ?? jsEngine.DocumentFacade;
        }
        if (node.TagName == "#document") return jsEngine.DocumentFacade;
        return JsElement.For(jsEngine.RawEngine, node);
    }

    private object WrapDom(INode node)
    {
        var jsEngine = JsEngine.For(_engine)!;
        if (node is IDocument doc)
        {
            if (ReferenceEquals(doc, jsEngine.SourceDocument)) return jsEngine.DocumentFacade!;
            return jsEngine.FacadeFor(doc) ?? jsEngine.DocumentFacade!;
        }
        return jsEngine.DocumentState.ForDomNode(node) is { } projection
            ? JsElement.For(jsEngine.RawEngine, projection)
            : jsEngine.DocumentFacade;
    }

    /// <summary>The LayoutNode a boundary argument refers to: element wrappers carry their
    /// own node; document facades map to their dedicated #document boundary sentinel.</summary>
    internal LayoutNode NodeOf(JsValue? value)
    {
        var obj = value?.ToObject();
        if (obj is JsElement element) return element.Node;
        if (obj is JsDocument document) return document.DocumentBoundaryNode;
        throw JsErrors.Native(_engine, "TypeError", "The value is not a Node.");
    }

    public void setStart(JsValue node, int offset)
    {
        var target = NodeOf(node);
        if (DomDocument() is { } document && target.DomNode is not null)
        {
            SetBoundaryDom(document, target, offset, isStart: true);
            return;
        }
        StartNodeField = target;
        StartOffsetField = Math.Max(0, offset);
        CollapseIfNeeded();
    }

    public void setEnd(JsValue node, int offset)
    {
        var target = NodeOf(node);
        if (DomDocument() is { } document && target.DomNode is not null)
        {
            SetBoundaryDom(document, target, offset, isStart: false);
            return;
        }
        EndNodeField = target;
        EndOffsetField = Math.Max(0, offset);
        CollapseIfNeeded();
    }

    /// <summary>DOM §5.5 "set the start or end": a doctype container throws, an offset past
    /// the node's length throws IndexSizeError, and a point past the opposite end collapses
    /// the range to the new point (root mismatch included).</summary>
    private void SetBoundaryDom(IDocument document, LayoutNode target, int offset, bool isStart)
    {
        var dom = DomNodeOf(target)!;
        if (dom is IDocumentType)
            throw JsErrors.Dom(_engine, "InvalidNodeTypeError", "The container is a doctype.");
        if (offset > NodeLength(dom))
            throw JsErrors.Dom(_engine, "IndexSizeError", "The offset is greater than the node's length.");
        var opposite = isStart
            ? (DomNodeOf(EndNodeField)!, EndOffsetField) : (DomNodeOf(StartNodeField)!, StartOffsetField);
        var differentRoot = !ReferenceEquals(RootOfDom(dom), RootOfDom(opposite.Item1));
        var pointAfterOpposite = differentRoot ? 0 : PositionAfterDom((dom, offset), opposite);
        if ((differentRoot || pointAfterOpposite >= 0) && isStart)
        {
            // The new start is in a different tree or at/after the current end: the end moves to it.
            EndNodeField = target;
            EndOffsetField = offset;
        }
        else if ((differentRoot || pointAfterOpposite <= 0) && !isStart)
        {
            StartNodeField = target;
            StartOffsetField = offset;
        }
        if (isStart) { StartNodeField = target; StartOffsetField = offset; }
        else { EndNodeField = target; EndOffsetField = offset; }
    }

    private void SetStart(LayoutNode node, int offset)
    {
        StartNodeField = node;
        StartOffsetField = Math.Max(0, offset);
        CollapseIfNeeded();
    }

    /// <summary>The direct node+offset entry for internal callers (selection's editing range)
    /// that already hold a LayoutNode.</summary>
    internal void SetStartDirect(LayoutNode node, int offset) => SetStart(node, offset);

    private void SetEnd(LayoutNode node, int offset)
    {
        EndNodeField = node;
        EndOffsetField = Math.Max(0, offset);
        CollapseIfNeeded();
    }

    private (LayoutNode Parent, int Index) ParentIndexDom(LayoutNode node)
    {
        var dom = DomNodeOf(node)!;
        var parent = dom.Parent ?? throw JsErrors.Dom(_engine, "InvalidNodeTypeError", "No parent.");
        return WrapParentIndex(parent, IndexOfDom(parent, dom));
    }

    private (LayoutNode Parent, int Index) WrapParentIndex(INode parentDom, int index)
    {
        var jsEngine = JsEngine.For(_engine)!;
        LayoutNode parentLayout;
        if (parentDom is IDocument parentDoc)
        {
            var facade = ReferenceEquals(parentDoc, jsEngine.SourceDocument)
                ? jsEngine.DocumentFacade!
                : (jsEngine.FacadeFor(parentDoc) ?? jsEngine.DocumentFacade!);
            parentLayout = facade.DocumentBoundaryNode;
        }
        else
            parentLayout = jsEngine.DocumentState.ForDomNode(parentDom);
        return (parentLayout, index);
    }

    public void setStartBefore(JsValue? node)
    {
        var target = NodeOf(node);
        if (DomDocument() is { } document && target.DomNode is not null)
        {
            var (parentLayout, index) = ParentIndexDom(target);
            SetBoundaryDom(document, parentLayout, index, isStart: true);
            return;
        }
        if (target.Parent is not { } parent) throw JsErrors.Dom(_engine, "InvalidNodeTypeError", "No parent.");
        SetStart(parent, parent.Children.IndexOf(target));
    }

    public void setStartAfter(JsValue? node)
    {
        var target = NodeOf(node);
        if (DomDocument() is { } document && target.DomNode is not null)
        {
            var (parentLayout, index) = ParentIndexDom(target);
            SetBoundaryDom(document, parentLayout, index + 1, isStart: true);
            return;
        }
        if (target.Parent is not { } parent) throw JsErrors.Dom(_engine, "InvalidNodeTypeError", "No parent.");
        SetStart(parent, parent.Children.IndexOf(target) + 1);
    }

    public void setEndBefore(JsValue? node)
    {
        var target = NodeOf(node);
        if (DomDocument() is { } document && target.DomNode is not null)
        {
            var (parentLayout, index) = ParentIndexDom(target);
            SetBoundaryDom(document, parentLayout, index, isStart: false);
            return;
        }
        if (target.Parent is not { } parent) throw JsErrors.Dom(_engine, "InvalidNodeTypeError", "No parent.");
        SetEnd(parent, parent.Children.IndexOf(target));
    }

    public void setEndAfter(JsValue? node)
    {
        var target = NodeOf(node);
        if (DomDocument() is { } document && target.DomNode is not null)
        {
            var (parentLayout, index) = ParentIndexDom(target);
            SetBoundaryDom(document, parentLayout, index + 1, isStart: false);
            return;
        }
        if (target.Parent is not { } parent) throw JsErrors.Dom(_engine, "InvalidNodeTypeError", "No parent.");
        SetEnd(parent, parent.Children.IndexOf(target) + 1);
    }

    public void collapse(bool toStart = false)
    {
        if (toStart) { EndNodeField = StartNodeField; EndOffsetField = StartOffsetField; }
        else { StartNodeField = EndNodeField; StartOffsetField = EndOffsetField; }
    }

    public void selectNode(JsValue? node)
    {
        var target = NodeOf(node);
        if (DomDocument() is not null && target.DomNode is not null)
        {
            var (parentLayout, index) = ParentIndexDom(target);
            StartNodeField = parentLayout;
            StartOffsetField = index;
            EndNodeField = parentLayout;
            EndOffsetField = index + 1;
            return;
        }
        if (target.Parent is not { } parent) throw JsErrors.Dom(_engine, "InvalidNodeTypeError", "No parent.");
        StartNodeField = parent;
        StartOffsetField = parent.Children.IndexOf(target);
        EndNodeField = parent;
        EndOffsetField = StartOffsetField + 1;
    }

    public void selectNodeContents(JsValue? node)
    {
        var target = NodeOf(node);
        if (DomDocument() is not null && target.DomNode is { } dom)
        {
            if (dom is IDocumentType)
                throw JsErrors.Dom(_engine, "InvalidNodeTypeError", "The container is a doctype.");
            StartNodeField = target;
            StartOffsetField = 0;
            EndNodeField = target;
            EndOffsetField = NodeLength(dom);
            return;
        }
        StartNodeField = target;
        StartOffsetField = 0;
        EndNodeField = target;
        EndOffsetField = target.Children.Count;
    }

    private void CollapseIfNeeded()
    {
        // Start after end (DOM §5.7 setStart / §5.8 setEnd): the END moves to the new START —
        // the range collapses to the later point. Copying the end into the start instead
        // collapsed to the earlier point and the setStart sanity checks in the Range suite
        // read the wrong container.
        if (DocumentOrder(StartNodeField, StartOffsetField, EndNodeField, EndOffsetField) > 0)
        {
            (EndNodeField, EndOffsetField) = (StartNodeField, StartOffsetField);
        }
    }

    // ---- DOM §5.2 boundary-point position ----

    private static int IndexOfDom(INode parent, INode node)
    {
        var children = parent.ChildNodes;
        for (var i = 0; i < children.Length; i++)
            if (ReferenceEquals(children[i], node)) return i;
        return -1;
    }

    private static INode? CommonAncestorDom(INode start, INode end)
    {
        var chain = new List<INode>();
        for (var p = (INode?)start; p != null; p = p.Parent) chain.Add(p);
        for (var p = (INode?)end; p != null; p = p.Parent)
            if (chain.Contains(p)) return p;
        return null;
    }

    /// <summary>The position of boundary point (n1, o1) relative to (n2, o2): −1 before,
    /// 0 equal, +1 after (DOM §5.2). Both nodes must share a root; the ancestors resolve
    /// through the child index at the divergence point.</summary>
    private static int ComparePointsDom((INode Node, int Offset) a, (INode Node, int Offset) b)
    {
        if (ReferenceEquals(a.Node, b.Node)) return a.Offset.CompareTo(b.Offset);
        var aChain = new List<INode>();
        for (var p = (INode?)a.Node; p != null; p = p.Parent) aChain.Add(p);
        aChain.Reverse();
        var bChain = new List<INode>();
        for (var p = (INode?)b.Node; p != null; p = p.Parent) bChain.Add(p);
        bChain.Reverse();
        var common = 0;
        while (common < aChain.Count && common < bChain.Count &&
               ReferenceEquals(aChain[common], bChain[common])) common++;
        if (common == bChain.Count) return 1;  // a's node is a descendant of b's node → after
        if (common == aChain.Count) return -1; // a's node is an ancestor of b's node
        var aIndex = IndexOfDom(aChain[common].Parent!, aChain[common]);
        var bIndex = IndexOfDom(bChain[common].Parent!, bChain[common]);
        // At the shared ancestor, an offset before the child index places the boundary
        // before the other point; at or after it places it after (the child's subtree).
        return aIndex.CompareTo(bIndex) switch
        {
            var d when d != 0 => d,
            _ => 0,
        };
    }

    /// <summary>+1 when (a) is strictly after (b), 0 equal, −1 before — offsets participate:
    /// within a shared ancestor the child index at the offset decides.</summary>
    private static int PositionAfterDom((INode Node, int Offset) a, (INode Node, int Offset) b)
    {
        if (ReferenceEquals(a.Node, b.Node)) return a.Offset.CompareTo(b.Offset);
        // Ancestor relationship: (ancestor, offset) vs (descendant, any) — the offset
        // compares against the descendant's child index along the path.
        if (IsInclusiveAncestorDom(a.Node, b.Node))
        {
            var child = b.Node;
            while (!ReferenceEquals(child.Parent, a.Node)) child = child.Parent!;
            return a.Offset.CompareTo(IndexOfDom(a.Node, child)) <= 0 ? -1 : 1;
        }
        if (IsInclusiveAncestorDom(b.Node, a.Node))
        {
            var child = a.Node;
            while (!ReferenceEquals(child.Parent, b.Node)) child = child.Parent!;
            // Reversing the spec's position((ancestor, offset) rel (descendant, any)):
            // (child's index < offset) places the ancestor boundary AFTER the descendant
            // point, so the descendant point reads after whenever the offset does not
            // exceed the child's index (equality is the boundary right at the child).
            return b.Offset.CompareTo(IndexOfDom(b.Node, child)) > 0 ? -1 : 1;
        }
        var aChain = new List<INode>();
        for (var p = (INode?)a.Node; p != null; p = p.Parent) aChain.Add(p);
        aChain.Reverse();
        var bChain = new List<INode>();
        for (var p = (INode?)b.Node; p != null; p = p.Parent) bChain.Add(p);
        bChain.Reverse();
        var common = 0;
        while (common < aChain.Count && common < bChain.Count &&
               ReferenceEquals(aChain[common], bChain[common])) common++;
        var aIdx = IndexOfDom(aChain[common].Parent!, aChain[common]);
        var bIdx = IndexOfDom(bChain[common].Parent!, bChain[common]);
        return aIdx.CompareTo(bIdx);
    }

    private static bool IsInclusiveAncestorDom(INode ancestor, INode node)
    {
        for (var p = (INode?)node; p != null; p = p.Parent)
            if (ReferenceEquals(p, ancestor)) return true;
        return false;
    }

    public short compareBoundaryPoints(short how, JsRange other)
    {
        if (DomDocument() is { } && other.DomDocument() is { })
        {
            if (how is not (0 or 1 or 2 or 3))
                throw JsErrors.Dom(_engine, "NotSupportedError", "Invalid comparison type.");
            (INode Node, int Offset) thisPoint = how switch
            {
                0 => (DomNodeOf(StartNodeField)!, StartOffsetField),
                1 => (DomNodeOf(EndNodeField)!, EndOffsetField),
                2 => (DomNodeOf(EndNodeField)!, EndOffsetField),
                _ => (DomNodeOf(StartNodeField)!, StartOffsetField),
            };
            (INode Node, int Offset) sourcePoint = how switch
            {
                0 => (other.DomNodeOf(other.StartNodeField)!, other.StartOffsetField),
                1 => (other.DomNodeOf(other.StartNodeField)!, other.StartOffsetField),
                2 => (other.DomNodeOf(other.EndNodeField)!, other.EndOffsetField),
                _ => (other.DomNodeOf(other.EndNodeField)!, other.EndOffsetField),
            };
            if (!ReferenceEquals(CommonAncestorDom(thisPoint.Node, sourcePoint.Node)?.Parent is null
                    ? thisPoint.Node
                    : RootOfDom(thisPoint.Node), RootOfDom(sourcePoint.Node)))
                throw JsErrors.Dom(_engine, "WrongDocumentError", "The ranges are in different trees.");
            return (short)ComparePointsDom(thisPoint, sourcePoint);
        }
        var cmp = DocumentOrder(other.StartNodeField, other.StartOffsetField, StartNodeField, StartOffsetField);
        // how: 0=START_TO_START, 1=START_TO_END, 2=END_TO_END, 3=END_TO_START
        return how switch
        {
            0 => (short)DocumentOrder(StartNodeField, StartOffsetField, other.StartNodeField, other.StartOffsetField),
            1 => (short)DocumentOrder(StartNodeField, StartOffsetField, other.EndNodeField, other.EndOffsetField),
            2 => (short)DocumentOrder(EndNodeField, EndOffsetField, other.EndNodeField, other.EndOffsetField),
            3 => (short)cmp,
            _ => throw JsErrors.Dom(_engine, "NotSupportedError", "Invalid comparison type."),
        };
    }

    private static INode RootOfDom(INode node)
    {
        var root = node;
        while (root.Parent is { } parent) root = parent;
        return root;
    }

    // ---- DOM §5.5 deleteContents / extractContents / cloneContents ----

    private void ReplaceDataDom(ICharacterData node, int offset, int count, string data)
    {
        // DOM §4.10 replace data: the count clamps at the end of the data.
        if (offset > node.Length)
            throw JsErrors.Dom(_engine, "IndexSizeError", "The offset is greater than the data's length.");
        if (offset + count > node.Length) count = node.Length - offset;
        var before = node.Data[..offset];
        var after = node.Data[(offset + count)..];
        node.Data = before + data + after;
    }

    /// <summary>Removes the range's contents (DOM §5.5 deleteContents). When
    /// <paramref name="extractInto"/> is set, the removed content moves into that fragment in
    /// tree order (the extractContents algorithm) instead of being dropped.</summary>
    private void DeleteOrExtractDom(IDocumentFragment? extractInto)
    {
        var sc = DomNodeOf(StartNodeField)!;
        var ec = DomNodeOf(EndNodeField)!;
        var so = StartOffsetField;
        var eo = EndOffsetField;

        // Same container: a CharacterData container edits its own data; other containers
        // drop/extract the children in the offset window.
        if (ReferenceEquals(sc, ec))
        {
            if (sc is ICharacterData data)
            {
                if (extractInto is not null)
                {
                    var clone = ((IDocument)sc.Owner!).CreateTextNode(data.Data[so..eo]);
                    extractInto.AppendChild(clone);
                }
                ReplaceDataDom(data, so, eo - so, "");
                SyncTextProjection(StartNodeField);
                return;
            }
            var kids = sc.ChildNodes;
            for (var i = so; i < eo && i < kids.Length; i++)
            {
                var child = kids[so];
                if (extractInto is not null) extractInto.AppendChild(child);
                else sc.RemoveChild(child);
            }
            ReProjectContainer(sc);
            return;
        }

        var common = CommonAncestorDom(sc, ec)!;
        // The node list fully contained in the range, in tree order, topmost-first:
        // children of the common ancestor strictly between the two boundary ancestors,
        // plus every child of the containers past their offsets.
        var startAncestor = sc;
        while (!ReferenceEquals(startAncestor.Parent, common)) startAncestor = startAncestor.Parent!;
        var endAncestor = ec;
        while (!ReferenceEquals(endAncestor.Parent, common)) endAncestor = endAncestor.Parent!;
        var startIdx = IndexOfDom(common, startAncestor);
        var endIdx = IndexOfDom(common, endAncestor);

        // Partial start text: the container keeps its leading slice.
        if (sc is ICharacterData startText && so > 0)
        {
            if (extractInto is not null)
            {
                var clone = ((IDocument)sc.Owner!).CreateTextNode(startText.Data[so..]);
                extractInto.AppendChild(clone);
            }
            ReplaceDataDom(startText, so, startText.Length - so, "");
        }

        // Whole children of the start container from the offset on.
        while (sc.ChildNodes.Length > so && !(sc is ICharacterData))
        {
            var child = sc.ChildNodes[so];
            if (extractInto is not null) extractInto.AppendChild(child);
            else sc.RemoveChild(child);
        }

        // Children of the common ancestor between the two boundary ancestors, in order.
        var kids2 = common.ChildNodes;
        for (var i = startIdx + 1; i < endIdx; i++)
        {
            var child = kids2[startIdx + 1];
            if (extractInto is not null) extractInto.AppendChild(child);
            else common.RemoveChild(child);
        }

        // Whole children of the end container before its offset (walked from the front).
        if (ec is ICharacterData endText)
        {
            if (eo > 0)
            {
                if (extractInto is not null)
                {
                    var clone = ((IDocument)ec.Owner!).CreateTextNode(endText.Data[..eo]);
                    extractInto.AppendChild(clone);
                }
                ReplaceDataDom(endText, 0, eo, "");
            }
        }
        else
        {
            while (ec.ChildNodes.Length > 0)
            {
                var child = ec.ChildNodes[0];
                if (extractInto is not null) extractInto.AppendChild(child);
                else ec.RemoveChild(child);
            }
        }

        // The new boundary: (parent of the start ancestor, its index + 1) — DOM §5.5 step 7.
        var newParent = common;
        var newOffset = startIdx + 1;
        var (parentLayout, _) = WrapParentIndex(newParent, newOffset);
        StartNodeField = parentLayout;
        StartOffsetField = newOffset;
        EndNodeField = parentLayout;
        EndOffsetField = newOffset;
        ReProjectContainer(common);
    }

    /// <summary>Re-derives a mutated container's projection and syncs the stored boundaries
    /// onto the rebuilt LayoutNodes (identity survives re-projection).</summary>
    private void ReProjectContainer(INode container)
    {
        var jsEngine = JsEngine.For(_engine);
        if (jsEngine?.DocumentState is not { } state) return;
        if (container is IElement element) Parser.ReProjectChildren(element, state);
        if (StartNodeField.DomNode is null) SyncBoundaryProjection(StartNodeField);
        if (EndNodeField.DomNode is null) SyncBoundaryProjection(EndNodeField);
    }

    private void SyncBoundaryProjection(LayoutNode boundary)
    {
        // The stored boundary's LayoutNode went stale against the DOM (the node moved or its
        // parent's list was rebuilt): re-resolve through the state's first-bind registry.
        var jsEngine = JsEngine.For(_engine);
        if (jsEngine?.DocumentState is not { } state) return;
        var dom = DomNodeOf(boundary);
        if (dom is not null && state.FindBound(dom) is { } fresh && !ReferenceEquals(fresh, boundary))
        {
            if (ReferenceEquals(boundary, StartNodeField)) StartNodeField = fresh;
            if (ReferenceEquals(boundary, EndNodeField)) EndNodeField = fresh;
        }
    }

    private void SyncTextProjection(LayoutNode textLayout)
    {
        // A CharacterData edit changed the DOM data: the projection's folded text follows.
        if (textLayout.DomNode is ICharacterData data)
        {
            textLayout.TextOverride = data.Data;
            if (textLayout.Parent is { } parent && parent.DomNode is IElement element &&
                JsEngine.For(_engine)?.DocumentState is { } state)
                Parser.ReProjectChildren(element, state);
        }
    }

    public void deleteContents()
    {
        if (collapsed) return;
        if (DomDocument() is not null) { DeleteOrExtractDom(null); return; }
        ExtractLayout(retain: true);
    }

    /// <summary>The projection-walk removal used by synthetic-root engines (no authoritative
    /// DOM to mutate): splits folded text containers at the boundaries and lifts the enclosed
    /// LayoutNodes. When <paramref name="retain"/> is false the removed nodes are returned in
    /// tree order for extractContents.</summary>
    private List<LayoutNode> ExtractLayout(bool retain)
    {
        var extracted = new List<LayoutNode>();
        if (collapsed) return extracted;

        NormalizeLayoutBoundaries();

        if (ReferenceEquals(StartNodeField, EndNodeField))
        {
            if (StartNodeField.TagName == "#text")
            {
                var text = StartNodeField.Text ?? "";
                var removed = text[StartOffsetField..EndOffsetField];
                if (!retain) extracted.Add(new LayoutNode(null, "#text", removed, StartNodeField.Style) { DomNode = StartNodeField.DomNode });
                StartNodeField.SetOwnText(text[..StartOffsetField] + text[EndOffsetField..]);
            }
            else
            {
                for (var i = EndOffsetField - 1; i >= StartOffsetField; i--)
                {
                    var child = StartNodeField.Children[i];
                    StartNodeField.Children.RemoveAt(i);
                    if (!retain) extracted.Insert(0, child);
                }
            }
            return extracted;
        }

        // Partial start text.
        if (StartNodeField.TagName == "#text" && StartOffsetField < (StartNodeField.Text?.Length ?? 0))
        {
            var text = StartNodeField.Text ?? "";
            if (!retain) extracted.Add(new LayoutNode(null, "#text", text[StartOffsetField..], StartNodeField.Style) { DomNode = StartNodeField.DomNode });
            StartNodeField.SetOwnText(text[..StartOffsetField]);
        }

        // Whole children of the start container after the start offset.
        var startParent = StartNodeField;
        for (var i = startParent.Children.Count - 1; i >= StartOffsetField; i--)
        {
            var child = startParent.Children[i];
            startParent.Children.RemoveAt(i);
            if (!retain) extracted.Insert(0, child);
        }

        // Whole children of the end container before the end offset (reversed walk).
        var endParent = EndNodeField;
        if (endParent.TagName == "#text" && EndOffsetField > 0)
        {
            var text = endParent.Text ?? "";
            var removed = text[..Math.Min(EndOffsetField, text.Length)];
            if (!retain) extracted.Add(new LayoutNode(null, "#text", removed, endParent.Style) { DomNode = endParent.DomNode });
            endParent.SetOwnText(text[Math.Min(EndOffsetField, text.Length)..]);
        }
        else
        {
            for (var i = Math.Min(EndOffsetField, endParent.Children.Count) - 1; i >= 0; i--)
            {
                var child = endParent.Children[i];
                endParent.Children.RemoveAt(i);
                if (!retain) extracted.Insert(0, child);
            }
        }

        // Ancestors between the two containers: their in-range children lift out.
        var chain = new List<LayoutNode>();
        for (var p = (LayoutNode?)endParent; p != null; p = p.Parent) chain.Add(p);
        var ancestor = startParent.Parent;
        while (ancestor is not null && !ReferenceEquals(ancestor, endParent) && chain.Contains(ancestor))
        {
            var startIdx = ancestor.Children.IndexOf(startParent);
            for (var i = ancestor.Children.Count - 1; i > startIdx; i--)
            {
                var child = ancestor.Children[i];
                ancestor.Children.RemoveAt(i);
                if (!retain) extracted.Insert(0, child);
            }
            startParent = ancestor;
            ancestor = ancestor.Parent;
        }

        return extracted;
    }

    /// <summary>Clamps both boundaries into a canonical same-grain form: text containers keep
    /// character offsets; element containers keep child indices (an offset past the last child
    /// clamps to Children.Count).</summary>
    private void NormalizeLayoutBoundaries()
    {
        if (StartNodeField.TagName != "#text" && StartOffsetField > StartNodeField.Children.Count)
            StartOffsetField = StartNodeField.Children.Count;
        if (EndNodeField.TagName != "#text" && EndOffsetField > EndNodeField.Children.Count)
            EndOffsetField = EndNodeField.Children.Count;
    }

    public JsDocumentFragment extractContents()
    {
        var fragment = new LayoutNode(null, "#document-fragment", "", StartNodeField.Style);
        if (DomDocument() is { } document)
        {
            var domFragment = document.CreateDocumentFragment();
            DeleteOrExtractDom(domFragment);
            var jsEngine = JsEngine.For(_engine)!;
            var projection = jsEngine.DocumentState.ForDomNode(domFragment);
            return new JsDocumentFragment(_engine, projection);
        }
        foreach (var node in ExtractLayout(retain: false)) fragment.AddChild(node);
        return new JsDocumentFragment(_engine, fragment);
    }

    public JsDocumentFragment cloneContents()
    {
        var fragment = new LayoutNode(null, "#document-fragment", "", StartNodeField.Style);
        if (DomDocument() is { } document)
        {
            var domFragment = document.CreateDocumentFragment();
            CloneIntoDom(document, domFragment);
            var jsEngine = JsEngine.For(_engine)!;
            var projection = jsEngine.DocumentState.ForDomNode(domFragment);
            return new JsDocumentFragment(_engine, projection);
        }
        // Cloning the enclosed range contents (same-document case simplified: full children).
        if (ReferenceEquals(StartNodeField, EndNodeField) && StartNodeField.TagName != "#text")
        {
            for (var i = StartOffsetField; i < EndOffsetField && i < StartNodeField.Children.Count; i++)
                fragment.AddChild(ShallowClone(StartNodeField.Children[i]));
        }
        return new JsDocumentFragment(_engine, fragment);
    }

    private void CloneIntoDom(IDocument document, IDocumentFragment fragment)
    {
        var sc = DomNodeOf(StartNodeField)!;
        var ec = DomNodeOf(EndNodeField)!;
        var so = StartOffsetField;
        var eo = EndOffsetField;
        if (ReferenceEquals(sc, ec))
        {
            if (sc is ICharacterData data)
            {
                var clone = document.CreateTextNode(data.Data[so..eo]);
                fragment.AppendChild(clone);
                return;
            }
            var kids = sc.ChildNodes;
            for (var i = so; i < eo && i < kids.Length; i++)
                fragment.AppendChild(kids[i].Clone(deep: true));
            return;
        }
        var common = CommonAncestorDom(sc, ec)!;
        var startAncestor = sc;
        while (!ReferenceEquals(startAncestor.Parent, common)) startAncestor = startAncestor.Parent!;
        var endAncestor = ec;
        while (!ReferenceEquals(endAncestor.Parent, common)) endAncestor = endAncestor.Parent!;
        var startIdx = IndexOfDom(common, startAncestor);
        var endIdx = IndexOfDom(common, endAncestor);

        if (sc is ICharacterData startText && so > 0)
            fragment.AppendChild(document.CreateTextNode(startText.Data[so..]));
        var scKids = sc.ChildNodes;
        for (var i = so; i < scKids.Length && !(sc is ICharacterData); i++)
            fragment.AppendChild(scKids[i].Clone(deep: true));
        for (var i = startIdx + 1; i < endIdx; i++)
            fragment.AppendChild(common.ChildNodes[i].Clone(deep: true));
        if (ec is ICharacterData endText)
        {
            if (eo > 0) fragment.AppendChild(document.CreateTextNode(endText.Data[..eo]));
        }
        else
        {
            var ecKids = ec.ChildNodes;
            for (var i = 0; i < eo && i < ecKids.Length; i++)
                fragment.AppendChild(ecKids[i].Clone(deep: true));
        }
    }

    private static LayoutNode ShallowClone(LayoutNode node) => new(null, node.TagName, node.Text, node.Style)
    {
        DomNode = node.DomNode,
    };

    public void insertNode(JsElement node)
    {
        if (DomDocument() is { } document)
        {
            InsertNodeDom(document, node);
            return;
        }
        var container = StartNodeField;
        if (container.TagName == "#text")
        {
            var text = container.Text ?? "";
            var offset = Math.Min(StartOffsetField, text.Length);
            container.SetOwnText(text[..offset]);
            var rest = text[offset..];
            if (container.Parent is { } parent)
            {
                var idx = parent.Children.IndexOf(container);
                var wrapper = node.Node;
                wrapper.Parent = parent;
                parent.Children.Insert(idx, wrapper);
                if (rest.Length > 0)
                {
                    var restNode = new LayoutNode(null, "#text", rest, container.Style) { DomNode = container.DomNode };
                    restNode.Parent = parent;
                    parent.Children.Insert(idx + 1, restNode);
                }
                return;
            }
        }
        var insertIdx = Math.Min(StartOffsetField, container.Children.Count);
        node.Node.Parent = container;
        container.Children.Insert(insertIdx, node.Node);
    }

    /// <summary>DOM §5.5 insertNode: the start container may be split (a text container
    /// splits at the offset, the insertion point becomes the new text node), the node (a
    /// fragment contributes its children) is pre-inserted with the validity checks, and a
    /// collapsed range's end follows the insertion point.</summary>
    private void InsertNodeDom(IDocument document, JsElement node)
    {
        var sc = DomNodeOf(StartNodeField)!;
        var so = StartOffsetField;
        if (sc is IProcessingInstruction or IComment)
            throw JsErrors.Dom(_engine, "HierarchyRequestError", "The container cannot host content.");

        INode? referenceNode;
        INode parent;
        var splitNew = false;
        if (sc is IText textNode)
        {
            if (textNode.Parent is null)
                throw JsErrors.Dom(_engine, "HierarchyRequestError", "The text container has no parent.");
            parent = textNode.Parent;
            referenceNode = textNode;
            splitNew = true;
        }
        else
        {
            parent = sc;
            referenceNode = so < sc.ChildNodes.Length ? sc.ChildNodes[so] : null;
        }

        // Pre-insert validity (DOM §4.2.3), against the fragments' element children.
        var insertDom = node.Node.DomNode ?? throw JsErrors.Dom(_engine, "TypeError", "The value is not a Node.");
        EnsurePreInsertValidityDom(parent, insertDom, referenceNode);

        if (splitNew && sc is IText splitSource)
        {
            referenceNode = splitSource.Split(so);
            SyncTextProjection(StartNodeField);
            StartNodeField = JsEngine.For(_engine)!.DocumentState.ForDomNode(referenceNode);
            StartOffsetField = 0;
        }
        if (ReferenceEquals(insertDom, referenceNode)) referenceNode = referenceNode!.NextSibling;
        var fragment = insertDom as IDocumentFragment;
        if (insertDom.Parent is { } existing) existing.RemoveChild(insertDom);
        var newOffset = referenceNode is null ? NodeLength(parent) : IndexOfDom(parent, referenceNode);
        newOffset += fragment is not null ? fragment.ChildNodes.Length : 1;
        if (fragment is not null)
        {
            // Move the fragment's children at the insertion point, then sync the projection.
            while (fragment.ChildNodes.Length > 0)
                parent.InsertBefore(fragment.ChildNodes[0], referenceNode);
        }
        else
        {
            parent.InsertBefore(insertDom, referenceNode);
        }
        ReProjectContainer(parent);
        if (collapsed)
        {
            EndNodeField = StartNodeField;
            EndOffsetField = StartOffsetField;
        }
    }

    /// <summary>DOM §4.2.3 ensure-pre-insert-validity, the subset the insert path needs:
    /// parent kind, host-including ancestry, child parentage and document-child rules.</summary>
    private void EnsurePreInsertValidityDom(INode parent, INode node, INode? child)
    {
        if (parent is not IDocument and not IDocumentFragment and not IElement)
            throw JsErrors.Dom(_engine, "HierarchyRequestError", "The container cannot host children.");
        if (IsInclusiveAncestorDom(node, parent))
            throw JsErrors.Dom(_engine, "HierarchyRequestError", "The node is an ancestor of the container.");
        if (child is not null && !ReferenceEquals(child.Parent, parent))
            throw JsErrors.Dom(_engine, "NotFoundError", "The reference node is not a child of the container.");
        if (node is not IDocumentFragment and not IDocumentType and not IElement and not ICharacterData)
            throw JsErrors.Dom(_engine, "HierarchyRequestError", "The node cannot be inserted.");
        if (parent is IDocument document)
        {
            if (node is IText) throw JsErrors.Dom(_engine, "HierarchyRequestError", "A document cannot host text.");
            if (node is IElement && document.DocumentElement is not null)
                throw JsErrors.Dom(_engine, "HierarchyRequestError", "The document already has a document element.");
            if (node is IDocumentFragment)
            {
                var elements = 0;
                foreach (var c in node.ChildNodes)
                {
                    if (c is IText) throw JsErrors.Dom(_engine, "HierarchyRequestError", "A document cannot host text through a fragment.");
                    if (c is IElement) elements++;
                }
                if (elements > 1 || (elements == 1 && document.DocumentElement is not null))
                    throw JsErrors.Dom(_engine, "HierarchyRequestError", "The document cannot host the fragment's children.");
            }
        }
    }

    public string toString()
    {
        // DOM §5.5 stringification: the text data the range covers, over the real tree when
        // one exists (the projection's folded text cannot represent character offsets).
        if (DomDocument() is { })
        {
            var sc = DomNodeOf(StartNodeField)!;
            var ec = DomNodeOf(EndNodeField)!;
            var so = StartOffsetField;
            var eo = EndOffsetField;
            if (ReferenceEquals(sc, ec) && sc is IText same)
                return same.Data[so..Math.Min(eo, same.Data.Length)];
            var sb = new System.Text.StringBuilder();
            if (sc is IText startText) sb.Append(startText.Data[so..]);
            // Contained text nodes: everything strictly after the start point and before
            // the end point, in tree order.
            var common = CommonAncestorDom(sc, ec)!;
            CollectTextDom(common, sc, ec, so, eo, sb);
            if (ec is IText endText) sb.Append(endText.Data[..Math.Min(eo, endText.Data.Length)]);
            return sb.ToString();
        }
        if (collapsed) return "";
        if (ReferenceEquals(StartNodeField, EndNodeField) && StartNodeField.TagName != "#text")
        {
            // Same element container: the text of children [start, end).
            var sb2 = new System.Text.StringBuilder();
            for (var i = StartOffsetField; i < EndOffsetField && i < StartNodeField.Children.Count; i++)
            {
                var child = StartNodeField.Children[i];
                if (child.TagName == "#text") sb2.Append(child.Text ?? "");
                else AppendAllText(sb2, child);
            }
            return sb2.ToString();
        }
        var sbLayout = new System.Text.StringBuilder();
        var endReached = false;
        void Walk(LayoutNode node)
        {
            if (endReached) return;
            if (ReferenceEquals(node, EndNodeField))
            {
                var text = node.Text ?? "";
                if (node.TagName == "#text")
                {
                    // PR-S5-5: when start and end are the same text node, the range covers
                    // [StartOffsetField, EndOffsetField) — not [0, EndOffsetField). The old
                    // code read from index 0, so (text,1)-(text,3) on "hello" returned "hel"
                    // instead of "el".
                    var startIdx = ReferenceEquals(node, StartNodeField) ? StartOffsetField : 0;
                    sbLayout.Append(text[Math.Min(startIdx, text.Length)..Math.Min(EndOffsetField, text.Length)]);
                }
                else for (var i = 0; i < Math.Min(EndOffsetField, node.Children.Count); i++) Walk(node.Children[i]);
                endReached = true;
                return;
            }
            var isText = node.TagName == "#text";
            var from = ReferenceEquals(node, StartNodeField)
                ? Math.Min(StartOffsetField, isText ? (node.Text?.Length ?? 0) : node.Children.Count)
                : 0;
            if (node.Children.Count == 0 || isText)
            {
                var text = node.Text ?? "";
                sbLayout.Append(text[Math.Min(from, text.Length)..]);
                return;
            }
            for (var i = from; i < node.Children.Count; i++) Walk(node.Children[i]);
        }
        Walk(StartNodeField);
        return sbLayout.ToString();
    }

    private void CollectTextDom(INode node, INode sc, INode ec, int so, int eo, System.Text.StringBuilder sb)
    {
        foreach (INode child in node.ChildNodes)
        {
            if (child is not IText text)
            {
                CollectTextDom(child, sc, ec, so, eo, sb);
                continue;
            }
            // A text child is covered when it lies strictly within the boundaries.
            if (IsAfterStartDom(child, sc, so) && IsBeforeEndDom(child, ec, eo))
                sb.Append(text.Data);
        }
    }

    private static bool IsAfterStartDom(INode node, INode sc, int so)
    {
        if (ReferenceEquals(node, sc)) return false;
        var pos = PositionAfterDom((node, 0), (sc, so));
        return pos > 0;
    }

    private static bool IsBeforeEndDom(INode node, INode ec, int eo)
    {
        if (ReferenceEquals(node, ec)) return false;
        var pos = PositionAfterDom((node, NodeLength(node)), (ec, eo));
        return pos < 0;
    }

        private static void AppendAllText(System.Text.StringBuilder sb, LayoutNode node)
    {
        // The projection folds a leaf's text into its own Text (a P's content is P.Text, no
        // #text child), so a leaf reads its folded text directly.
        if (node.Children.Count == 0 || node.TagName == "#text") { sb.Append(node.Text ?? ""); return; }
        foreach (var c in node.Children) AppendAllText(sb, c);
    }

    // ---- DOM §5.5 point membership ----

    /// <summary>DOM §5.5 isPointInRange: the point must share the range's root, be a valid
    /// boundary point, and sit between the start and end.</summary>
    public bool isPointInRange(JsElement? node, int offset)
    {
        if (node is null) throw JsErrors.Native(_engine, "TypeError", "The value is not a Node.");
        if (DomDocument() is not null)
        {
            var dom = node.Node.DomNode;
            if (dom is null) return false;
            if (!ReferenceEquals(RootOfDom(dom), RootOfDom(DomNodeOf(StartNodeField)!))) return false;
            if (dom is IDocumentType)
                throw JsErrors.Dom(_engine, "InvalidNodeTypeError", "The node is a doctype.");
            if (offset > NodeLength(dom))
                throw JsErrors.Dom(_engine, "IndexSizeError", "The offset is greater than the node's length.");
            var point = (dom, offset);
            return PositionAfterDom(point, (DomNodeOf(StartNodeField)!, StartOffsetField)) >= 0 &&
                   PositionAfterDom(point, (DomNodeOf(EndNodeField)!, EndOffsetField)) <= 0;
        }
        // Layout fallback: tree-order containment of the point.
        var target = node.Node;
        if (DocumentOrder(target, offset, StartNodeField, StartOffsetField) < 0) return false;
        if (DocumentOrder(target, offset, EndNodeField, EndOffsetField) > 0) return false;
        return true;
    }

    /// <summary>DOM §5.5 comparePoint: −1 before the range, 0 inside, +1 after.</summary>
    public short comparePoint(JsElement? node, int offset)
    {
        if (node is null) throw JsErrors.Native(_engine, "TypeError", "The value is not a Node.");
        if (DomDocument() is not null)
        {
            var dom = node.Node.DomNode ?? throw JsErrors.Dom(_engine, "WrongDocumentError", "The node is in another tree.");
            if (!ReferenceEquals(RootOfDom(dom), RootOfDom(DomNodeOf(StartNodeField)!)))
                throw JsErrors.Dom(_engine, "WrongDocumentError", "The node is in another tree.");
            if (dom is IDocumentType)
                throw JsErrors.Dom(_engine, "InvalidNodeTypeError", "The node is a doctype.");
            if (offset > NodeLength(dom))
                throw JsErrors.Dom(_engine, "IndexSizeError", "The offset is greater than the node's length.");
            var point = (dom, offset);
            if (PositionAfterDom(point, (DomNodeOf(StartNodeField)!, StartOffsetField)) < 0) return -1;
            if (PositionAfterDom(point, (DomNodeOf(EndNodeField)!, EndOffsetField)) > 0) return 1;
            return 0;
        }
        var target = node.Node;
        if (DocumentOrder(target, offset, StartNodeField, StartOffsetField) < 0) return -1;
        if (DocumentOrder(target, offset, EndNodeField, EndOffsetField) > 0) return 1;
        return 0;
    }

    /// <summary>DOM §5.5 intersectsNode: whether the node's extent overlaps the range.</summary>
    public bool intersectsNode(JsElement? node)
    {
        if (node is null) throw JsErrors.Native(_engine, "TypeError", "The value is not a Node.");
        if (DomDocument() is not null)
        {
            var dom = node.Node.DomNode;
            if (dom is null) return false;
            if (!ReferenceEquals(RootOfDom(dom), RootOfDom(DomNodeOf(StartNodeField)!))) return false;
            var parent = dom.Parent;
            if (parent is null) return true;
            var offset = IndexOfDom(parent, dom);
            var beforeEnd = PositionAfterDom((parent, offset), (DomNodeOf(EndNodeField)!, EndOffsetField)) < 0;
            var afterStart = PositionAfterDom((parent, offset + 1), (DomNodeOf(StartNodeField)!, StartOffsetField)) > 0;
            return beforeEnd && afterStart;
        }
        var target = node.Node;
        if (target.Parent is { } parentLayout)
        {
            var idx = parentLayout.Children.IndexOf(target);
            var beforeEnd = DocumentOrder(parentLayout, idx, EndNodeField, EndOffsetField) < 0;
            var afterStart = DocumentOrder(parentLayout, idx + 1, StartNodeField, StartOffsetField) > 0;
            return beforeEnd && afterStart;
        }
        return true;
    }

    /// <summary>Document-order comparison over the projection: negative when (n1, o1) precedes (n2, o2).
    /// The layout fallback for synthetic-root engines — the authoritative path uses
    /// ComparePointsDom.</summary>
    internal static int DocumentOrder(LayoutNode n1, int o1, LayoutNode n2, int o2)
    {
        if (ReferenceEquals(n1, n2)) return o1.CompareTo(o2);
        // Walk n1's ancestor chain; check n2's containment.
        var chain = new List<LayoutNode>();
        for (var p = (LayoutNode?)n1; p != null; p = p.Parent) chain.Add(p);
        for (var p = (LayoutNode?)n2; p != null; p = p.Parent)
            if (chain.Contains(p))
            {
                // Common ancestor found: compare the child indices on the way down. A node
                // that IS the common ancestor compares through its parent's child index (the
                // node itself is not its own child — IndexOf(node) on the same node reads -1).
                var ancestor = p;
                var child1 = ReferenceEquals(ancestor, n1) ? null : AncestorChild(ancestor, n1);
                var child2 = ReferenceEquals(ancestor, n2) ? null : AncestorChild(ancestor, n2);
                if (child1 is null && child2 is null) return 0;
                if (child1 is null)
                {
                    // n1 is the ancestor: it precedes any child (a parent at offset o precedes
                    // its children only via the child comparison — n1's position is before
                    // child2 in document order).
                    var i2 = ancestor.Children.IndexOf(child2!);
                    return o1 <= 0 && i2 >= 0 ? -1 : 1;
                }
                if (child2 is null)
                {
                    var i1 = ancestor.Children.IndexOf(child1!);
                    return i1 >= 0 ? 1 : -1;
                }
                if (ReferenceEquals(child1, child2))
                    return DocumentOrder(child1, o1, child2, o2);
                var index1 = ancestor.Children.IndexOf(child1);
                var index2 = ancestor.Children.IndexOf(child2);
                return index1.CompareTo(index2);
            }
        return 0; // disconnected
    }

    private static LayoutNode? AncestorChild(LayoutNode ancestor, LayoutNode node)
    {
        for (var p = (LayoutNode?)node; p != null; p = p.Parent)
            if (p.Parent == ancestor) return p;
        return null;
    }

    public JsRange cloneRange() => new(_engine)
    {
        StartNodeField = StartNodeField,
        StartOffsetField = StartOffsetField,
        EndNodeField = EndNodeField,
        EndOffsetField = EndOffsetField,
    };

    public void detach() { }
}

/// <summary>The DocumentFragment node (§4.4.2): a detached root holding moved/cloned nodes.
/// The child surface reads the authoritative DOM first — an extract/clone fragment built on
/// a real IDocumentFragment keeps its moved children visible there.</summary>
public class JsDocumentFragment
{
    private readonly Engine _engine;
    internal LayoutNode Node { get; }

    internal JsDocumentFragment(Engine engine, LayoutNode node)
    {
        _engine = engine;
        Node = node;
    }

    public JsElement? firstChild
    {
        get
        {
            var engine = JsEngine.For(_engine)!;
            if (Node.DomNode is { } dom && dom.ChildNodes.Length > 0)
                return JsElement.For(engine.RawEngine, engine.DocumentState.ForDomNode(dom.ChildNodes[0]));
            return JsElement.For(engine.RawEngine, Node.Children.Count > 0 ? Node.Children[0] : Node);
        }
    }

    public int childElementCount => Node.DomNode is { } dom
        ? dom.ChildNodes.OfType<IElement>().Count()
        : Node.Children.Count(c => !c.TagName.StartsWith('#'));

    public JsNodeList childNodes
    {
        get
        {
            var engine = JsEngine.For(_engine)!;
            if (Node.DomNode is { } dom)
                return new JsNodeList(() => dom.ChildNodes
                    .Select(c => JsElement.For(engine.RawEngine, engine.DocumentState.ForDomNode(c)))
                    .ToArray());
            return new JsNodeList(() => Node.Children
                .Select(c => JsElement.For(engine.RawEngine, c)).ToArray());
        }
    }
}
