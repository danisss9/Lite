using System.Collections.Concurrent;
using Lite.Models;

namespace Lite.Scripting.Dom;

/// <summary>Resolves the Web IDL interface name a host wrapper must present to script. Names
/// feed <c>__lite_brand</c> (see the JsEngine bootstrap), which chains each wrapper's prototype
/// into the per-interface hierarchy (toStringTag, constructor identity, instanceof).</summary>
internal static class WebIdlInterfaces
{
    private static readonly ConcurrentDictionary<string, string> TagCache = new(StringComparer.Ordinal);

    private static readonly Dictionary<Type, string> TypeMap = new()
    {
        [typeof(JsDocument)] = "HTMLDocument",
        [typeof(JsTreeWalker)] = "TreeWalker",
        [typeof(JsNodeIterator)] = "NodeIterator",
        [typeof(JsNamedNodeMap)] = "NamedNodeMap",
        [typeof(JsAttr)] = "Attr",
        [typeof(JsClassList)] = "DOMTokenList",
        [typeof(JsComputedStyle)] = "CSSStyleDeclaration",
        [typeof(JsStyle)] = "CSSStyleDeclaration",
        [typeof(JsHistory)] = "History",
        [typeof(JsLocation)] = "Location",
        [typeof(JsStorage)] = "Storage",
        [typeof(JsNavigator)] = "Navigator",
        [typeof(JsWindow)] = "Window",
        [typeof(JsWindowProxy)] = "Window",
        [typeof(JsEvent)] = "Event",
        [typeof(JsEventTarget)] = "EventTarget",
        [typeof(JsNodeList)] = "NodeList",
        [typeof(JsHtmlCollection)] = "HTMLCollection",
        [typeof(JsHtmlAllCollection)] = "HTMLAllCollection",
        [typeof(JsBlob)] = "Blob",
        [typeof(JsFileReader)] = "FileReader",
        [typeof(JsFile)] = "File",
        [typeof(JsFileList)] = "FileList",
        [typeof(JsUrl)] = "URL",
        [typeof(JsUrlSearchParams)] = "URLSearchParams",
        [typeof(JsFormData)] = "FormData",
        [typeof(JsHeaders)] = "Headers",
        [typeof(JsResponse)] = "Response",
        [typeof(JsRequest)] = "Request",
        [typeof(JsCanvas)] = "HTMLCanvasElement",
        [typeof(JsCanvasContext2D)] = "CanvasRenderingContext2D",
        [typeof(JsTextMetrics)] = "TextMetrics",
        // Text track wrappers (S8 batch 1, patch s8-b1-webidl-typemap). JsTrackEvent needs no
        // entry: it is a JsEvent subclass and brands through JsEvent.InterfaceName ("TrackEvent").
        [typeof(Media.JsTextTrack)] = "TextTrack",
        [typeof(Media.JsTextTrackList)] = "TextTrackList",
        [typeof(Media.JsTextTrackCue)] = "TextTrackCue",
        [typeof(Media.JsTextTrackCueList)] = "TextTrackCueList",
        // Canvas script wrappers (S8 batch 2, patch s8-b2-webidl-typemap): branding for
        // host-constructed ImageData/Path2D objects (instanceof, String(obj) toStringTag).
        // ImageData the INTERFACE is 2014-target (§4.11.4.2: createImageData/getImageData
        // return ImageData objects needing branding); only the global CONSTRUCTOR is
        // post-target (coordinator ruling) — the KnownInterfaces entry is omitted so
        // cross-realm proxies do not resolve 'ImageData' as a constructor.
        [typeof(Media.JsImageData)] = "ImageData",
        [typeof(Media.JsPath2D)] = "Path2D",
        [typeof(JsBoundingClientRect)] = "DOMRect",
        [typeof(JsMessageChannel)] = "MessageChannel",
        [typeof(JsMessagePort)] = "MessagePort",
        [typeof(JsXmlHttpRequest)] = "XMLHttpRequest",
        [typeof(JsMutationObserver)] = "MutationObserver",
        [typeof(JsMutationRecord)] = "MutationRecord",
        [typeof(JsResizeObserver)] = "ResizeObserver",
        [typeof(JsIntersectionObserver)] = "IntersectionObserver",
        [typeof(JsIntersectionObserverEntry)] = "IntersectionObserverEntry",
        [typeof(JsRange)] = "Range",
        [typeof(JsSelection)] = "Selection",
        // PR-S5-2 (S5 batch 1): ValidityState branding so input.validity presents
        // [object ValidityState] and validity.valid etc. resolve through the
        // interface prototype chain. The type lives in Lite/Interaction (S5 custody);
        // this TypeMap row is the DOM-bindings side of the branding.
        [typeof(Lite.Interaction.ValidityState)] = "ValidityState",
    };

