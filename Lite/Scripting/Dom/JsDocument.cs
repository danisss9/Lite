using Lite.Scripting.Runtime;
using Lite.Models;
using Lite.QuickJs;
using AngleSharp.Dom;

namespace Lite.Scripting.Dom;

/// <summary>Full document proxy exposed to JavaScript.</summary>
public class JsDocument
{
    private Engine _engine;
    private LayoutNode _root;
    private AngleSharp.Dom.IDocument? _document;
    // Title store for facades over a synthetic root (no authoritative DOM): the root is not
    // bound to the source document's element, so there is no <title> element to reflect.
    private string? _title;
    internal bool HasAuthoritativeDom => _document is not null;
    private LayoutNode? _documentBoundaryNode;
    /// <summary>Dedicated sentinel LayoutNode representing #document itself (distinct from RootNode,
    /// which represents &lt;html&gt;) so Range boundary points on #document vs &lt;html&gt; never collide.</summary>
    internal LayoutNode DocumentBoundaryNode =>
        _documentBoundaryNode ??= new LayoutNode(null, "#document", "", _root.Style) { DomNode = _document };

    /// <summary>Whether this facade presents the page's own document (as opposed to an
    /// implementation-created or standalone document, which the Web IDL brand reports as
    /// Document rather than HTMLDocument).</summary>
    internal bool IsPageDocument => _document is { } doc && State is { } state && ReferenceEquals(doc, state.Document);

    private DocumentState? State => JsEngine.For(_engine)?.DocumentState;
    private JsElement Wrap(INode node) => JsElement.For(_engine, State!.ForDomNode(node));
    private JsHtmlAllCollection _all;

    public JsDocument(Engine engine, LayoutNode root) : this(engine, root, null) { }

    /// <summary>A facade over an explicitly-owned document: document.implementation's
    /// createHTMLDocument/createDocument produce a detached document whose document element is
    /// that document's root, so the authority is supplied instead of discovered.</summary>
    internal JsDocument(Engine engine, LayoutNode root, IDocument? document)
    {
        _engine = engine;
        _root = root;
        var source = document ?? JsEngine.For(engine)?.SourceDocument;
        _document = ReferenceEquals(root.DomNode, source?.DocumentElement) ? source : null;
        _all = new JsHtmlAllCollection(engine, root);
    }

    /// <summary>document.fonts — CSS Font Loading's FontFaceSet, reduced to what pages wait on.
    /// Lite loads a document's fonts synchronously while it styles and lays out, so the set is
    /// always "loaded" and <c>ready</c> is already resolved (table-anonymous-objects-214 and the
    /// css/CSS2 pages that take their screenshot after <c>document.fonts.ready</c>). One object
    /// per realm, so every facade answers the same set.</summary>
    public object fonts => _engine.Evaluate(
        "globalThis.__liteFontFaceSet ??= (() => { const s = { status: 'loaded', size: 0, " +
        "check() { return true; }, load() { return Promise.resolve([]); }, forEach() {}, has() { return false; }, " +
        "add() { return s; }, delete() { return false; }, clear() {}, addEventListener() {}, removeEventListener() {}, " +
        "dispatchEvent() { return true; }, onloading: null, onloadingdone: null, onloadingerror: null }; " +
        "s.ready = Promise.resolve(s); return s; })()");

    /// <summary>The frame-document identity contract (HTML §8.5.1): open()/write()/close() on
    /// an iframe's document keeps the SAME Document object — the facade a script captured
    /// before the stream began persists, with its backing (engine, root, source document)
    /// rebound to the parsed stream so post-close reads serve the written content.</summary>
    internal void RebindFrameDocument(Engine engine, LayoutNode root, IDocument? document)
    {
        _engine = engine;
        _root = root;
        var source = document ?? JsEngine.For(engine)?.SourceDocument;
        _document = ReferenceEquals(root.DomNode, source?.DocumentElement) ? source : null;
        _all = new JsHtmlAllCollection(engine, root);
    }

    /// <summary>K1 slice 2a: rebind the facade onto the render tree (see JsEngine.Adopt). The
    /// document adoption rule is the constructor's: the facade is authoritative only when the
    /// new root's DomNode IS the source document's document element. document.all's collection
    /// captured the old root and is rebuilt.</summary>
    internal void Adopt(LayoutNode root, IDocument? document)
    {
        var source = document ?? JsEngine.For(_engine)?.SourceDocument;
        _root = root;
        _document = ReferenceEquals(root.DomNode, source?.DocumentElement) ? source : _document;
        _all.Rebind(root);
    }

    /// <summary>document.implementation (DOM §4.5): the DOMImplementation of this document.</summary>
    public JsDomImplementation implementation => new(_engine, _document ?? State?.Document);

    // ---- identity ----
    public string nodeName => "#document";
    public int nodeType => 9;

    /// <summary>"loading" → "interactive" (DOMContentLoaded) → "complete" (load). The state lives
    /// on the page's JsEngine so every JsDocument facade over this document agrees.</summary>
    public string readyState => JsEngine.For(_engine)?.DocumentReadyState ?? "complete";
    public JsElement? documentElement => _document?.DocumentElement is { } element
        ? Wrap(element) : _root.Children.Count > 0 ? JsElement.For(_engine, _root) : null;
    public JsElement? doctype => _document?.Doctype is { } type ? Wrap(type) : null;
    public JsNodeList childNodes => new(() => _document is null
        ? Array.Empty<JsElement>() : _document.ChildNodes.Select(Wrap).ToArray());
    public JsElement? firstChild => _document?.FirstChild is { } child ? Wrap(child) : null;
    public JsElement? lastChild => _document?.LastChild is { } child ? Wrap(child) : null;

    // DOM §4.4 node-generic accessors on the document node itself: a document has no value,
    // no text content and no siblings (Node-properties asserts null, not undefined).
    public string? nodeValue => null;
    public string? textContent => null;
    public object? nextSibling => null;
    public object? previousSibling => null;

    /// <summary>A stable, live legacy collection with QuickJS [[IsHTMLDDA]] behavior.</summary>
    public JsValue all => _all.Value;

    /// <summary>Returns the window object (document.defaultView). Returned as a live JsValue:
    /// a CLR round-trip (ToObject) would hand the result converter a graph that cycles through
    /// globalThis and throw "Cyclic reference detected".</summary>
    /// <remarks>Cross-realm (an iframe's contentDocument read from the parent realm): the raw
    /// window JsValue is native to the child runtime and <c>ConvertToNative</c> refuses it
    /// ("JavaScript values cannot cross page runtimes"). In that case a <see cref="DefaultViewProxy"/>
    /// is returned instead — an <see cref="IJsDynamicMembers"/> host that the interop wraps in a
    /// JS Proxy resolving interface names to the <em>requesting</em> realm's real constructors
    /// (via <c>Eval</c>), so <c>assert_throws_dom</c>'s <c>e.constructor === constructor</c>
    /// identity check holds cross-realm. The proxy is cached per facade so repeated reads keep
    /// one identity.</remarks>
    public object? defaultView
    {
        get
        {
            // A document inside an iframe is read cross-realm from the parent realm: the raw
            // window JsValue is native to the child runtime and ConvertToNative refuses it
            // ("JavaScript values cannot cross page runtimes"). Answer a proxy that resolves
            // interface names to the REQUESTING realm's real constructors via Eval — which
            // satisfies assert_throws_dom's e.constructor === constructor identity check
            // (the rehomed error's constructor is the accessing realm's real DOMException).
            // The top-level document keeps the raw window JsValue so defaultView === window
            // holds. The proxy is cached per facade so repeated reads keep one identity.
            if (JsEngine.For(_engine)?.ParentContextEngine is not null)
                return _defaultViewProxy ??= new DefaultViewProxy(_engine);
            return _engine.GetValue("window");
        }
    }

    private DefaultViewProxy? _defaultViewProxy;

    /// <summary>A cross-realm window reference for <c>document.defaultView</c> when the
    /// document belongs to another realm. Resolves interface names (including
    /// <c>DOMException</c>) to the <em>requesting</em> realm's real constructors via
    /// <c>Eval</c> — not brand-checking constructors — because <c>assert_throws_dom</c>
    /// compares <c>e.constructor === constructor</c> by identity and the rehomed error's
    /// constructor is the accessing realm's real DOMException.</summary>
    private sealed class DefaultViewProxy : IJsDynamicMembers
    {
        private readonly Engine _docEngine;

        internal DefaultViewProxy(Engine docEngine) => _docEngine = docEngine;

        public QuickJsValue GetMember(QuickJsRealm requesting, string name)
        {
            if (string.IsNullOrEmpty(name)) return requesting.Undefined();
            // Interface names and error constructors resolve to the requesting realm's real
            // globals so cross-realm instanceof and constructor-identity checks behave exactly
            // as they do same-realm.
            if (name == "DOMException" || name == "TypeError" || name == "Error" ||
                WebIdlInterfaces.IsInterfaceName(name))
            {
                try { return requesting.Eval(name); }
                catch { return requesting.Undefined(); }
            }
            // S1 batch-15 Gap 1: function/property names (getComputedStyle, etc.) must
            // marshal from the child window into the requesting realm. The child window's
            // raw JsValue cannot cross runtimes directly, so we go through the child
            // JsEngine's window proxy marshaling (JsWindowProxy.MarshalAcrossRealms).
            var childJs = JsEngine.For(_docEngine);
            var parentJs = childJs?.ParentContextEngine;
            if (childJs is null || parentJs is null) return requesting.Undefined();
            try
            {
                var value = childJs.RawEngine.GetValue(name);
                if (value.IsUndefined()) return requesting.Undefined();
                return JsWindowProxy.MarshalAcrossRealms(
                    value, childJs.RawEngine, parentJs.RawEngine, requesting, name);
            }
            catch { return requesting.Undefined(); }
        }
    }

    public JsElement? body
    {
        get => _document?.Body is { } body ? Wrap(body) :
            _document?.QuerySelector("frameset") is { } frameset ? Wrap(frameset) :
            FindFirst(_root, n => n.TagName is "BODY" or "FRAMESET") is { } b ? JsElement.For(_engine, b) : null;
        set
        {
            // document.body setter: the value must be a body element (or null); it replaces
            // the current body as the document element's second child (after head) and the
            // projection is rebuilt from the DOM (document-color-01's cleanup re-adds body).
            if (_document is not { } doc || doc.DocumentElement is not { } html) return;
            var newBody = value?.Node.DomNode as IElement;
            if (newBody is not null && !string.Equals(newBody.LocalName, "body", StringComparison.OrdinalIgnoreCase))
                return;
            var current = doc.Body;
            if (current is not null && !ReferenceEquals(current, newBody)) html.RemoveChild(current);
            if (newBody is not null)
            {
                var reference = doc.Head?.NextSibling;
                if (!ReferenceEquals(newBody.Parent, html) || !ReferenceEquals(newBody, reference))
                    html.InsertBefore(newBody, reference);
            }
            if (State is { } state) Parser.ReProjectChildren(html, state);
        }
    }

    public JsElement? activeElement =>
        JsEngine.For(_engine)?.DocumentState.ActiveElement is { } active
            ? JsElement.For(_engine, active) : body;

