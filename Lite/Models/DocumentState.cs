using AngleSharp.Css.Dom;
using AngleSharp.Dom;
using Lite.Network;

namespace Lite.Models;

/// <summary>Document-owned inputs for scripting and runtime style resolution.</summary>
internal sealed class DocumentState(IDocument? document, string address, string baseUrl,
    IReadOnlyList<Parser.CssRule> styleRules)
{
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<INode, LayoutNode> _layoutByDom = new();
    private LayoutNode? _renderRoot;
    internal LayoutNode? RenderRoot => _renderRoot;
    internal IDocument? Document { get; } = document;
    internal Scripting.JsEngine? Engine { get; set; }
    internal LayoutNode? ActiveElement { get; set; }
    /// <summary>The element that shows this document inside another one, set when it is painted;
    /// null for the top page.</summary>
    internal LayoutNode? FrameNode { get; set; }
    /// <summary>Whether the window hosting this document is the focused window — the state
    /// document.hasFocus() reports (HTML §7.4.1). Headless ruling: the conformance harness
    /// runs a single window that is always focused, so this defaults true; a host with real
    /// window-focus settability (or a test) sets it. Programmatic element focus does not
    /// change it — browsers keep hasFocus() false on an unfocused window even when
    /// activeElement is set.</summary>
    internal bool WindowFocused { get; set; } = true;
    internal Parser.ParseState? ParserContext { get; init; }
    internal BrowserSession? Session { get; init; }
    internal string Address { get; } = address;
    internal string Url { get; set; } = address;
    /// <summary>The document base URL (HTML §4.2.3): the first &lt;base href&gt; in tree
    /// order, parsed against the document address — the fallback base URL, which for srcdoc
    /// documents carries the embedder's base. Computed on read so dynamic &lt;base&gt;
    /// changes (attribute set, insertion, removal) are reflected without mutation hooks;
    /// with no such element, or when the parse fails, the construction-time base URL (the
    /// behavior base-less documents have always had) is returned. Resolving against
    /// <see cref="Address"/> rather than the construction value matches the parser's own
    /// parse-time resolution (Parser.ParseOpenedDocument) and avoids double-resolving a
    /// relative parse-time href.</summary>
    internal string BaseUrl => ResolveBaseUrl();

    private readonly string _constructionBaseUrl = baseUrl;

    private string ResolveBaseUrl()
    {
        var href = Document?.QuerySelector("base[href]")?.GetAttribute("href");
        if (href is null) return _constructionBaseUrl;
        return UrlUtils.Resolve(href, Address) ?? _constructionBaseUrl;
    }

    /// <summary>The canonical Encoding Standard name of the encoding the document bytes were
    /// decoded with (document.characterSet/inputEncoding/charset).</summary>
    internal string Charset { get; init; } = EncodingNames.Utf8;
    /// <summary>The response's MIME type: the XML parser reports every XML document as
    /// text/xml, but document.contentType (and createElement's namespace rule) follows what the
    /// server declared — application/xhtml+xml is an XHTML document.</summary>
    internal string? MediaType { get; init; }
    /// <summary>The rule set captured at parse time; refreshed when the rule set itself changes
    /// (a style sheet toggled disabled, a host control), so the dynamic resolver follows.</summary>
    internal IReadOnlyList<Parser.CssRule> StyleRules { get; private set; } = styleRules;

    internal void RefreshStyleRules(IReadOnlyList<Parser.CssRule> rules)
    {
        StyleRules = rules;
        _importantStyleRules = null;
        _styleAttributeIsSelected = null;
        SheetRules = null;
        SiblingStyles = Layout.SiblingStyles.For(this, SiblingStyles);
    }

    /// <summary>Restyles the neighbours of the elements a script adds, removes or moves; null when no
    /// selector reads the order of siblings.</summary>
    internal Layout.SiblingStyles? SiblingStyles { get; private set; }

    /// <summary>Called when the elements have just been styled for the first time.</summary>
    internal void TrackSiblings() => SiblingStyles = Layout.SiblingStyles.For(this);

    /// <summary>The style rules of the document's sheets that <see cref="Parser.RefreshDynamicRules"/>
    /// reads, collected once per rule set.</summary>
    internal List<Parser.SheetRule>? SheetRules { get; set; }

    private IReadOnlyList<Parser.CssRule>? _importantStyleRules;
    private bool? _styleAttributeIsSelected;

    // Every element.style write asks these two, so they are answered once per rule set.

    /// <summary>The rules with an !important declaration.</summary>
    internal IReadOnlyList<Parser.CssRule> ImportantStyleRules =>
        _importantStyleRules ??= StyleRules.Where(rule => rule.ImportantProps.Count > 0).ToList();

    /// <summary>Whether a selector reads the 'style' attribute.</summary>
    internal bool StyleAttributeIsSelected =>
        _styleAttributeIsSelected ??= StyleRules.Any(rule => Scripting.Dom.JsElement.SelectorReadsAttribute(rule.Selector, "style"));

    internal void Bind(LayoutNode root)
    {
        _renderRoot ??= root;
        var pending = new Stack<LayoutNode>();
        pending.Push(root);
        while (pending.TryPop(out var node))
        {
            node.DocumentState = this;
            if (node.DomNode is { } domNode)
                _layoutByDom.GetValue(domNode, _ => node);
            foreach (var child in node.Children) pending.Push(child);
            if (node.TemplateContent is { } content) pending.Push(content);
            // A ChildPage owns a separate document and keeps its own state.
        }
    }

    /// <summary>The rendering object already bound to a DOM node, if one exists — without
    /// creating a lazy projection. This is the reuse lookup for mutation re-projection:
    /// first-bind-wins means a parsed element keeps its LayoutNode identity across mutations,
    /// which is what lets re-projection survive the layout normalizers' anonymous wrappers.</summary>
    internal LayoutNode? FindBound(INode node)
        => _layoutByDom.TryGetValue(node, out var bound) ? bound : null;

    // A DOM node can have no rendering object (head, comments, detached nodes, etc.).
    // Its lightweight projection exists only for legacy rendering/interaction callers;
    // the AngleSharp node retains identity, content and tree ownership.
    internal LayoutNode ForDomNode(INode node)
    {
        return _layoutByDom.GetValue(node, key =>
        {
            var tag = key switch
            {
                IElement element => element.TagName.ToUpperInvariant(),
                ICDataSection => "#cdata",
                IText => "#text",
                IComment => "#comment",
                IDocumentType => "#document-type",
                IDocumentFragment => "#document-fragment",
                IProcessingInstruction => "#pi",
                _ => key.NodeName
            };
            var projection = new LayoutNode(null, tag, key.TextContent ?? string.Empty,
                _renderRoot?.Style ?? throw new InvalidOperationException("Document rendering root is not bound."))
            {
                DocumentState = this
            };
            // Copy the attributes BEFORE binding the DOM node: DomAttributeDictionary mirrors
            // writes back to the element, and enumerating element.Attributes while its own
            // SetAttribute runs would throw "Collection was modified".
            if (key is IElement elementNode)
            {
                foreach (var attribute in elementNode.Attributes)
                    projection.Attributes[attribute.Name] = attribute.Value;
                // The element gets its OWN computed cascade, not the borrowed render-root style:
                // the root's computed 'display' (block) used to pass off as the projection's own,
                // so a JS-created <span> laid out block-level. This is the same computation
                // Traverse performs for parsed elements (UA sheet block list, author rules) —
                // through the guarded path: AngleSharp's raw computation throws on declarations
                // it cannot convert (unitless font-shorthand line-height).
                projection.Style = Parser.ComputeCurrentStyleFor(elementNode);
            }
            else if (key is IText)
            {
                // Text projections get the same explicit inline the parser gives #text children
                // (they share their originating element's style object, which may not be inline).
                projection.StyleOverrides["display"] = "inline";
            }
            projection.DomNode = key;
            // Keep disconnected trees disconnected. A non-rendered ancestor is represented
            // lazily but is never inserted into the rendering children list.
            if (key.Parent is { } parent && parent is not IDocument)
                projection.Parent = ForDomNode(parent);
            return projection;
        });
    }
}