    public static string? For(object value)
    {
        if (value is JsEvent evt) return evt.InterfaceName ?? "Event";
        if (value is JsElement element) return ForNode(element.Node);
        // A document facade that is NOT the page's own document presents by its content
        // type: implementation-created XML documents (createDocument, new Document()) are
        // XMLDocument (DOMImplementation-createDocument asserts the prototype), HTML-typed
        // ones (createHTMLDocument) are HTMLDocument. The page document keeps HTMLDocument,
        // whose prototype chains to Document.prototype either way.
        if (value is JsDocument document && !document.IsPageDocument)
            return string.Equals(document.InterfaceContentType, "text/html", StringComparison.OrdinalIgnoreCase)
                ? "HTMLDocument" : "XMLDocument";
        return TypeMap.TryGetValue(value.GetType(), out var name) ? name : null;
    }

    internal static string ForNode(LayoutNode node) => node.TagName switch
    {
        "#text" => "Text",
        "#cdata" => "Text", // CDATASection extends Text in the DOM interface hierarchy
        "#comment" => "Comment",
        "#document-type" => "DocumentType",
        "#document-fragment" => "DocumentFragment",
        "#pi" => "ProcessingInstruction",
        _ => ForElementNode(node),
    };

    private const string HtmlNamespaceUri = "http://www.w3.org/1999/xhtml";
    private const string SvgNamespaceUri = "http://www.w3.org/2000/svg";

    /// <summary>Namespace-aware element interface resolution (DOM4 §4.5; HTML 5.0 §4.2).
    /// The §4.2 element interface table applies to <b>HTML-namespace</b> elements only — a
    /// createElementNS'd element in a foreign or null namespace is a plain <c>Element</c>,
    /// not <c>HTMLElement</c>/<c>HTMLSpanElement</c>. Within the HTML namespace the interface
    /// follows the <b>local name</b>, not the qualified name: a prefix
    /// (<c>createElementNS(HTMLNS, "html:span")</c>) does not change the interface.
    /// Falls back to the tag-name resolution when no authoritative DOM node is attached
    /// (projection-only path).</summary>
    private static string ForElementNode(LayoutNode node)
    {
        if (node.DomNode is AngleSharp.Dom.IElement domElement)
        {
            var ns = domElement.NamespaceUri;
            // Only the explicit HTML namespace URI gets the §4.2 interface table. A null or
            // empty namespace (createElementNS(null, "span")) is a plain Element — the
            // createElement path stamps the HTML URI on its elements, so parsed and
            // createElement'd HTML elements always carry the explicit URI.
            var isHtmlNs = string.Equals(ns, HtmlNamespaceUri, StringComparison.Ordinal);
            if (!isHtmlNs)
            {
                if (string.Equals(ns, SvgNamespaceUri, StringComparison.Ordinal) &&
                    SvgTags.Contains(domElement.LocalName.ToLowerInvariant()))
                    return "SVGElement";
                return "Element";
            }
            // HTML namespace: resolve by local name so a prefix does not change the interface.
            var local = domElement.LocalName;
            return TagCache.GetOrAdd("ns:" + local, t => ElementInterface(local));
        }
        return TagCache.GetOrAdd(node.TagName, ElementInterface);
    }

    private static readonly HashSet<string> KnownInterfaces = new(StringComparer.Ordinal);

    /// <summary>True when the name is one of the interface names this projection can report —
    /// the set a cross-realm window proxy answers as a brand-checking constructor.</summary>
    internal static bool IsInterfaceName(string name)
    {
        if (KnownInterfaces.Count == 0)
            lock (KnownInterfaces)
            {
                foreach (var value in ElementTags.Values) KnownInterfaces.Add(value);
                foreach (var value in TypeMap.Values) KnownInterfaces.Add(value);
                foreach (var known in new[]
                {
                    "Element", "Node", "EventTarget", "HTMLElement", "SVGElement", "Document",
                    "HTMLDocument", "XMLDocument", "DocumentFragment", "CharacterData", "Text", "Comment",
                    "DocumentType", "Window", "Location", "History", "Navigator", "Event",
                    "CustomEvent", "CSSStyleDeclaration", "DOMTokenList", "NodeList",
                    "HTMLCollection", "MediaQueryList", "Selection", "Range", "Attr",
                    // §4.2's fallback interface and the §4.8.11/§4.2.6 leaf interfaces a
                    // wrapper can be branded with but that no tag name reaches directly.
                    "HTMLUnknownElement", "HTMLMediaElement", "CDATASection", "ProcessingInstruction",
                    // Text track interfaces (S8 batch 1) — branded wrappers no tag name reaches.
                    "TextTrack", "TextTrackList", "TextTrackCue", "TextTrackCueList", "TrackEvent",
                    // Canvas script interfaces (S8 batch 2) — branded wrappers no tag reaches.
                    // ImageData omitted: its global constructor is post-target (coordinator
                    // ruling); the TypeMap row above still brands createImageData/getImageData
                    // results. Path2D stays (2014-target).
                    "Path2D",
                    // Error constructors a cross-realm defaultView proxy resolves in the
                    // accessing realm (assert_throws_dom reads doc.defaultView.DOMException).
                    "DOMException", "TypeError", "Error",
                }) KnownInterfaces.Add(known);
            }
        return KnownInterfaces.Contains(name);
    }