    /// <summary>PR-S5-9: document.hasFocus() (HTML 5.0 §7.4.1). Returns true when the
    /// document or any element within it has focus. In this headless model the document
    /// has focus when an active element is set, or when the window is the foreground
    /// window (S4's BrowserWindow half tracks the window-level state; the document-level
    /// IDL binding reads DocumentState.ActiveElement as the primary signal).</summary>
    public bool hasFocus()
    {
        var state = JsEngine.For(_engine)?.DocumentState;
        return state?.ActiveElement is not null;
    }

    // ---- hit testing (CSSOM View §4) ----

    /// <summary>Node.contains over the document: null returns false, document.contains(document)
    /// returns true, and any node whose authoritative ancestor chain reaches this document
    /// returns true.</summary>
    public bool contains(JsValue? other)
    {
        if (other is null || other.IsNull() || other.IsUndefined()) return false;
        var obj = other.ToObject();
        if (ReferenceEquals(obj, this)) return true;
        if (obj is JsDocument otherDoc) return ReferenceEquals(otherDoc._document, _document) && _document is not null;
        if (obj is not JsElement elem)
            throw JsErrors.Dom(_engine, "TypeError", "Failed to execute 'contains' on 'Node': parameter 1 is not of type 'Node'.");
        if (_document is not null && elem.Node.DomNode is { } dom)
        {
            for (var p = (INode?)dom; p is not null; p = p.Parent)
                if (ReferenceEquals(p, _document)) return true;
            return false;
        }
        for (var n = elem.Node; n != null; n = n.Parent)
            if (ReferenceEquals(n, _root)) return true;
        return false;
    }

    /// <summary>DOM §4.4 Node.compareDocumentPosition on Document.</summary>
    public int compareDocumentPosition(JsValue? other)
    {
        if (other is null || other.IsNull() || other.IsUndefined())
            throw JsErrors.Dom(_engine, "TypeError", "The value is not a Node.");
        var obj = other.ToObject();
        if (ReferenceEquals(obj, this)) return 0;
        if (_document is not null)
        {
            if (obj is JsDocument otherDoc && otherDoc._document is { } od)
                return ReferenceEquals(_document, od)
                    ? 0
                    : JsElement.ComparePositionDom(_document, od, _root.NodeKey, otherDoc._root.NodeKey);
            if (obj is JsElement elem && elem.Node.DomNode is { } otherDom)
                return JsElement.ComparePositionDom(_document, otherDom, _root.NodeKey, elem.Node.NodeKey);
        }
        throw JsErrors.Dom(_engine, "TypeError", "The value is not a Node.");
    }

    /// <summary>elementsFromPoint: the hit element and its ancestors (deepest first). The hit
    /// follows CSS 2.1 Appendix E paint order (<see cref="Lite.Layout.Viewport.HitTest"/>);
    /// the ancestors are the DOM's, so a block broken out of an inline (§9.2.1.1) still lists
    /// that inline (block-in-inline-hittest-002).</summary>
    public JsElement[] elementsFromPoint(double x, double y)
    {
        var engine = JsEngine.For(_engine);
        engine?.EnsureLayout();
        var viewport = engine?.Viewport ?? new Lite.Layout.Viewport();
        var target = viewport.HitTest(_root, (float)x, (float)y);
        if (target is null) return [];
        var chain = new List<JsElement>();
        if ((target.DomNode ?? target.SplitFrom?.DomNode) is IElement element && State is { } state)
        {
            for (var e = element; e is not null; e = e.ParentElement)
                chain.Add(JsElement.For(_engine, state.ForDomNode(e)));
            return chain.ToArray();
        }
        for (var n = target; n != null; n = n.SplitFrom ?? n.Parent)
            chain.Add(JsElement.For(_engine, n));
        return chain.ToArray();
    }

    public JsElement? elementFromPoint(double x, double y)
    {
        var chain = elementsFromPoint(x, y);
        return chain.Length > 0 ? chain[0] : null;
    }

    public JsElement? head => _document?.Head is { } head ? Wrap(head) :
        FindFirst(_root, n => n.TagName == "HEAD") is { } h ? JsElement.For(_engine, h) : null;

    /// <summary>The currently executing script element, or null outside script execution
    /// (timers, microtasks, module code) — HTML §4.11.1.</summary>
    public JsElement? currentScript =>
        JsEngine.For(_engine)?.CurrentScriptNode is { } node ? JsElement.For(_engine, node) : null;

    // ---- selectors ----
    public JsElement? getElementById(string id)
    {
        if (_document is not null)
            return _document.GetElementById(id) is { } element ? Wrap(element) : null;
        var node = FindById(_root, id);
        return node is null ? null : JsElement.For(_engine, node);
    }

    public JsElement? querySelector(string selector) => _document is not null
        ? JsElement.FirstMatch(_engine, _document, selector) is { } element ? Wrap(element) : null
        : SelectorEngine.QuerySelector(_root, selector, _engine);

    public JsNodeList querySelectorAll(string selector)
    {
        var snapshot = _document is not null
            ? _document.QuerySelectorAll(selector).Where(e => !JsElement.IsOriginSheet(_engine, e))
                .Select(Wrap).ToArray()
            : SelectorEngine.QuerySelectorAll(_root, selector, _engine);
        return new JsNodeList(() => snapshot);
    }

    public JsHtmlCollection getElementsByTagName(string tagName)
    {
        var tag = tagName.ToUpperInvariant();
        return new JsHtmlCollection(() => _document is not null
            ? _document.QuerySelectorAll("*").Where(e => JsElement.TagNameMatches(e, tagName)
                    && !JsElement.IsOriginSheet(_engine, e))
                .Select(Wrap).ToArray()
            : FindAll(_root, n => tag == "*" || n.TagName == tag)
                .Select(n => JsElement.For(_engine, n)).ToArray());
    }

    public JsHtmlCollection getElementsByTagNameNS(string? namespaceURI, string localName)
    {
        return new JsHtmlCollection(() => _document is not null
            ? _document.QuerySelectorAll("*").Where(e => JsElement.MatchesNamespace(e, namespaceURI)
                    && (localName == "*" || e.LocalName == localName)
                    && !JsElement.IsOriginSheet(_engine, e)).Select(Wrap).ToArray()
            : FindAll(_root, n => !n.TagName.StartsWith('#') && JsElement.MatchesNamespace(n.DomNode, namespaceURI)
                    && (localName == "*" || JsElement.NodeLocalName(n) == localName))
                .Select(n => JsElement.For(_engine, n)).ToArray());
    }

    public JsHtmlCollection getElementsByClassName(string classNames)
    {
        var classes = DomWhitespace.Split(classNames);
        return new JsHtmlCollection(() => _document is not null
            ? _document.QuerySelectorAll("*").Where(e => classes.All(c =>
                DomWhitespace.Split(e.GetAttribute("class") ?? "").Contains(c))
                && !JsElement.IsOriginSheet(_engine, e))
                .Select(Wrap).ToArray()
            : FindAll(_root, n =>
        {
            var nodeClasses = DomWhitespace.Split(n.Attributes.GetValueOrDefault("class", ""));
            return classes.All(c => nodeClasses.Contains(c));
        }).Select(n => JsElement.For(_engine, n)).ToArray());
    }

    /// <summary>Returns all elements with the given name attribute (Document.getElementsByName()).</summary>
    public JsNodeList getElementsByName(string name) => new(() => _document is not null
        ? _document.QuerySelectorAll("*").Where(e => e.GetAttribute("name") == name
                && !JsElement.IsOriginSheet(_engine, e))
            .Select(Wrap).ToArray()
        : FindAll(_root, n => n.Attributes.GetValueOrDefault("name") == name)
            .Select(n => JsElement.For(_engine, n)).ToArray());

    public JsHtmlCollection images => getElementsByTagName("img");
    public JsHtmlCollection forms => getElementsByTagName("form");
    public JsHtmlCollection scripts => getElementsByTagName("script");
    public JsHtmlCollection links => new(() => _document is null ? Array.Empty<JsElement>() :
        _document.QuerySelectorAll("a,area").Where(e => e.HasAttribute("href")).Select(Wrap).ToArray());

    // ---- obsolete Document IDL (HTML 5.0 REC ch. 11) ----
    /// <summary>document.applets (REC ch. 11): an HTMLCollection of applet elements and
    /// object elements representing Java applets. Lite has no Java plugin, so the collection
    /// is always empty — but it must exist and be an HTMLCollection (document-applets).</summary>
    public JsHtmlCollection applets => new(() => Array.Empty<JsElement>());

    /// <summary>document.anchors (REC ch. 11): a, area elements with a name attribute.</summary>
    public JsHtmlCollection anchors => new(() => _document is null ? Array.Empty<JsElement>() :
        _document.QuerySelectorAll("a[name],area[name]").Select(Wrap).ToArray());

    /// <summary>document.embeds / document.plugins (REC ch. 11): embed elements.</summary>
    public JsHtmlCollection embeds => getElementsByTagName("embed");
    public JsHtmlCollection plugins => getElementsByTagName("embed");

    /// <summary>document.clear (REC ch. 11): legacy no-op — must exist and return undefined.</summary>
    public void clear() { }

    /// <summary>document.captureEvents (REC ch. 11): legacy no-op ( Netscape 4 event capture).</summary>
    public void captureEvents() { }

    /// <summary>document.releaseEvents (REC ch. 11): legacy no-op.</summary>
    public void releaseEvents() { }

    /// <summary>The document's style sheets (CSSOM): rule mutation through a rule's style
    /// refreshes the engine's rule view and recascades the document.</summary>
    public JsStyleSheetList styleSheets => new(_engine, () =>
    {
        // The CSSOM list carries author sheets only — the injected UA sheet (and user sheets)
        // never appear in document.styleSheets, or scripts mutating cssRules[0] would target
        // the wrong origin.
        var list = _document is null ? null : _document.StyleSheets;
        if (list is null) return Enumerable.Empty<AngleSharp.Css.Dom.ICssStyleSheet>();
        return list.OfType<AngleSharp.Css.Dom.ICssStyleSheet>()
            .Where(s => s.OwnerNode is not IElement owner || !JsElement.IsOriginSheet(_engine, owner));
    });

    // ---- creation ----
    public JsElement createElement(string tagName)
    {
        // DOM §4.5 createElement: the qualified name is validated as an XML Name (an HTML
        // document does NOT relax that) — "1foo" throws InvalidCharacterError in both —
        // and an HTML document stores it ASCII-lowercased while XML documents keep the
        // spelling verbatim (createElement("Abc") in XHTML reads localName "Abc").
        ValidateNameOnly(tagName);
        var folded = string.Equals(contentType, "text/html", StringComparison.OrdinalIgnoreCase)
            ? JsElement.AsciiLower(tagName) : tagName;
        if (_document is not null)
        {
            var projection = State!.ForDomNode(CreateDomElement(_document, folded));
            projection.NeedsStyleResolution = true;
            return JsElement.For(_engine, projection);
        }
        var style = _root.Style;
        var node = new LayoutNode(null, tagName.ToUpperInvariant(), string.Empty, style)
        {
            NeedsStyleResolution = true, // cascade applied when inserted into the live tree
        };
        return JsElement.For(_engine, node);
    }