    private static string ElementInterface(string tagName)
    {
        // SVG content keeps one interface in the 2014 snapshot; MathML nodes have none
        // (they are plain Elements). Tags are stored uppercased by the projection.
        var local = tagName.ToLowerInvariant();
        if (SvgTags.Contains(local)) return "SVGElement";
        if (ElementTags.TryGetValue(local, out var name)) return name;
        // HTML 5.0 §4.2: the element interface table covers every element this specification
        // defines, so a name it does not define is HTMLUnknownElement — not HTMLElement.
        // §4.2's own table ends in plain HTMLElement for the elements that have no dedicated
        // interface, and §10 still defines the obsolete ones, so both sets stay HTMLElement.
        if (PlainHtmlTags.Contains(local)) return "HTMLElement";
        // MathML has no Host interface in the 2014 snapshot, so its elements are plain
        // Elements. The projection carries only the tag name (no namespace) and cannot tell
        // them apart from an invented HTML name, so they keep the pre-existing HTMLElement
        // answer rather than being newly reported as HTMLUnknownElement.
        return MathMlTags.Contains(local) ? "HTMLElement" : "HTMLUnknownElement";
    }

    /// <summary>HTML 5.0 §4.2 elements whose entry in the interface table is plain
    /// <c>HTMLElement</c>, together with the obsolete-but-still-defined names of §10. Kept
    /// separate from <see cref="ElementTags"/> because a missing name here is the difference
    /// between HTMLElement and HTMLUnknownElement, which WPT asserts directly.</summary>
    private static readonly HashSet<string> PlainHtmlTags = new(StringComparer.Ordinal)
    {
        // §4.2 conforming elements with no dedicated interface.
        "abbr", "address", "article", "aside", "b", "bdi", "bdo", "cite", "code", "dd", "dfn",
        "dt", "em", "figcaption", "figure", "footer", "header", "hgroup", "i", "kbd", "main",
        "mark", "nav", "noscript", "rp", "rt", "ruby", "s", "samp", "section", "small", "strong",
        "sub", "summary", "sup", "u", "var", "wbr",
        // §10.2 obsolete features: defined elements, so not HTMLUnknownElement.
        "acronym", "basefont", "bgsound", "big", "blink", "center", "isindex", "menuitem",
        "multicol", "nextid", "nobr", "noembed", "noframes", "rb", "rtc", "spacer", "strike",
        "tt", "xmp",
    };

    /// <summary>MathML local names (MathML in HTML, §4.8.15's <c>math</c> subtree). The 2014
    /// snapshot gives them no interface; the tag-only projection cannot distinguish them from
    /// an invented HTML name, so they keep HTMLElement rather than becoming "unknown".</summary>
    private static readonly HashSet<string> MathMlTags = new(StringComparer.Ordinal)
    {
        "math", "maction", "maligngroup", "malignmark", "menclose", "merror", "mfenced", "mfrac",
        "mglyph", "mi", "mlabeledtr", "mmultiscripts", "mn", "mo", "mover", "mpadded", "mphantom",
        "mroot", "mrow", "ms", "mspace", "msqrt", "mstyle", "msub", "msubsup", "msup", "mtable",
        "mtd", "mtext", "mtr", "munder", "munderover", "semantics", "annotation", "annotation-xml",
    };