    /// <summary>The Name-production half of qualified-name validation (no namespace/prefix
    /// rules — createElement accepts any Name, colons included, per DOM §4.5).</summary>
    private void ValidateNameOnly(string qualifiedName)
    {
        if (!IsXmlName(qualifiedName))
            throw JsErrors.Dom(_engine, "InvalidCharacterError", "The qualified name is not a valid name.");
    }

    /// <summary>DOM §4.5's qualified-name validation, raised as catchable DOM exceptions from
    /// the host layer (the fork's DOM validator throws a CLR exception whose message would
    /// otherwise surface as an opaque thrown value): a name that is not an XML Name raises
    /// InvalidCharacterError, and a namespace/prefix mismatch raises NamespaceError.</summary>
    private void ValidateQualifiedName(string? namespaceUri, string qualifiedName)
    {
        if (!IsXmlName(qualifiedName))
            throw JsErrors.Dom(_engine, "InvalidCharacterError", "The qualified name is not a valid name.");
        var colon = qualifiedName.IndexOf(':');
        if (colon < 0) return;
        if (colon == 0 || colon == qualifiedName.Length - 1 || qualifiedName.IndexOf(':', colon + 1) >= 0)
            throw JsErrors.Dom(_engine, "NamespaceError", "The qualified name has an invalid prefix.");
        if (namespaceUri is null)
            throw JsErrors.Dom(_engine, "NamespaceError",
                "A qualified name with a prefix requires a namespace.");
    }

    // The XML 1.0 (5th edition) Name production, exact: DOM4's Name reference. The ranges —
    // not a Unicode-letter approximation — decide the case matrix (U+037E is outside every
    // NameStartChar range and must be rejected while U+0BC6 inside #x37F-#x1FFF is accepted).

    private static long DecodeCodePoint(string name, ref int i)
    {
        var c = name[i++];
        if (char.IsHighSurrogate(c) && i < name.Length && char.IsLowSurrogate(name[i]))
        {
            var pair = char.ConvertToUtf32(name, i - 1);
            i++;
            return pair;
        }
        if (char.IsSurrogate(c)) return -1; // lone surrogate is never valid
        return c;
    }

    private static bool InRange(long c, int lo, int hi) => c >= lo && c <= hi;

    private static bool IsNameStartCodePoint(long c) =>
        c == ':' || c == '_' ||
        (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') ||
        InRange(c, 0xC0, 0xD6) || InRange(c, 0xD8, 0xF6) || InRange(c, 0xF8, 0x2FF) ||
        InRange(c, 0x370, 0x37D) || InRange(c, 0x37F, 0x1FFF) || InRange(c, 0x200C, 0x200D) ||
        InRange(c, 0x2070, 0x218F) || InRange(c, 0x2C00, 0x2FEF) || InRange(c, 0x3001, 0xD7FF) ||
        InRange(c, 0xF900, 0xFDCF) || InRange(c, 0xFDF0, 0xFFFD) ||
        InRange(c, 0x10000, 0xEFFFF);

    private static bool IsNameCharCodePoint(long c) =>
        IsNameStartCodePoint(c) ||
        c == '-' || c == '.' || (c >= '0' && c <= '9') || c == 0xB7 ||
        InRange(c, 0x300, 0x36F) || InRange(c, 0x203F, 0x2040);

    private static bool IsXmlName(string? name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        var i = 0;
        if (!IsNameStartCodePoint(DecodeCodePoint(name, ref i))) return false;
        while (i < name.Length)
        {
            if (!IsNameCharCodePoint(DecodeCodePoint(name, ref i))) return false;
        }
        return true;
    }

    /// <summary>DOM §4.5 createElement on the authoritative document: an HTML document creates
    /// the element in the HTML namespace (the fork lowercases the name there), an XHTML document
    /// in the HTML namespace with the name verbatim, and any other XML document in the null
    /// namespace with the name verbatim. A qualified name whose prefix is not bound raises
    /// NamespaceError.</summary>
    private IElement CreateDomElement(IDocument document, string tagName)
    {
        var type = contentType;
        var isHtmlNamespace = string.Equals(type, "text/html", StringComparison.OrdinalIgnoreCase)
            || string.Equals(type, "application/xhtml+xml", StringComparison.OrdinalIgnoreCase)
            || string.Equals(type, "application/xhtml", StringComparison.OrdinalIgnoreCase);
        return document.CreateElementLocal(isHtmlNamespace ? "http://www.w3.org/1999/xhtml" : null, tagName);
    }

    public JsElement createElementNS(string? ns, string tagName)
    {
        // DOM §4.5 createElementNS: the full qualified-name rules — XML Name validity, the
        // single-colon prefix split, and the namespace bindings (a prefixed name demands a
        // namespace; xml/xmlns prefixes bind their namespaces).
        ValidateNamespaceQualifiedName(ns, tagName);
        if (_document is not null)
        {
            IElement domElement;
            try
            {
                domElement = _document.CreateElement(ns, tagName);
            }
            catch (DomException ex)
            {
                // K2 boundary rule: the fork's CLR DomException must never cross the script
                // boundary as an opaque InternalError. Convert it to a catchable DOMException
                // with the matching error name. (The host pre-validates every case it can
                // predict; this catches the residual — e.g. the fork's QName check on the
                // local part — so script always sees a real DOMException.)
                var errorName = ex.Code == (int)DomError.Namespace ? "NamespaceError"
                    : ex.Code == (int)DomError.InvalidCharacter ? "InvalidCharacterError"
                    : ex.Name;
                throw JsErrors.Dom(_engine, errorName, ex.Message);
            }
            var projection = State!.ForDomNode(domElement);
            projection.NeedsStyleResolution = true;
            return JsElement.For(_engine, projection);
        }
        var style = _root.Style;
        var node = new LayoutNode(null, tagName.ToUpperInvariant(), string.Empty, style)
        {
            NeedsStyleResolution = true,
        };
        if (ns is not null) node.Attributes["xmlns"] = ns;
        return JsElement.For(_engine, node);
    }

    /// <summary>The full createElementNS/createAttributeNS-style validation:
    /// Name validity (InvalidCharacterError) plus the DOM §4.5 namespace rules
    /// (NamespaceError) — prefix without namespace, the xml/xmlns prefix bindings,
    /// and the reverse xmlns rule (the XMLNS namespace is reserved for the xmlns
    /// prefix/name). Shared with DOMImplementation.createDocument's qualified-name check.
    /// Every case the fork's <c>GetPrefixAndLocalName</c> would reject is pre-checked here
    /// so no CLR <c>DomException</c> crosses the script boundary as an opaque InternalError.</summary>
    internal void ValidateNamespaceQualifiedName(string? namespaceUri, string qualifiedName)
    {
        // WebIDL DOMString? conversion: an empty-string namespace is the null namespace
        // (the fork normalizes it the same way in GetPrefixAndLocalName). Normalizing here
        // lets the host's prefix-requires-namespace check fire before the fork does.
        if (string.IsNullOrEmpty(namespaceUri)) namespaceUri = null;
        ValidateNameOnly(qualifiedName);
        var colon = qualifiedName.IndexOf(':');
        var prefix = colon > 0 ? qualifiedName[..colon] : null;
        if (colon >= 0 && (colon == 0 || colon == qualifiedName.Length - 1 || qualifiedName.IndexOf(':', colon + 1) >= 0))
            throw JsErrors.Dom(_engine, "NamespaceError", "The qualified name has an invalid prefix.");
        if (prefix is not null && namespaceUri is null)
            throw JsErrors.Dom(_engine, "NamespaceError",
                "A qualified name with a prefix requires a namespace.");
        if (prefix == "xml" && namespaceUri != "http://www.w3.org/XML/1998/namespace")
            throw JsErrors.Dom(_engine, "NamespaceError",
                "The xml prefix binds the XML namespace.");
        if ((qualifiedName == "xmlns" || prefix == "xmlns") &&
            namespaceUri != "http://www.w3.org/2000/xmlns/")
            throw JsErrors.Dom(_engine, "NamespaceError",
                "The xmlns prefix binds the xmlns namespace.");
        // Reverse xmlns rule (fork's IsNamespaceError fourth clause): the XMLNS namespace is
        // reserved — a name that is not xmlns/:xmlns cannot be created in it. Without this
        // pre-check the fork's CLR DomException surfaces to script as InternalError.
        if (namespaceUri == "http://www.w3.org/2000/xmlns/" &&
            qualifiedName != "xmlns" && prefix != "xmlns")
            throw JsErrors.Dom(_engine, "NamespaceError",
                "The xmlns namespace is reserved for the xmlns qualified name.");
    }

    public JsElement createTextNode(string text)
    {
        if (_document is not null) return Wrap(_document.CreateTextNode(text));
        var style = _root.Style;
        var node = new LayoutNode(null, "#text", text, style);
        return JsElement.For(_engine, node);
    }

    public JsElement createDocumentFragment()
    {
        if (_document is not null) return Wrap(_document.CreateDocumentFragment());
        var style = _root.Style;
        var node = new LayoutNode(null, "#document-fragment", string.Empty, style);
        return JsElement.For(_engine, node);
    }

    /// <summary>document.createComment(data) — a Comment (CharacterData) node. Never rendered.</summary>
    public JsElement createComment(string data)
    {
        if (_document is not null) return Wrap(_document.CreateComment(data ?? string.Empty));
        var node = new LayoutNode(null, "#comment", data ?? string.Empty, _root.Style);
        node.StyleOverrides["display"] = "none"; // comments produce no box
        return JsElement.For(_engine, node);
    }

    /// <summary>document.createProcessingInstruction(target, data) — a PI (CharacterData)
    /// node. DOM §4.5: the target must match the XML Name production and the data must not
    /// contain the "?>" terminator — both raise InvalidCharacterError. The xml-prefix check
    /// the older drafts had is gone: "xml:fail" is a valid target.</summary>
    public JsElement createProcessingInstruction(string target, string data)
    {
        ValidateNameOnly(target ?? string.Empty);
        if ((data ?? string.Empty).Contains("?>"))
            throw JsErrors.Dom(_engine, "InvalidCharacterError",
                "Processing instruction data cannot contain '?>'.");
        if (_document is not null) return Wrap(_document.CreateProcessingInstruction(target, data));
        var node = new LayoutNode(null, "#pi", data ?? string.Empty, _root.Style);
        node.StyleOverrides["display"] = "none";
        node.Attributes["_pi_target"] = target ?? string.Empty;
        return JsElement.For(_engine, node);
    }

    /// <summary>document.createCDATASection(data) — a CDATA section node. CDATA sections exist
    /// only in XML documents: an HTML document raises NotSupportedError (DOM §3.6); an XML
    /// document (new Document(), implementation.createDocument) creates one.</summary>
    public JsElement createCDATASection(string data)
    {
        if (_document is null || IsPageDocument)
            throw JsErrors.Dom(_engine, "NotSupportedError",
                "Failed to execute 'createCDATASection' on 'Document': This document is not XML.");
        return Wrap(_document.CreateCDataSection(data ?? string.Empty));
    }

    /// <summary>document.createAttribute(name) — a detached Attr to attach via setAttributeNode.
    /// DOM §4.5: the name is validated (InvalidCharacterError) and an HTML document stores it
    /// ASCII-lowercased; value defaults to the empty string.</summary>
    public JsAttr createAttribute(string name)
    {
        ValidateNameOnly(name ?? string.Empty);
        return new JsAttr(string.Equals(contentType, "text/html", StringComparison.OrdinalIgnoreCase)
            ? JsElement.AsciiLower(name) : name);
    }

    /// <summary>The legacy createEvent alias table (DOM §4.5), exactly the spec's — interfaces
    /// that exist as constructors but are absent from the table (CloseEvent, ProgressEvent,
    /// PopStateEvent, …) must still throw NotSupportedError, and so must pluralized forms
    /// (createEvent("CompositionEvents")) — matching is ASCII case-insensitive but only the
    /// ordinal fold, so "UİEvent" never matches "UIEvent".</summary>
    private static readonly Dictionary<string, string> _createEventAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["beforeunloadevent"] = "BeforeUnloadEvent",
        ["compositionevent"] = "CompositionEvent",
        ["customevent"] = "CustomEvent",
        ["devicemotionevent"] = "DeviceMotionEvent",
        ["deviceorientationevent"] = "DeviceOrientationEvent",
        ["dragevent"] = "DragEvent",
        ["event"] = "Event",
        ["events"] = "Event",
        ["focusevent"] = "FocusEvent",
        ["hashchangeevent"] = "HashChangeEvent",
        ["htmlevents"] = "Event",
        ["keyboardevent"] = "KeyboardEvent",
        ["messageevent"] = "MessageEvent",
        ["mouseevent"] = "MouseEvent",
        ["mouseevents"] = "MouseEvent",
        ["storageevent"] = "StorageEvent",
        ["svgevents"] = "Event",
        ["textevent"] = "TextEvent",
        ["touchevent"] = "TouchEvent",
        ["uievent"] = "UIEvent",
        ["uievents"] = "UIEvent",
    };