    private static readonly HashSet<string> SvgTags = new(StringComparer.Ordinal)
    {
        "svg", "g", "defs", "symbol", "use", "switch", "view", "desc",
        "path", "rect", "circle", "ellipse", "line", "polyline", "polygon", "text", "tspan",
        "textpath", "marker", "clippath", "mask", "pattern", "lineargradient", "radialgradient",
        "stop", "filter", "foreignobject", "image", "animate", "animatemotion", "animatetransform",
        "set", "feblend", "fecolormatrix", "fecomponenttransfer", "fecomposite", "feconvolvematrix",
        "fediffuselighting", "fedisplacementmap", "fedistantlight", "feflood", "fefunca", "fefuncb",
        "fefuncg", "fefuncr", "fegaussianblur", "femerge", "femergenode", "femorphology",
        "feoffset", "fepointlight", "fespecularlighting", "fespotlight", "fetile", "feturbulence",
    };

    private static readonly Dictionary<string, string> ElementTags = new(StringComparer.Ordinal)
    {
        ["html"] = "HTMLHtmlElement", ["head"] = "HTMLHeadElement", ["body"] = "HTMLBodyElement",
        ["frameset"] = "HTMLFrameSetElement", ["title"] = "HTMLTitleElement",
        ["base"] = "HTMLBaseElement", ["link"] = "HTMLLinkElement", ["meta"] = "HTMLMetaElement",
        ["style"] = "HTMLStyleElement", ["script"] = "HTMLScriptElement",
        ["iframe"] = "HTMLIFrameElement", ["frame"] = "HTMLFrameElement",
        ["div"] = "HTMLDivElement", ["p"] = "HTMLParagraphElement", ["img"] = "HTMLImageElement",
        ["span"] = "HTMLSpanElement",
        ["input"] = "HTMLInputElement", ["button"] = "HTMLButtonElement", ["form"] = "HTMLFormElement",
        ["label"] = "HTMLLabelElement", ["fieldset"] = "HTMLFieldSetElement", ["legend"] = "HTMLLegendElement",
        ["select"] = "HTMLSelectElement", ["datalist"] = "HTMLDataListElement",
        ["optgroup"] = "HTMLOptGroupElement", ["option"] = "HTMLOptionElement",
        ["textarea"] = "HTMLTextAreaElement", ["output"] = "HTMLOutputElement",
        ["progress"] = "HTMLProgressElement", ["meter"] = "HTMLMeterElement",
        ["a"] = "HTMLAnchorElement", ["area"] = "HTMLAreaElement", ["map"] = "HTMLMapElement",
        ["table"] = "HTMLTableElement", ["caption"] = "HTMLTableCaptionElement",
        ["colgroup"] = "HTMLTableColElement", ["col"] = "HTMLTableColElement",
        ["thead"] = "HTMLTableSectionElement", ["tbody"] = "HTMLTableSectionElement",
        ["tfoot"] = "HTMLTableSectionElement", ["tr"] = "HTMLTableRowElement",
        ["td"] = "HTMLTableCellElement", ["th"] = "HTMLTableCellElement",
        ["ul"] = "HTMLUListElement", ["ol"] = "HTMLOListElement", ["dl"] = "HTMLDListElement",
        ["li"] = "HTMLLIElement", ["br"] = "HTMLBRElement", ["hr"] = "HTMLHRElement",
        ["pre"] = "HTMLPreElement", ["listing"] = "HTMLPreElement", ["plaintext"] = "HTMLPreElement",
        ["blockquote"] = "HTMLQuoteElement", ["q"] = "HTMLQuoteElement",
        ["canvas"] = "HTMLCanvasElement", ["audio"] = "HTMLAudioElement",
        ["video"] = "HTMLVideoElement", ["source"] = "HTMLSourceElement", ["track"] = "HTMLTrackElement",
        ["param"] = "HTMLParamElement", ["object"] = "HTMLObjectElement", ["embed"] = "HTMLEmbedElement",
        ["applet"] = "HTMLAppletElement", ["marquee"] = "HTMLMarqueeElement",
        ["template"] = "HTMLTemplateElement", ["time"] = "HTMLTimeElement", ["data"] = "HTMLDataElement",
        ["ins"] = "HTMLModElement", ["del"] = "HTMLModElement", ["menu"] = "HTMLMenuElement",
        ["details"] = "HTMLDetailsElement", ["dialog"] = "HTMLDialogElement",
        ["keygen"] = "HTMLKeygenElement", ["font"] = "HTMLFontElement",
        ["h1"] = "HTMLHeadingElement", ["h2"] = "HTMLHeadingElement", ["h3"] = "HTMLHeadingElement",
        ["h4"] = "HTMLHeadingElement", ["h5"] = "HTMLHeadingElement", ["h6"] = "HTMLHeadingElement",
        ["dir"] = "HTMLDirectoryElement",
    };
}