    public JsEvent createEvent(string type)
    {
        if (type is null || !_createEventAliases.TryGetValue(type, out var iface))
            throw JsErrors.Dom("NotSupportedError",
                $"Failed to execute 'createEvent' on 'Document': The provided event type ('{type}') is invalid.");
        // Born uninitialized: dispatching before initEvent() throws InvalidStateError.
        return new JsEvent { Initialized = false, InterfaceName = iface };
    }

    /// <summary>document.createRange() — the document's Range factory (DOM4 §5).</summary>
    public JsRange createRange() => new(_engine, DocumentBoundaryNode);

    /// <summary>The document's live selection (one per document, shared by all windows of the
    /// context through the engine).</summary>
    public JsSelection getSelection() => _selection ??= new JsSelection(_engine);

    /// <summary>HTML §7.5.1 execCommand: dispatches an editing command against the document's
    /// selection. Unknown commands return false without throwing (the never-throw contract);
    /// known commands edit the tree through the same mutation paths the DOM methods use.</summary>
    public bool execCommand(string command, bool showUI = false, string? value = null)
    {
        if (!EditingCommands.Supported.Contains(command)) return false;
        return EditingCommands.Execute(this, command, value);
    }

    public bool queryCommandSupported(string command) => EditingCommands.Supported.Contains(command);

    public bool queryCommandEnabled(string command) => EditingCommands.Supported.Contains(command);

    public bool queryCommandState(string command) =>
        command.Equals("stylewithcss", StringComparison.OrdinalIgnoreCase) ? _styleWithCss : false;

    public string queryCommandValue(string command) => "";

    private bool _styleWithCss;

    internal Engine SelectionEngine => _engine;

    private JsSelection? _selection;

    // ---- EventTarget ----
    // The document carries its own listener store: it is the second object of every node
    // dispatch path (window → document → …, DOM §2.9), firing capture listeners during
    // capture and bubble listeners during bubble.
    private readonly List<EventListenerEntry> _listeners = [];

    private static bool CaptureOf(JsValue? options) => options switch
    {
        null => false,
        _ when options.IsBoolean() => options.AsBoolean(),
        _ when options.IsObject() => options.AsObject().Get("capture") is { } c && c.IsBoolean() && c.AsBoolean(),
        _ => false,
    };

    public void addEventListener(string type, JsValue? handler, JsValue? options = null)
    {
        var (capture, once) = EventDispatcher.ParseListenerOptions(options, readOnce: true);
        if (handler is null || handler.IsUndefined() || handler.IsNull()) return;
        if (_listeners.Any(l => l.EventType == type && Equals(l.Handler, handler) && l.Capture == capture)) return;
        _listeners.Add(new EventListenerEntry(type, handler, null, capture, once));
    }

    public void removeEventListener(string type, JsValue? handler, JsValue? options = null)
    {
        var (capture, _) = EventDispatcher.ParseListenerOptions(options, readOnce: false);
        if (handler is null || handler.IsUndefined() || handler.IsNull()) return;
        _listeners.RemoveAll(l => l.EventType == type && Equals(l.Handler, handler) && l.Capture == capture);
    }

    // ---- document-level on* IDL event handler attributes (HTML 5.0 §8.1.5.2) ----
    // S4 patch request: focus-01.html and related tests read document.onfocus etc.
    // Same semantics as JsElement's on* surface: assignment replaces the previous
    // handler for the same event type; null/undefined/empty-string removes it.
    private readonly Dictionary<string, JsValue> _onProperties = [];

    private JsValue? GetOnProperty(string name) =>
        _onProperties.TryGetValue(name, out var handler) ? handler : null;

    private void SetOnProperty(string name, JsValue? value)
    {
        if (_onProperties.Remove(name, out var previous) && previous is not null)
            _listeners.RemoveAll(e => ReferenceEquals(e.Handler, previous));
        if (value is null || value.IsUndefined() || value.IsNull()
            || (value.IsString() && value.AsString().Length == 0)) return;
        var handler = value;
        if (value.IsString())
            handler = _engine.Evaluate("(function (event) {\n" + value.AsString() + "\n})");
        _onProperties[name] = handler;
        _listeners.Add(new EventListenerEntry(name[2..], handler, null, Capture: false));
    }

    public JsValue? onfocus { get => GetOnProperty("onfocus"); set => SetOnProperty("onfocus", value); }
    public JsValue? onblur { get => GetOnProperty("onblur"); set => SetOnProperty("onblur", value); }
    public JsValue? onfocusin { get => GetOnProperty("onfocusin"); set => SetOnProperty("onfocusin", value); }
    public JsValue? onfocusout { get => GetOnProperty("onfocusout"); set => SetOnProperty("onfocusout", value); }
    public JsValue? onload { get => GetOnProperty("onload"); set => SetOnProperty("onload", value); }
    public JsValue? onerror { get => GetOnProperty("onerror"); set => SetOnProperty("onerror", value); }
    public JsValue? onclick { get => GetOnProperty("onclick"); set => SetOnProperty("onclick", value); }
    public JsValue? ondblclick { get => GetOnProperty("ondblclick"); set => SetOnProperty("ondblclick", value); }
    public JsValue? onmousedown { get => GetOnProperty("onmousedown"); set => SetOnProperty("onmousedown", value); }
    public JsValue? onmouseup { get => GetOnProperty("onmouseup"); set => SetOnProperty("onmouseup", value); }
    public JsValue? onmouseover { get => GetOnProperty("onmouseover"); set => SetOnProperty("onmouseover", value); }
    public JsValue? onmouseout { get => GetOnProperty("onmouseout"); set => SetOnProperty("onmouseout", value); }
    public JsValue? onmousemove { get => GetOnProperty("onmousemove"); set => SetOnProperty("onmousemove", value); }
    public JsValue? onkeydown { get => GetOnProperty("onkeydown"); set => SetOnProperty("onkeydown", value); }
    public JsValue? onkeyup { get => GetOnProperty("onkeyup"); set => SetOnProperty("onkeyup", value); }
    public JsValue? onkeypress { get => GetOnProperty("onkeypress"); set => SetOnProperty("onkeypress", value); }
    public JsValue? onchange { get => GetOnProperty("onchange"); set => SetOnProperty("onchange", value); }
    public JsValue? oninput { get => GetOnProperty("oninput"); set => SetOnProperty("oninput", value); }
    public JsValue? onsubmit { get => GetOnProperty("onsubmit"); set => SetOnProperty("onsubmit", value); }
    public JsValue? onreset { get => GetOnProperty("onreset"); set => SetOnProperty("onreset", value); }
    public JsValue? onselect { get => GetOnProperty("onselect"); set => SetOnProperty("onselect", value); }
    public JsValue? onscroll { get => GetOnProperty("onscroll"); set => SetOnProperty("onscroll", value); }
    public JsValue? onresize { get => GetOnProperty("onresize"); set => SetOnProperty("onresize", value); }
    public JsValue? oncontextmenu { get => GetOnProperty("oncontextmenu"); set => SetOnProperty("oncontextmenu", value); }
    public JsValue? onwheel { get => GetOnProperty("onwheel"); set => SetOnProperty("onwheel", value); }
    public JsValue? onabort { get => GetOnProperty("onabort"); set => SetOnProperty("onabort", value); }
    public JsValue? onbeforeunload { get => GetOnProperty("onbeforeunload"); set => SetOnProperty("onbeforeunload", value); }
    public JsValue? onundo { get => GetOnProperty("onundo"); set => SetOnProperty("onundo", value); }
    public JsValue? onredo { get => GetOnProperty("onredo"); set => SetOnProperty("onredo", value); }
    // PR-S5-13: drag-and-drop handlers on Document (HTML 5.0 §7.7)
    public JsValue? ondragstart { get => GetOnProperty("ondragstart"); set => SetOnProperty("ondragstart", value); }
    public JsValue? ondrag { get => GetOnProperty("ondrag"); set => SetOnProperty("ondrag", value); }
    public JsValue? ondragenter { get => GetOnProperty("ondragenter"); set => SetOnProperty("ondragenter", value); }
    public JsValue? ondragleave { get => GetOnProperty("ondragleave"); set => SetOnProperty("ondragleave", value); }
    public JsValue? ondragover { get => GetOnProperty("ondragover"); set => SetOnProperty("ondragover", value); }
    public JsValue? ondrop { get => GetOnProperty("ondrop"); set => SetOnProperty("ondrop", value); }
    public JsValue? ondragend { get => GetOnProperty("ondragend"); set => SetOnProperty("ondragend", value); }

    public bool dispatchEvent(JsEvent? evt = null)
    {
        // dispatchEvent(null) raises TypeError (dom/events/EventTarget-dispatchEvent).
        if (evt is null)
            throw JsErrors.Native(_engine, "TypeError",
                "Failed to execute 'dispatchEvent': parameter 1 is not of type 'Event'.");
        // The document as target: the same dispatch contract as element dispatch — an
        // uninitialized createEvent event throws InvalidStateError, an event already on a
        // path cannot be re-dispatched (DOM §2.9).
        if (!evt.Initialized)
            throw JsErrors.Dom(_engine, "InvalidStateError",
                "Failed to execute 'dispatchEvent': The event provided is not initialized.");
        if (evt.Dispatching)
            throw JsErrors.Dom(_engine, "InvalidStateError",
                "Failed to execute 'dispatchEvent': The event is already being dispatched.");
        evt.isTrusted = false;
        evt.target = this;
        evt.Dispatching = true;
        var report = JsEngine.For(_engine);
        var includeWindow = report is not null && ReferenceEquals(report.DocumentFacade, this) && evt.type != "load";
        try
        {
            // Phase 1: CAPTURING on window (when this is the active browsing-context document).
            if (includeWindow && !evt.PropagationStopped)
            {
                evt.eventPhase = 1;
                evt.currentTarget = _engine.GetValue("window");
                report!.WindowPathListeners(evt.type, evt, capture: true);
            }
            // Phase 2: AT_TARGET on document (capture pass then bubble pass).
            if (!evt.PropagationStopped)
            {
                evt.eventPhase = 2;
                evt.currentTarget = this;
                InvokePathListeners(evt.type, evt, capturePhase: true);
                if (!evt.PropagationStopped && !evt.ImmediatePropagationStopped)
                    InvokePathListeners(evt.type, evt, capturePhase: false);
            }
            // Phase 3: BUBBLING on window.
            if (includeWindow && evt.bubbles && !evt.PropagationStopped && !evt.ImmediatePropagationStopped)
            {
                evt.eventPhase = 3;
                evt.currentTarget = _engine.GetValue("window");
                report!.WindowPathListeners(evt.type, evt, capture: false);
            }
        }
        finally
        {
            evt.eventPhase = 0;
            evt.currentTarget = null;
            evt.Dispatching = false;
            evt.ResetPropagationFlags();
        }
        report?.FlushMicrotasks();
        return !evt.DefaultPrevented;
    }

    public JsDocument? cloneNode(bool deep = false)
    {
        if (_document is null) return null;
        if (_document.Clone(deep) is not IDocument cloned) return null;
        return JsDomImplementation.WrapDocument(_engine, cloned);
    }

    /// <summary>The document's slice of a node-targeted dispatch path (DOM §2.9).</summary>
    internal bool InvokePathListeners(string type, JsEvent evt, bool capturePhase)
    {
        var handled = false;
        var report = JsEngine.For(_engine);
        var evtVal = JsValue.FromObject(_engine, evt);
        foreach (var listener in _listeners.ToList())
        {
            if (listener.EventType != type) continue;
            if (listener.Capture != capturePhase) continue;
            if (evt.ImmediatePropagationStopped) break;
            if (listener.Handler is null || !_listeners.Contains(listener)) continue;
            if (listener.Once) _listeners.Remove(listener);
            try { EventDispatcher.InvokeListener(report, _engine, listener.Handler, evt.currentTarget ?? this, evtVal); }
            catch (Exception ex) { report?.ReportListenerError(ex); }
            handled = true;
        }
        return handled;
    }

    // ---- document.write / open / close ----
    // A frame document's open()/write()/close() stream replaces the document: writes buffer,
    // and close() swaps the owning frame's child page for a fresh parse of the buffer — the
    // html5lib write corpus's open/write/close pattern then behaves like the spec's streamed
    // parse (whole-input and per-character writes serialize identically; scripts in the
    // written markup run through the child-page pipeline). A write() WITHOUT a prior open()
    // keeps the legacy append-to-body behavior for callers that never re-open the stream.

    private string? _writeBuffer;

    public void open()
    {
        // HTML §6.3: open() from a parser-inserted script (the write stream is live) leaves
        // the document alone — the parser keeps its nodes (document-write/002, /004).
        if (JsEngine.For(_engine)?.CurrentScriptNode is not null) return;
        _writeBuffer = string.Empty;
    }

    /// <summary>HTML §8.5.2 document.write: the markup enters the token stream at the writing
    /// script's position, so consecutive writes join into ONE token stream (write("&lt;i") then
    /// write("&gt;Filler Text") forms one i element — document-write/004) and the raw source
    /// that follows the script completes whatever the write left open (document-write/019-031,
    /// 042-043, 050-051). The engine parses the whole tree before running scripts, so there is
    /// no live tokenizer to splice into; the emulation accumulates each script's stream,
    /// absorbs the nodes its continuation produced, and re-parses the joined text at the
    /// insertion point on every write.</summary>
    private sealed class WriteRegion
    {
        internal required LayoutNode Target { get; init; }
        internal required int Anchor { get; init; }
        internal required string Continuation { get; init; }
        internal LayoutNode? Script { get; init; }
        internal string Buffer = "";
        internal readonly List<LayoutNode> Written = [];
        internal readonly List<(LayoutNode Node, LayoutNode Parent, int Index)> Suffix = [];
        internal bool HeadTailMoved;
        internal bool Flushed;
        internal int ExecutedScripts;
        internal readonly List<(LayoutNode Node, string Code, string Url)> DeferredScripts = [];
    }

    private readonly Dictionary<LayoutNode, WriteRegion> _parserWriteRegions = [];
    private WriteRegion? _lateWriteRegion;

    private enum ContinuationKind { None, Text, Full }

    public void write(JsValue markup)
    {
        if (Parser.IsXmlDocument)
            throw JsErrors.Dom(_engine, "InvalidStateError",
                "document.write() is not allowed in XML documents.");
        var text = markup is null || markup.IsNull() ? "null" : markup.IsUndefined() ? "undefined" : markup.AsString();
        if (_writeBuffer is not null)
        {
            _writeBuffer += text;
            return;
        }
        // K1 slice 1: a live parser script executes while the fork's parse loop is paused inside
        // HandleScript, so the spec insertion point IS the tokenizer's read position — the fork's
        // Document.Write inserts the characters into the tokenizer's source there (HTML §8.4.3),
        // and the tree grows exactly where the spec puts it. The post-parse region emulation
        // below remains the path for scripts that run after the parse.
        if (JsEngine.For(_engine) is { LiveParserMode: true } liveEngine && liveEngine.SourceDocument is { } liveDoc)
        {
            liveDoc.Write(text);
            return;
        }
        var engine = JsEngine.For(_engine);
        // A frame's initial about:blank document has an open parser: writes join its input
        // stream and are parsed by close() (document-write/iframe_003, iframe_007). Later
        // writes on a loaded frame keep the append behavior.
        if (_writeBuffer is null && engine?.ParentContextEngine is not null && engine.CurrentScriptNode is null &&
            IsPristineFrameDocument())
            _writeBuffer = string.Empty;
        if (_writeBuffer is not null)
        {
            _writeBuffer += text;
            return;
        }
        var script = engine?.CurrentScriptNode;
        var region = script is not null
            ? _parserWriteRegions.TryGetValue(script, out var existing) ? existing : CreateWriteRegion(script, engine!)
            : _lateWriteRegion ??= CreateLateWriteRegion();
        region.Buffer += text;
        if (region.Buffer.Length == 0) return;
        RebuildWriteRegion(region, flush: false);
    }

    /// <summary>Runs when the writing script finishes: the tokenizer only resumes with the
    /// source that follows the script after its execution ends, so the continuation joins the
    /// stream here (document-write/019-031, 035-036, 042-043, 046, 050-051). Assertions made
    /// inside the script itself see the written tokens alone.</summary>
    internal void FlushParserWrites(LayoutNode? script)
    {
        if (script is null || !_parserWriteRegions.TryGetValue(script, out var region) || region.Flushed) return;
        region.Flushed = true;
        if (region.Buffer.Length > 0) RebuildWriteRegion(region, flush: true);
        // An external script blocks the written parser: the scripts queued behind it run
        // after the writing script, before the next source script (document-write/script_005-006).
        if (JsEngine.For(_engine) is { } engine)
            foreach (var (node, code, url) in region.DeferredScripts.ToList())
            {
                var savedContinuation = engine.CurrentScriptContinuation;
                engine.CurrentScriptContinuation = null;
                try { engine.Execute(code, url); }
                finally
                {
                    engine.CurrentScriptContinuation = savedContinuation;
                    FlushParserWrites(node);
                }
            }
        region.DeferredScripts.Clear();
    }

    private WriteRegion CreateWriteRegion(LayoutNode script, JsEngine engine)
    {
        var body = FindFirst(_root, n => n.TagName == "BODY") ?? _root;
        LayoutNode target;
        var anchor = 0;
        if (script.Parent is not { } parent)
        {
            target = body;
            anchor = body.Children.Count;
        }
        else if (parent.TagName == "HEAD")
        {
            target = body;
            anchor = 0;
        }
        else
        {
            target = parent;
            anchor = parent.Children.IndexOf(script) + 1;
        }
        var region = new WriteRegion
        {
            Target = target,
            Anchor = anchor,
            Continuation = engine.CurrentScriptContinuation ?? "",
            Script = script,
        };
        // The parser has not consumed the source after this script yet: detach those nodes for
        // the duration of the write so the document inside the script is exactly the pre-script
        // tree plus the written tokens. document-write/001's body.textContent must be "PASS",
        // not "PASS" plus the #log status text the testharness writes once it can see the node.
        region.Suffix.AddRange(SuffixRootsAfter(script));
        foreach (var (node, parentNode, index) in region.Suffix)
        {
            parentNode.Children.Remove(node);
            node.Parent = null;
            if (node.DomNode is { } dom) dom.Parent?.RemoveChild(dom);
        }
        _parserWriteRegions[script] = region;
        return region;
    }

    private WriteRegion CreateLateWriteRegion()
    {
        var body = FindFirst(_root, n => n.TagName == "BODY") ?? _root;
        var type = _document?.ContentType;
        if (!string.IsNullOrEmpty(type) && !type.Equals("text/html", StringComparison.OrdinalIgnoreCase))
        {
            // A document that is not HTML (text/plain, an image or a media document) replaces
            // its content on the first write — the implicit document.open() (contentType.window.js
            // expects body.firstChild to be the written b, not the text viewer's pre element).
            foreach (var child in body.Children.ToList()) Detach(child);
            if (body.DomNode is AngleSharp.Dom.INode bodyDom)
                while (bodyDom.FirstChild is { } first) bodyDom.RemoveChild(first);
            return new WriteRegion { Target = body, Anchor = 0, Continuation = "" };
        }
        return new WriteRegion { Target = body, Anchor = body.Children.Count, Continuation = "" };
    }

    /// <summary>The top-level source nodes after <paramref name="node"/> in document order,
    /// stopping at the next script element (the raw continuation stops at that script's start
    /// tag). Descendants stay attached to their roots, so only the roots are recorded.</summary>
    private static List<(LayoutNode Node, LayoutNode Parent, int Index)> SuffixRootsAfter(LayoutNode node)
    {
        var result = new List<(LayoutNode, LayoutNode, int)>();
        var current = node;
        while (current.Parent is { } parent)
        {
            var index = parent.Children.IndexOf(current);
            for (var i = index + 1; i < parent.Children.Count; i++)
            {
                var sibling = parent.Children[i];
                if (sibling.TagName == "SCRIPT") return result;
                if (sibling.TagName is "BODY" or "HEAD" or "HTML")
                {
                    if (CollectDescendantRoots(sibling, result)) return result;
                    continue;
                }
                if (HasScript(sibling)) return result;
                result.Add((sibling, parent, i));
            }
            current = parent;
        }
        return result;
    }

    /// <summary>Records descendant roots produced by the continuation span, stopping at the
    /// next script element; returns true when a script ended the walk.</summary>
    private static bool CollectDescendantRoots(LayoutNode node, List<(LayoutNode, LayoutNode, int)> result)
    {
        for (var i = 0; i < node.Children.Count; i++)
        {
            var child = node.Children[i];
            if (child.TagName == "SCRIPT") return true;
            if (child.TagName is "BODY" or "HEAD" or "HTML")
            {
                if (CollectDescendantRoots(child, result)) return true;
                continue;
            }
            if (HasScript(child)) return true;
            result.Add((child, node, i));
        }
        return false;
    }

    private static bool HasScript(LayoutNode node)
        => node.TagName == "SCRIPT" || node.Children.Any(HasScript);

    private void MoveHeadTailToBody(LayoutNode head, LayoutNode script, LayoutNode body)
    {
        var start = head.Children.IndexOf(script) + 1;
        if (start <= 0 || start >= head.Children.Count) return;
        var tail = head.Children.Skip(start).ToList();
        for (var i = 0; i < tail.Count; i++)
        {
            var child = tail[i];
            head.Children.Remove(child);
            child.Parent = body;
            body.Children.Insert(i, child);
            if (child.DomNode is { } dom && head.DomNode is { } headDom && dom.Parent == headDom)
            {
                headDom.RemoveChild(dom);
                if (_document?.Body is { } bodyDom)
                    bodyDom.InsertBefore(dom, i < bodyDom.ChildNodes.Length ? bodyDom.ChildNodes[i] : null);
            }
        }
    }

    private void RebuildWriteRegion(WriteRegion region, bool flush)
    {
        foreach (var node in region.Written) Detach(node);
        region.Written.Clear();
        var (kind, continuation) = flush
            ? ClassifyContinuation(region.Buffer, region.Continuation)
            : (ContinuationKind.None, "");
        if (flush && region.Script is { Parent: { TagName: "HEAD" } head } script && !region.HeadTailMoved)
        {
            region.HeadTailMoved = true;
            MoveHeadTailToBody(head, script, region.Target);
        }
        var stream = region.Buffer + continuation;
        var context = region.Target.TagName is "HTML" or "#document" or "#text" ? "BODY" : region.Target.TagName;
        var nodes = Parser.ParseFragment(stream, context, JsEngine.For(_engine)?.DocumentState, includeScripts: true);
        var anchor = Math.Clamp(region.Anchor, 0, region.Target.Children.Count);
        var domTarget = region.Target.DomNode as AngleSharp.Dom.INode ?? _document?.Body;
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            node.Parent = region.Target;
            region.Target.Children.Insert(anchor + i, node);
            region.Written.Add(node);
            if (node.DomNode is { } dom && domTarget is not null)
                domTarget.InsertBefore(dom, anchor + i < domTarget.ChildNodes.Length ? domTarget.ChildNodes[anchor + i] : null);
        }
        ExecuteWrittenScripts(region, nodes);
        if (!flush) return;
        // Restore the following source unless the continuation replaced it: complete-token
        // writes keep the original node identities, text joins keep the element roots.
        var keep = kind switch
        {
            ContinuationKind.None => region.Suffix,
            ContinuationKind.Text => region.Suffix.Where(s => s.Node.TagName != "#text").ToList(),
            _ => new List<(LayoutNode Node, LayoutNode Parent, int Index)>(),
        };
        var writtenInTarget = region.Written.Count;
        foreach (var (node, parentNode, index) in keep)
        {
            node.Parent = parentNode;
            var insertAt = index;
            if (ReferenceEquals(parentNode, region.Target) && index >= region.Anchor) insertAt += writtenInTarget;
            insertAt = Math.Clamp(insertAt, 0, parentNode.Children.Count);
            parentNode.Children.Insert(insertAt, node);
            if (node.DomNode is { } dom && parentNode.DomNode is AngleSharp.Dom.INode domParent)
                domParent.InsertBefore(dom, insertAt < domParent.ChildNodes.Length ? domParent.ChildNodes[insertAt] : null);
        }
    }

    /// <summary>document.write parses scripts synchronously at their stream position: the
    /// written script runs before the write call returns (document-write/script_*). Only the
    /// scripts beyond the region's executed count run, so a later re-parse of the grown stream
    /// does not re-execute them.</summary>
    private void ExecuteWrittenScripts(WriteRegion region, List<LayoutNode> nodes)
    {
        if (JsEngine.For(_engine) is not { } engine) return;
        var scripts = new List<LayoutNode>();
        void Collect(LayoutNode node)
        {
            if (node.TagName == "SCRIPT") { scripts.Add(node); return; }
            foreach (var child in node.Children) Collect(child);
        }
        foreach (var node in nodes) Collect(node);
        if (region.ExecutedScripts >= scripts.Count) return;
        for (var i = region.ExecutedScripts; i < scripts.Count; i++)
        {
            var script = scripts[i];
            region.ExecutedScripts = i + 1;
            if (!IsRunnableScript(script) || !TryGetScriptCode(script, engine, out var code, out var sourceUrl))
                continue;
            var src = script.Attributes.GetValueOrDefault("src");
            if (!string.IsNullOrEmpty(src))
            {
                // The external fetch blocks the written parser: this script and everything parsed
                // behind it run once the writing script returns.
                region.DeferredScripts.Add((script, code, sourceUrl));
                for (var j = i + 1; j < scripts.Count; j++)
                {
                    var later = scripts[j];
                    if (!IsRunnableScript(later) || !TryGetScriptCode(later, engine, out var laterCode, out var laterUrl))
                        continue;
                    region.DeferredScripts.Add((later, laterCode, laterUrl));
                }
                region.ExecutedScripts = scripts.Count;
                return;
            }
            var savedContinuation = engine.CurrentScriptContinuation;
            engine.CurrentScriptContinuation = null;
            try { engine.Execute(code, sourceUrl); }
            finally
            {
                engine.CurrentScriptContinuation = savedContinuation;
                FlushParserWrites(script);
            }
        }
    }

    private static bool IsRunnableScript(LayoutNode script)
    {
        var type = script.Attributes.GetValueOrDefault("type");
        if (string.Equals(type, "module", StringComparison.OrdinalIgnoreCase)) return false;
        return type is null || type.Contains("javascript", StringComparison.OrdinalIgnoreCase)
            || type.Contains("ecmascript", StringComparison.OrdinalIgnoreCase);
    }

    private bool TryGetScriptCode(LayoutNode script, JsEngine engine, out string code, out string sourceUrl)
    {
        code = "";
        sourceUrl = engine.CurrentUrl;
        var src = script.Attributes.GetValueOrDefault("src");
        if (!string.IsNullOrEmpty(src))
        {
            try
            {
                sourceUrl = new Uri(new Uri(engine.CurrentUrl), src).AbsoluteUri;
                using var response = engine.DocumentState.Session!.Client.GetAsync(sourceUrl).Result;
                code = response.Content.ReadAsStringAsync().Result;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[document.write script] {ex.Message}");
                return false;
            }
        }
        else
        {
            code = script.DomNode is AngleSharp.Dom.IElement element ? element.TextContent : script.Text;
        }
        return !string.IsNullOrWhiteSpace(code);
    }

    /// <summary>Decides what the following source contributes to the write stream: nothing when
    /// the write already emitted complete tokens (the source nodes keep their identity — the
    /// testharness's #log must stay attached), the leading text run when the source continues a
    /// text node (document-write/051), or the whole raw continuation when a tag, entity, comment
    /// or rawtext element is left open (document-write/019-031, 035-036, 042-043, 046, 050).</summary>
    private static (ContinuationKind Kind, string Text) ClassifyContinuation(string stream, string continuation)
    {
        if (continuation.Length == 0) return (ContinuationKind.None, "");
        if (NeedsContinuation(stream)) return (ContinuationKind.Full, continuation);
        var trimmed = continuation.TrimStart('\r', '\n', '\t', ' ');
        if (trimmed.Length == 0 || trimmed[0] == '<') return (ContinuationKind.None, "");
        var lt = trimmed.IndexOf('<');
        var text = lt < 0 ? trimmed : trimmed[..lt];
        return text.Length == 0 ? (ContinuationKind.None, "") : (ContinuationKind.Text, text);
    }

    private static void Detach(LayoutNode node)
    {
        node.Parent?.Children.Remove(node);
        node.Parent = null;
        if (node.DomNode is { } dom) dom.Parent?.RemoveChild(dom);
    }

    private static bool NeedsContinuation(string stream)
    {
        var rawText = OpenRawTextElement(stream);
        if (rawText is "plaintext") return true;
        if (rawText is not null && !stream.EndsWith("</" + rawText + ">", StringComparison.OrdinalIgnoreCase)) return true;
        var lastLt = stream.LastIndexOf('<');
        if (lastLt >= 0 && stream.IndexOf('>', lastLt) < 0) return true;
        var lastComment = stream.LastIndexOf("<!--", StringComparison.Ordinal);
        if (lastComment >= 0 && stream.IndexOf("-->", lastComment + 4, StringComparison.Ordinal) < 0) return true;
        var lastAmp = stream.LastIndexOf('&');
        if (lastAmp >= 0 && stream.IndexOf(';', lastAmp) < 0 &&
            stream[(lastAmp + 1)..].All(c => char.IsLetterOrDigit(c) || c == '#')) return true;
        return false;
    }

    private static string? OpenRawTextElement(string stream)
    {
        string[] rawTags = ["script", "style", "textarea", "title", "xmp", "iframe", "noembed", "noframes", "plaintext"];
        string? open = null;
        var i = 0;
        while (i < stream.Length)
        {
            var lt = stream.IndexOf('<', i);
            if (lt < 0) break;
            if (lt + 1 >= stream.Length) break;
            if (stream[lt + 1] == '/')
            {
                var closeEnd = stream.IndexOf('>', lt);
                if (closeEnd < 0) break;
                var name = stream[(lt + 2)..closeEnd].Trim().ToLowerInvariant();
                if (open == name) open = null;
                i = closeEnd + 1;
                continue;
            }
            if (lt + 1 < stream.Length && (char.IsLetter(stream[lt + 1])))
            {
                var end = lt + 1;
                while (end < stream.Length && !char.IsWhiteSpace(stream[end]) && stream[end] != '>' && stream[end] != '/') end++;
                var name = stream[(lt + 1)..end].ToLowerInvariant();
                var tagEnd = stream.IndexOf('>', end);
                if (tagEnd < 0) break;
                if (rawTags.Contains(name)) open = name;
                i = tagEnd + 1;
                continue;
            }
            i = lt + 1;
        }
        return open;
    }

    /// <summary>True for a frame child document that has not been written to yet (the initial
    /// about:blank page): its parser is still open, so write() streams to close().</summary>
    private bool IsPristineFrameDocument()
    {
        var body = _document?.Body;
        if (body is null) return true;
        return body.ChildNodes.Length == 0;
    }

    public void writeln(JsValue markup)
        => write(markup is null || markup.IsNull() ? "null\n" : markup.IsUndefined() ? "undefined\n" : markup.AsString() + "\n");

    /// <summary>HTML §4.2.1 document.contentType: the document's MIME type. The XML parser
    /// reports text/xml for every XML document, so the response's declared type wins — for the
    /// page's own document only: a facade over a document created through
    /// document.implementation reports that document's type.</summary>
    public string contentType => _document is { } doc && !ReferenceEquals(doc, State?.Document)
        ? doc.ContentType
        : State?.MediaType ?? _document?.ContentType ?? "text/html";

    /// <summary>The facade document's own content type (not the page's) — the interface
    /// mapping (XMLDocument/HTMLDocument) and the createElement case rules read it.</summary>
    internal string InterfaceContentType => _document is { } doc && !ReferenceEquals(doc, State?.Document)
        ? doc.ContentType
        : State?.MediaType ?? "text/html";

    /// <summary>HTML §4.2.1 document.characterSet: the Encoding Standard's name for the
    /// encoding the document was decoded with; inputEncoding and charset are aliases.</summary>
    public string characterSet => State?.Charset ?? EncodingNames.Utf8;
    public string inputEncoding => characterSet;
    public string charset => characterSet;

    public void close()
    {
        if (_writeBuffer is null) return;
        var markup = _writeBuffer;
        _writeBuffer = null;
        var engine = JsEngine.For(_engine);
        if (engine?.ParentContextEngine is not { } parent ||
            engine.FrameElementWrapper is not JsElement frame) return;
        var frameNode = frame.Node;
        var navigationVersion = ++frameNode.FrameNavigationVersion;
        // HTML §8.5.1: the same Document object persists across the open/write/close stream —
        // a facade captured before the stream began keeps serving the frame document.
        var persistedFacade = frameNode.CachedFrameDocument;
        try
        {
            // close() closes the parser: the written stream is parsed now, before control
            // returns to the script (document.write-02 reads the new document immediately).
            var width = int.TryParse(frameNode.Attributes.GetValueOrDefault("width"), out var w) && w > 0 ? w : 300;
            var height = int.TryParse(frameNode.Attributes.GetValueOrDefault("height"), out var h) && h > 0 ? h : 150;
            var child = Parser.ParseChildPage(markup, isSrcdoc: true, parent.DocumentBaseUrl,
                width, height, parent.DocumentState.Session, parent, frameNode, frameNode.ChildPage.SandboxFlags);
            frameNode.ChildPage = child;
            if (persistedFacade is not null && child.Engine is not null)
            {
                // Rebind the persisted facade onto the new parse and make it THE engine's
                // facade, so both the captured reference and future contentDocument reads
                // resolve to one document object.
                persistedFacade.RebindFrameDocument(child.Engine.RawEngine, child.Engine.DocumentFacade.RootNode,
                    child.Engine.SourceDocument);
                child.Engine.SetDocumentFacade(persistedFacade);
                frameNode.CachedFrameDocument = persistedFacade;
            }
            // The load event is a task, not a synchronous side effect of close().
            parent.EnqueueMacrotask(() =>
            {
                if (navigationVersion != frameNode.FrameNavigationVersion) return;
                EventDispatcher.DispatchToNode(frameNode, "load", parent);
            });
        }
        catch (Exception ex)
        {
            parent.DocumentState.Session?.Diagnostics.Enqueue($"document.write: {ex.Message}");
            Console.WriteLine($"[document.write] {ex.Message}");
        }
    }

    // ---- document metadata ----
    // The title's authority is the engine tree (HTML §4.2.2: the child text content of the title
    // element) — the getter reads the projected TITLE element, so mutations through the engine
    // (write streams, textContent, re-projection) are visible immediately instead of going stale
    // against a separate AngleSharp document. The AngleSharp write stays for serialization truth
    // (head.innerHTML), and _title serves the synthetic-root facade path where no TITLE exists.

    public string title
    {
        get
        {
            if (_document is { } doc)
            {
                var docTitle = doc.QuerySelector("title");
                return docTitle is not null ? NormalizeTitleText(docTitle.TextContent ?? string.Empty) : (_title ?? string.Empty);
            }
            if (FindFirst(_root, n => n.TagName == "TITLE") is not { } titleElement)
                return _title ?? string.Empty;
            return TitleText(titleElement);
        }
        set
        {
            var title = value ?? string.Empty;
            _title = title;
            if (FindFirst(_root, n => n.TagName == "TITLE") is { } titleElement)
            {
                // TITLE parses as RCDATA, so its content is its own folded text; a #text child
                // can only exist through a synthetic path — fold it in on both sides.
                titleElement.Children.Clear();
                titleElement.SetOwnText(title);
            }
            if (_document is { } doc) doc.Title = title;
            JsEngine.For(_engine)?.OnTitleChange?.Invoke(title);
        }
    }

    /// <summary>designMode (HTML §7.5.3): "on" when the document is in design mode,
    /// "off" otherwise. The setter accepts "on"/"off" case-insensitively; any other
    /// value is ignored. Design mode makes the entire document editable — the
    /// isContentEditable inference must consult this flag (contenteditable region,
    /// S5 batch 3 renewed grant). The editing behavior itself (text insertion on
    /// keypress) requires testdriver keyboard input — S4 infrastructure.</summary>
    public string designMode
    {
        get => _designMode ? "on" : "off";
        set
        {
            if (string.Equals(value, "on", StringComparison.OrdinalIgnoreCase))
                _designMode = true;
            else if (string.Equals(value, "off", StringComparison.OrdinalIgnoreCase))
                _designMode = false;
            // Other values are ignored per spec.
        }
    }

    private bool _designMode;

    /// <summary>Whether this document is in design mode (internal accessor for
    /// isContentEditable inference).</summary>
    internal bool IsDesignMode => _designMode;

    private static string TitleText(LayoutNode titleElement) => titleElement.Text +
        string.Concat(titleElement.Children.Where(c => c.TagName == "#text").Select(c => c.Text));

    /// <summary>HTML §3.1.2 strip and collapse ASCII whitespace for document.title.</summary>
    private static string NormalizeTitleText(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return string.Empty;
        var sb = new System.Text.StringBuilder(raw.Length);
        var inWs = true;
        foreach (var ch in raw)
        {
            if (ch is ' ' or '\t' or '\n' or '\f' or '\r')
            {
                if (!inWs) { sb.Append(' '); inWs = true; }
            }
            else
            {
                sb.Append(ch);
                inWs = false;
            }
        }
        if (sb.Length > 0 && sb[^1] == ' ') sb.Length--;
        return sb.ToString();
    }

    /// <summary>The engine tree's root node, for walkers rooted at the document itself.</summary>
    internal LayoutNode RootNode => _root;
    internal IDocument? SourceDocument => _document;

    /// <summary>document.location — same object as window.location. A document without a
    /// browsing context (implementation-created, new Document()) reads null.</summary>
    public JsLocation? location => _document is { } doc && !IsPageDocument ? null : JsEngine.For(_engine)?.Location;

    public string URL => _document is { } doc && !IsPageDocument
        ? "about:blank" // DOM §3.5: documents without a browsing context are at about:blank
        : JsEngine.For(_engine)?.CurrentUrl ?? Parser.BaseUrl ?? "";
    public string domain
    {
        get
        {
            try { return JsEngine.For(_engine)?.Origin is { } b && Uri.TryCreate(b, UriKind.Absolute, out var u) ? u.Host : ""; }
            catch { return ""; }
        }
        set
        {
            // HTML §6.4 document.domain setter: registering relaxes same-origin. A page with an
            // opaque origin (sandboxed without allow-same-origin) cannot register — the setter
            // raises SecurityError (dom: sandboxed-document_domain). A value that is not a
            // suffix of the current host is rejected the same way.
            var eng = JsEngine.For(_engine) ?? throw JsErrors.Dom(_engine, "SecurityError",
                "Blocked a frame with an opaque origin from setting document.domain.");
            if (!eng.SandboxAllowsSameOrigin || eng.Origin == "null")
                throw JsErrors.Dom(_engine, "SecurityError",
                    "Blocked a frame with an opaque origin from setting document.domain.");
            if (!Uri.TryCreate(eng.Origin, UriKind.Absolute, out var current) ||
                !Uri.TryCreate("http://" + value, UriKind.Absolute, out var target) ||
                current.Host != target.Host && !current.Host.EndsWith("." + target.Host, StringComparison.OrdinalIgnoreCase))
                throw JsErrors.Dom(_engine, "SecurityError",
                    $"Cannot set document.domain to '{value}' from origin '{eng.Origin}'.");
            // Same-host registration: the observable state stays the host; the relaxed-access
            // table this target tracks is a no-op in the single-origin serving environment.
        }
    }
    // ---- obsolete document color IDL (HTML §15.3.2): each accessor reads and writes the
    // body element's presentational content attribute (text/bgcolor/link/vlink/alink),
    // empty default. document-color-01..04 exercise the set/get round trips and the
    // body-attribute mirror; removing the body makes the getters read "".
    // Instance methods over _root (not JsEngine.DocumentFacade.RootNode): a document
    // created via createHTMLDocument or an iframe has its own projection root, and the
    // color IDL must read/write THAT document's body — not the main document's
    // (document-color-01's createHTMLDocument/frameset cases check for cross-document leaks).

    private string BodyColor(string attribute)
    {
        var bodyNode = FindFirstColorNode(_root, "BODY") ?? FindFirstColorNode(_root, "FRAMESET");
        return bodyNode is null ? "" : bodyNode.Attributes.GetValueOrDefault(attribute, "");
    }

    private void SetBodyColor(string attribute, string value)
    {
        var bodyNode = FindFirstColorNode(_root, "BODY") ?? FindFirstColorNode(_root, "FRAMESET");
        // The color IDL attributes are [LegacyNullToEmptyString]: null stores the empty
        // attribute value, not a null dictionary entry (document-color-02).
        if (bodyNode is not null) bodyNode.Attributes[attribute] = value ?? "";
    }

    private static LayoutNode? FindFirstColorNode(LayoutNode? root, string tag)
    {
        if (root is null) return null;
        var stack = new System.Collections.Generic.Stack<LayoutNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (node.TagName == tag) return node;
            for (var i = node.Children.Count - 1; i >= 0; i--) stack.Push(node.Children[i]);
        }
        return null;
    }

    private string FgColorValue
    {
        get => BodyColor("text");
        set => SetBodyColor("text", value);
    }

    private string BgColorValue
    {
        get => BodyColor("bgcolor");
        set => SetBodyColor("bgcolor", value);
    }

    private string LinkColorValue
    {
        get => BodyColor("link");
        set => SetBodyColor("link", value);
    }

    private string VLinkColorValue
    {
        get => BodyColor("vlink");
        set => SetBodyColor("vlink", value);
    }

    private string ALinkColorValue
    {
        get => BodyColor("alink");
        set => SetBodyColor("alink", value);
    }

    // The color IDL attributes are [LegacyNullToEmptyString] (REC ch. 11): setting null
    // stores the empty string, not "null". The property type is object so the interop's
    // ConvertArgument(typeof(object)) routes JS null/undefined to C# null via ToObject()
    // instead of DOMString-converting to the literal "null"/"undefined" strings.
    public object fgColor
    {
        get => FgColorValue;
        set => FgColorValue = value?.ToString() ?? "";
    }

    public object bgColor
    {
        get => BgColorValue;
        set => BgColorValue = value?.ToString() ?? "";
    }

    public object linkColor
    {
        get => LinkColorValue;
        set => LinkColorValue = value?.ToString() ?? "";
    }

    public object vlinkColor
    {
        get => VLinkColorValue;
        set => VLinkColorValue = value?.ToString() ?? "";
    }

    public object alinkColor
    {
        get => ALinkColorValue;
        set => ALinkColorValue = value?.ToString() ?? "";
    }

    public string compatMode => _document?.CompatMode ?? "CSS1Compat";

    /// <summary>document.documentURI — the document's URL as a string (DOM §3.5); same value
    /// as document.URL.</summary>
    public string documentURI => URL;

    /// <summary>document.baseURI — the document's own base URL (DOM §4.4), as every node in it
    /// reports. A document without a browsing context has only its about:blank address.</summary>
    public string baseURI => _document is not null && !IsPageDocument
        ? URL : JsEngine.For(_engine)?.DocumentBaseUrl ?? URL;

    // ---- document-node mutation (DOM §4.4): doctype/PI/comment/element appends at the
    // document level. The dom/common.js setup appends elements and PIs to implementation-
    // created documents; the page document never needed these before. ----

    private DocumentState? StateOrNull => JsEngine.For(_engine)?.DocumentState;

    private JsElement WrapNode(INode node)
    {
        var state = StateOrNull ?? throw new InvalidOperationException("The engine has no document state.");
        return JsElement.For(_engine, state.ForDomNode(node));
    }

    /// <summary>document.appendChild(node): a doctype appends before the document element, an
    /// element becomes the document element when none exists, PI/comment appends freely;
    /// anything else raises HierarchyRequestError (DOM §4.4).</summary>
    public JsElement appendChild(JsElement child)
    {
        if (_document is not { } document || child.Node.DomNode is not { } dom)
            throw JsErrors.Dom(_engine, "HierarchyRequestError", "The node cannot be appended to this document.");
        switch (dom)
        {
            case IDocumentType when document.Doctype is not null:
                throw JsErrors.Dom(_engine, "HierarchyRequestError", "This document already has a doctype.");
            case IElement when document.DocumentElement is not null:
                throw JsErrors.Dom(_engine, "HierarchyRequestError", "This document already has a document element.");
            case IElement or IDocumentType or IProcessingInstruction or IComment:
                document.AppendChild(dom);
                break;
            default:
                throw JsErrors.Dom(_engine, "HierarchyRequestError", "This node cannot be a child of a document.");
        }
        return child;
    }

    /// <summary>document.insertBefore(node, ref): document-level insertion before the given
    /// child (DOM §4.4).</summary>
    public JsElement insertBefore(JsElement child, JsElement? reference)
    {
        if (_document is not { } document || child.Node.DomNode is not { } dom)
            throw JsErrors.Dom(_engine, "HierarchyRequestError", "The node cannot be inserted into this document.");
        if (reference is not { } refElement || refElement.Node.DomNode is not { } refDom ||
            !ReferenceEquals(refDom.Parent, document))
            throw JsErrors.Dom(_engine, "NotFoundError", "The reference node is not a child of this document.");
        switch (dom)
        {
            case IElement when document.DocumentElement is not null &&
                !ReferenceEquals(document.DocumentElement, dom):
                throw JsErrors.Dom(_engine, "HierarchyRequestError", "This document already has a document element.");
            case IElement or IDocumentType or IProcessingInstruction or IComment:
                document.InsertBefore(dom, refDom);
                break;
            default:
                throw JsErrors.Dom(_engine, "HierarchyRequestError", "This node cannot be a child of a document.");
        }
        return child;
    }

    /// <summary>document.removeChild(child): document-level removal (DOM §4.4).</summary>
    public JsElement removeChild(JsElement? child)
    {
        if (_document is not { } document || child is not { } childElement ||
            childElement.Node.DomNode is not { } dom || !ReferenceEquals(dom.Parent, document))
            throw JsErrors.Dom(_engine, "NotFoundError", "The node to be removed is not a child of this document.");
        document.RemoveChild(dom);
        return childElement;
    }

    /// <summary>document.replaceChild(newNode, oldNode): document-level replacement (DOM §4.4).
    /// Enforces the same document-level hierarchy constraints as appendChild/insertBefore:
    /// one document element, one doctype, and only element/doctype/PI/comment children.</summary>
    public JsElement replaceChild(JsElement newNode, JsElement oldNode)
    {
        if (_document is not { } document || newNode.Node.DomNode is not { } newDom)
            throw JsErrors.Dom(_engine, "HierarchyRequestError", "The node cannot be inserted into this document.");
        if (oldNode.Node.DomNode is not { } oldDom || !ReferenceEquals(oldDom.Parent, document))
            throw JsErrors.Dom(_engine, "NotFoundError", "The node to be replaced is not a child of this document.");
        switch (newDom)
        {
            case IDocumentType when document.Doctype is not null && !ReferenceEquals(document.Doctype, oldDom):
                throw JsErrors.Dom(_engine, "HierarchyRequestError", "This document already has a doctype.");
            case IElement when document.DocumentElement is not null &&
                !ReferenceEquals(document.DocumentElement, oldDom):
                throw JsErrors.Dom(_engine, "HierarchyRequestError", "This document already has a document element.");
            case IElement or IDocumentType or IProcessingInstruction or IComment:
                document.ReplaceChild(newDom, oldDom);
                break;
            default:
                throw JsErrors.Dom(_engine, "HierarchyRequestError", "This node cannot be a child of a document.");
        }
        return oldNode;
    }

    /// <summary>The document element's wrapper: the authoritative document's element when the
    /// facade has one, otherwise the projection root's first element child.</summary>
    private JsElement? DocumentElementWrapper()
    {
        if (_document?.DocumentElement is { } domElement && State is { } state)
            return JsElement.For(_engine, state.ForDomNode(domElement));
        if (_root.Children.Count > 0 && _root.Children[0].TagName != "#document-type")
            return JsElement.For(_engine, _root.Children[0]);
        return null;
    }

    /// <summary>document.lookupNamespaceURI(prefix): the document delegates to its document
    /// element; a document without one resolves null (DOM §3.7).</summary>
    public string? lookupNamespaceURI(JsValue? prefix) => DocumentElementWrapper()?.lookupNamespaceURI(prefix);

    /// <summary>document.isDefaultNamespace(namespace): delegates to the document element; a
    /// document with no document element is in the default (empty) namespace.</summary>
    public bool isDefaultNamespace(JsValue? namespaceUri)
    {
        var wrapper = DocumentElementWrapper();
        if (wrapper is null)
            return namespaceUri is null || namespaceUri.IsUndefined() || namespaceUri.IsNull() ||
                namespaceUri.ToString() == "";
        return wrapper.isDefaultNamespace(namespaceUri);
    }

    /// <summary>document.lookupPrefix(namespace): delegates to the document element.</summary>
    public string? lookupPrefix(JsValue? namespaceUri) => DocumentElementWrapper()?.lookupPrefix(namespaceUri);

    /// <summary>document.isEqualNode(other) / isSameNode(other): the document node compares
    /// through its document-rooted LayoutNode (DOM §4.2).</summary>
    public bool isEqualNode(JsValue? other) =>
        other is not null && !other.IsUndefined() && !other.IsNull() &&
        JsElement.NodeOf(_engine, other) == _root && other.ToObject() is JsDocument;

    public bool isSameNode(JsValue? other) =>
        other is not null && !other.IsUndefined() && !other.IsNull() &&
        other.ToObject() is JsDocument && ReferenceEquals(other.ToObject(), this);

    /// <summary>DOM Normalizer on the document: merges adjacent text nodes everywhere.</summary>
    public void normalize() => JsElement.NormalizeNode(_root);

    // ---- cookies (the owning browser window's HTTP jar) ----
    public string cookie
    {
        get => JsEngine.For(_engine) is { } owner
            ? owner.DocumentState.Session?.GetDocumentCookie(owner.CurrentUrl) ?? string.Empty : string.Empty;
        set
        {
            if (JsEngine.For(_engine) is { } owner)
                owner.DocumentState.Session?.SetDocumentCookie(owner.CurrentUrl, value);
        }
    }

    // ---- DOM Traversal Level 2 (Phase 9) ----
    // The root may be any Node — including the document itself (dom/traversal/NodeIterator
    // "createNodeIterator() parameter defaults"). A null/undefined filter normalizes to no-filter,
    // so createTreeWalker(root, bitMask, null) never reads acceptNode off it.

    public JsTreeWalker createTreeWalker(JsElement root, double whatToShow = 4294967295, JsValue? filter = null) =>
        new(_engine, root.Node, (uint)whatToShow, NormalizeTraversalFilter(filter), root);

    public JsTreeWalker createTreeWalker(JsDocument root, double whatToShow = 4294967295, JsValue? filter = null) =>
        new(_engine, root.RootNode, (uint)whatToShow, NormalizeTraversalFilter(filter), root);

    public JsNodeIterator createNodeIterator(JsElement root, double whatToShow = 4294967295, JsValue? filter = null) =>
        new(_engine, root.Node, (uint)whatToShow, NormalizeTraversalFilter(filter), root);

    public JsNodeIterator createNodeIterator(JsDocument root, double whatToShow = 4294967295, JsValue? filter = null) =>
        new(_engine, root.RootNode, (uint)whatToShow, NormalizeTraversalFilter(filter), root);

    internal static JsValue? NormalizeTraversalFilter(JsValue? filter) =>
        filter is null || filter.IsUndefined() || filter.IsNull() ? null : filter;

    // ---- tree helpers (iterative to avoid stack overflow from deep/cyclic trees) ----
    private static LayoutNode? FindById(LayoutNode root, string id)
    {
        var stack = new Stack<LayoutNode>();
        stack.Push(root);
        var visited = new HashSet<LayoutNode>(ReferenceEqualityComparer.Instance);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (!visited.Add(node)) continue;
            if (node.Id == id) return node;
            for (int i = node.Children.Count - 1; i >= 0; i--)
                stack.Push(node.Children[i]);
        }
        return null;
    }

    private static LayoutNode? FindFirst(LayoutNode root, Func<LayoutNode, bool> predicate)
    {
        var stack = new Stack<LayoutNode>();
        stack.Push(root);
        var visited = new HashSet<LayoutNode>(ReferenceEqualityComparer.Instance);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (!visited.Add(node)) continue;
            if (predicate(node)) return node;
            for (int i = node.Children.Count - 1; i >= 0; i--)
                stack.Push(node.Children[i]);
        }
        return null;
    }

    private static List<LayoutNode> FindAll(LayoutNode root, Func<LayoutNode, bool> predicate)
    {
        var results = new List<LayoutNode>();
        var stack = new Stack<LayoutNode>();
        stack.Push(root);
        var visited = new HashSet<LayoutNode>(ReferenceEqualityComparer.Instance);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (!visited.Add(node)) continue;
            if (predicate(node)) results.Add(node);
            for (int i = node.Children.Count - 1; i >= 0; i--)
                stack.Push(node.Children[i]);
        }
        return results;
    }
}

/// <summary>The `new Document()` facade: an XML document (application/xml) with no doctype
/// and no document element (DOM §3.5's create-a-Document), distinct from the page document so
/// the Web IDL brand resolves to Document rather than HTMLDocument.</summary>
public class JsStandaloneDocument : JsDocument
{
    internal JsStandaloneDocument(Engine engine, LayoutNode root, IDocument document)
        : base(engine, root, document) { }
}
