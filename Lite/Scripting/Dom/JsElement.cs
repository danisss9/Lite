using Lite.Scripting.Runtime;
using Lite.Extensions;
using Lite.Interaction;
using Lite.Layout;
using Lite.Models;
using Lite.Rendering;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;

namespace Lite.Scripting.Dom;

/// <summary>Lightweight DOM element proxy exposed to JavaScript.</summary>
public class JsElement
{
    private readonly Engine _engine;
    internal readonly LayoutNode Node;
    private INode? DomNode => JsEngine.For(_engine)?.DocumentFacade?.HasAuthoritativeDom == true
        ? Node.DomNode : null;
    private DocumentState? State => JsEngine.For(_engine)?.DocumentState;
    private JsElement Wrap(INode node) => For(_engine, State!.ForDomNode(node));
    private JsStyle? _style;
    private JsHtmlCollection? _childrenCollection;
    private JsNodeList? _childNodeList;

    public JsElement(Engine engine, LayoutNode node)
    {
        _engine = engine;
        Node = node;
        Node.DocumentState ??= JsEngine.For(engine)?.DocumentState;
    }

    // Node identity is stable within each realm, including when another realm wraps the node.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Engine,
        System.Runtime.CompilerServices.ConditionalWeakTable<LayoutNode, JsElement>> _wrappers = new();

    /// <summary>Returns the canonical JsElement wrapper for a node in this realm.</summary>
    public static JsElement For(Engine engine, LayoutNode node)
        => _wrappers.GetValue(engine, _ => new()).GetValue(node, n => new JsElement(engine, n));

    // ---- identity ----
    public string id
    {
        get => (DomNode as IElement)?.Id ?? Node.Id ?? string.Empty;
        set => setAttribute("id", value);
    }
    public string tagName => (DomNode as IElement)?.TagName ?? Node.TagName.ToUpperInvariant();
    public string localName => (DomNode as IElement)?.LocalName ?? Node.TagName.ToLowerInvariant();
    public string? namespaceURI => (DomNode as IElement)?.NamespaceUri;
    /// <summary>Element.prefix: the namespace prefix, or null when the element has none
    /// (a DOM null, not undefined — tests compare with assert_equals(prefix, null)).</summary>
    public string? prefix => (DomNode as IElement)?.Prefix;
    public bool isConnected => DomNode is { } dom
        ? ReferenceEquals(GetDomRoot(dom), State?.Document)
        : GetRootNode() == JsEngine.For(_engine)?.DocumentFacade.documentElement?.Node;

    private static INode GetDomRoot(INode node)
    {
        while (node.Parent is { } parent) node = parent;
        return node;
    }

    // ---- DOM Core Level 2 ----
    /// <summary>True for the CharacterData node kinds: Text, Comment, ProcessingInstruction.</summary>
    private bool IsCharacterData => Node.TagName is "#text" or "#cdata" or "#comment" or "#pi";

    public int nodeType => DomNode is { } dom ? (int)dom.NodeType : Node.TagName switch
    {
        "#text" => 3,            // TEXT_NODE
        "#cdata" => 4,           // CDATA_SECTION_NODE
        "#pi" => 7,              // PROCESSING_INSTRUCTION_NODE
        "#comment" => 8,         // COMMENT_NODE
        "#document" => 9,        // DOCUMENT_NODE
        "#document-fragment" => 11, // DOCUMENT_FRAGMENT_NODE
        _ => 1,                  // ELEMENT_NODE
    };
    public string nodeName => DomNode?.NodeName ?? (Node.TagName switch
    {
        "#text" => "#text",
        "#cdata" => "#cdata-section",
        "#comment" => "#comment",
        "#pi" => Node.Attributes.GetValueOrDefault("_pi_target", ""),
        _ => Node.TagName.ToUpperInvariant(),
    });

    /// <summary>ProcessingInstruction.target.</summary>
    public string? target => DomNode is IProcessingInstruction pi ? pi.Target :
        Node.TagName == "#pi" ? Node.Attributes.GetValueOrDefault("_pi_target", "") : null;

    public JsValue nodeValue
    {
        get => IsCharacterData ? (JsValue)(DomNode?.TextContent ?? Node.DisplayText ?? "") : JsValue.Null;
        // nodeValue is [LegacyNullToEmptyString]: null → "".
        set { if (IsCharacterData) SetCharacterData(CoerceLegacyNull(value)); }
    }

    /// <summary>CharacterData.data — the text of a Text/Comment/PI node.</summary>
    public JsValue data
    {
        get => IsCharacterData ? (JsValue)(DomNode?.TextContent ?? Node.DisplayText ?? "") : JsValue.Undefined;
        // data is [LegacyNullToEmptyString]: null → "".
        set { if (IsCharacterData) SetCharacterData(CoerceLegacyNull(value)); }
    }

    /// <summary>CharacterData.length — code-unit length of the data (else child count for elements).</summary>
    public int length => IsCharacterData ? (DomNode?.TextContent?.Length ?? Node.DisplayText?.Length ?? 0) :
        DomNode?.ChildNodes.Length ?? Node.Children.Count;

    private void SetCharacterData(string data)
    {
        var old = DomNode?.TextContent ?? Node.DisplayText;
        if (DomNode is not null) DomNode.TextContent = data;
        Node.TextOverride = data;
        // CSS 2.1 §5.12.2: the block's ::first-letter split is a function of this text, so the
        // containing blocks must rebuild it (first-letter-nested-002/003). A folded parent keeps
        // its own copy of the text, so re-project it first.
        if (Node.Parent is { DomNode: IElement } parent) ReProjectAfterMutation(parent);
        else Parser.RefreshFirstLetterForAncestors(Node);
        MutationObserverRegistry.NotifyCharacterData(_engine, Node, old);
    }

    // ---- CharacterData mutation API (§ DOM CharacterData) ----
    // offset/count are WebIDL unsigned long (ToUint32): JS strings, doubles, and negatives all
    // coerce — e.g. -1 → 4294967295, -0x100000000+2 → 2 — so the bounds checks match the spec.
    // The trailing params array lets WebIDL "extra arguments are ignored" calls (e.g.
    // substringData(0, 1, 2)) bind — the host binding may not otherwise match a call with surplus args.
    public string substringData(JsValue offset, JsValue count, params JsValue[] _)
    {
        var s = DomNode?.TextContent ?? Node.DisplayText ?? "";
        long o = ToU32(offset);
        if (o > s.Length) ThrowDom("IndexSizeError", "offset is greater than length");
        long c = Math.Min(ToU32(count), s.Length - o);
        return s.Substring((int)o, (int)c);
    }

    public void appendData(JsValue data, params JsValue[] _) =>
        SetCharacterData((DomNode?.TextContent ?? Node.DisplayText ?? "") + CoerceString(data));

    public void insertData(JsValue offset, JsValue data, params JsValue[] _) => replaceData(offset, JsNumber.Create(0), data);

    public void deleteData(JsValue offset, JsValue count, params JsValue[] _) => replaceData(offset, count, (JsValue)"");

    public void replaceData(JsValue offset, JsValue count, JsValue data, params JsValue[] _)
    {
        var s = DomNode?.TextContent ?? Node.DisplayText ?? "";
        long o = ToU32(offset);
        if (o > s.Length) ThrowDom("IndexSizeError", "offset is greater than length");
        long c = Math.Min(ToU32(count), s.Length - o);
        SetCharacterData(string.Concat(s.AsSpan(0, (int)o), CoerceString(data), s.AsSpan((int)(o + c))));
    }

    /// <summary>WebIDL DOMString coercion (null → "null", undefined → "undefined", else ToString).</summary>
    private static string CoerceString(JsValue v) => TypeConverter.ToString(v);

    /// <summary>WebIDL [LegacyNullToEmptyString] DOMString coercion: null → "".</summary>
    private static string CoerceLegacyNull(JsValue v) => v.IsNull() ? "" : TypeConverter.ToString(v);

    /// <summary>WebIDL unsigned-long (ToUint32) coercion: truncate, modulo 2^32, into [0, 2^32).</summary>
    private static long ToU32(JsValue v)
    {
        var n = TypeConverter.ToNumber(v);
        if (double.IsNaN(n) || double.IsInfinity(n)) return 0;
        var m = Math.Truncate(n) % 4294967296.0;
        if (m < 0) m += 4294967296.0;
        return (long)m;
    }

    private static readonly Dictionary<string, int> DomCodes = new()
    {
        ["IndexSizeError"] = 1,
        ["HierarchyRequestError"] = 3,
        ["WrongDocumentError"] = 4,
        ["InvalidCharacterError"] = 5,
        ["NoModificationAllowedError"] = 7,
        ["NotFoundError"] = 8,
        ["NotSupportedError"] = 9,
        ["InvalidStateError"] = 11,
        ["SyntaxError"] = 12,
        ["NamespaceError"] = 14,
        ["InvalidNodeTypeError"] = 24,
    };

    /// <summary>Raises a JS-catchable DOMException (e.name / e.code / e.message, and
    /// e.constructor === DOMException so assert_throws_dom's same-global check passes). Builds the
    /// object directly via the shim's DOMException.prototype — re-entering the engine (Invoke/
    /// Evaluate/Construct) from inside a host method cannot safely re-enter the engine — and throws it via
    /// JavaScriptException, which propagates intact now that CatchClrExceptions skips it.</summary>
    private void ThrowDom(string name, string message)
    {
        // The engine-scoped form: the process-wide singleton's realm may not be this page's
        // realm (unit tests and nested page engines both build multi-engine processes).
        throw JsErrors.Dom(_engine, name, message);
    }

    // ---- Node type constants (exposed on every element, like browsers do) ----
    public int ELEMENT_NODE => 1;
    public int ATTRIBUTE_NODE => 2;
    public int TEXT_NODE => 3;
    public int CDATA_SECTION_NODE => 4;
    public int COMMENT_NODE => 8;
    public int DOCUMENT_NODE => 9;
    public int DOCUMENT_TYPE_NODE => 10;
    public int DOCUMENT_FRAGMENT_NODE => 11;

    // ---- ownerDocument ----
    /// <summary>The node's REAL owner decides: a node adopted into an implementation-created
    /// document (createDocument's doctype) reads that document's registered facade, not the
    /// page's (DOMImplementation-createDocumentType asserts doc.doctype.ownerDocument === doc).</summary>
    public JsDocument? ownerDocument
    {
        get
        {
            var engine = JsEngine.For(_engine);
            if (engine is null) return null;
            if (Node.DomNode?.Owner is { } owner && !ReferenceEquals(owner, engine.SourceDocument))
                return engine.FacadeFor(owner);
            return engine.DocumentFacade;
        }
    }

    private LayoutNode GetRootNode()
    {
        var n = Node;
        while (n.Parent is not null) n = n.Parent;
        return n;
    }

    // ---- content ----
    public string textContent
    {
        get => DomNode is { } dom ? VisibleTextContent(dom) : GetTextContentRecursive(Node);
        set
        {
            if (DomNode is not null)
            {
                // The DOM replacement (a single text node) is authoritative; re-projection
                // syncs the folded text and drops the LayoutNode children that went away.
                DomNode.TextContent = value;
                ReProjectAfterMutation();
            }
            else
            {
                Node.Children.Clear();
                Node.TextOverride = value;
            }
        }
    }

    /// <summary>HTMLElement.innerText: reads the text as rendered; writing replaces the children
    /// with the text, each line break becoming a &lt;br&gt;. SVG, MathML and non-element nodes do not
    /// have it. null writes "" ([LegacyNullToEmptyString]).</summary>
    public JsValue innerText
    {
        get
        {
            if (!HasInnerText) return JsValue.Undefined;
            if (DomNode is not IElement dom || State is not { } state) return textContent;
            EnsureLayout();
            return RenderedText.Of(dom, state, VisibleDomChildren) ?? textContent;
        }
        set
        {
            if (!HasInnerText) return;
            var lines = (value.IsNull() ? "" : TypeConverter.ToString(value)).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            if (DomNode is not IElement dom || dom.Owner is not { } owner)
            {
                textContent = string.Join("\n", lines);
                return;
            }
            var fragment = owner.CreateDocumentFragment();
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0) fragment.AppendChild(owner.CreateElement("br"));
                if (lines[i].Length > 0) fragment.AppendChild(owner.CreateTextNode(lines[i]));
            }
            dom.TextContent = "";
            dom.AppendChild(fragment);
            ReProjectAfterMutation();
        }
    }

    private bool HasInnerText => !Node.TagName.StartsWith('#') && IsHtmlNamespaced;

    // ---- HTML §2.5.2 HTMLHyperlinkElementUtils (a, area) ----
    // One mechanism, not a second URL parser: every member below is the href content attribute
    // resolved against the document's base URL through the same JsUrl the page-level URL and
    // URLSearchParams objects use. href alone reflects the attribute verbatim; the component
    // setters re-serialise the parsed URL back into href, which is why `search`/`hash` are
    // observable through getAttribute afterwards.

    /// <summary>The REC applies the mixin to the hyperlink elements only.</summary>
    private bool IsHyperlink => Node.TagName is "A" or "AREA";

    private string HyperlinkBaseUrl => JsEngine.For(_engine)?.DocumentBaseUrl ?? "about://lite/";

    /// <summary>The hyperlink's URL: the href attribute resolved against the base URL. Null
    /// when the element is not a hyperlink or the value is not a parseable URL at all.</summary>
    private JsUrl? HyperlinkUrl()
    {
        if (!IsHyperlink) return null;
        try { return new JsUrl(getAttribute("href") ?? string.Empty, HyperlinkBaseUrl); }
        catch { return null; }
    }

    /// <summary>Read one component of the hyperlink's URL, or the empty string when the
    /// element is not a hyperlink or its href does not parse.</summary>
    private string HyperlinkComponent(Func<JsUrl, string> read) =>
        HyperlinkUrl() is { } url ? read(url) : string.Empty;

    /// <summary>Mutate one component and write the whole URL back into href, so the attribute
    /// and every sibling member stay consistent (setting `search` is visible through
    /// getAttribute('href')).</summary>
    private void HyperlinkRewrite(Action<JsUrl> mutate)
    {
        if (HyperlinkUrl() is not { } url) return;
        mutate(url);
        setAttribute("href", url.href);
    }

    /// <summary>href: the attribute verbatim when set (per the REC the getter returns the
    /// serialisation of the URL, so it is absolute), the empty string when absent. An EMPTY
    /// attribute is still "set" — it resolves to the base URL — so presence, not length,
    /// decides. S6-P5: on parse failure the getter returns the RAW attribute value (WPT
    /// url/a-element failure cases assert href === input), not the empty string.
    /// BASE (HTMLBaseElement.href §4.2.3) reflects the same attribute; its role in defining
    /// the document base URL (DocumentState.BaseUrl update) is S4 custody.</summary>
    public string href
    {
        get
        {
            if (Node.TagName == "BASE")
            {
                if (!Node.Attributes.ContainsKey("href")) return string.Empty;
                var rawBase = getAttribute("href") ?? string.Empty;
                try { return new JsUrl(rawBase, HyperlinkBaseUrl).href; }
                catch { return rawBase; }
            }
            if (!IsHyperlink || !Node.Attributes.ContainsKey("href")) return string.Empty;
            var raw = getAttribute("href") ?? string.Empty;
            return HyperlinkUrl() is { } url ? url.href : raw;
        }
        set
        {
            if (Node.TagName == "BASE") { setAttribute("href", value); return; }
            if (IsHyperlink) setAttribute("href", value);
        }
    }

    public string origin => HyperlinkComponent(u => u.origin);

    /// <summary>S6-P5: on parse failure, protocol returns ":" (empty scheme + colon) per
    /// WPT url/a-element failure cases (url.protocol !== ':' → assert_unreached).</summary>
    public string protocol
    {
        get => HyperlinkUrl() is { } url ? url.protocol : ":";
        set => HyperlinkRewrite(u => u.protocol = value);
    }

    public string username
    {
        get => HyperlinkComponent(u => u.username);
        set => HyperlinkRewrite(u => u.username = value);
    }

    public string password
    {
        get => HyperlinkComponent(u => u.password);
        set => HyperlinkRewrite(u => u.password = value);
    }

    public string host
    {
        get => HyperlinkComponent(u => u.host);
        set => HyperlinkRewrite(u => u.host = value);
    }

    public string hostname
    {
        get => HyperlinkComponent(u => u.hostname);
        set => HyperlinkRewrite(u => u.hostname = value);
    }

    public string port
    {
        get => HyperlinkComponent(u => u.port);
        set => HyperlinkRewrite(u => u.port = value);
    }

    public string pathname
    {
        get => HyperlinkComponent(u => u.pathname);
        set => HyperlinkRewrite(u => u.pathname = value);
    }

    public string search
    {
        get => HyperlinkComponent(u => u.search);
        set => HyperlinkRewrite(u => u.search = value);
    }

    public string hash
    {
        get => HyperlinkComponent(u => u.hash);
        set => HyperlinkRewrite(u => u.hash = value);
    }

    /// <summary>textContent over the script-visible children: the engine-injected origin
    /// sheets are not author content, so their CSS text must not leak into an ancestor's
    /// textContent (document.write-02 reads documentElement.textContent).</summary>
    private string VisibleTextContent(INode dom)
    {
        // CharacterData's own textContent is its data — a Comment wrapper reads its own
        // data verbatim (createComment("a -- b").textContent is "a -- b"); it is the
        // DESCENDANT walk below that excludes comment/PI data from ancestors.
        if (dom is ICharacterData data) return data.Data ?? string.Empty;
        return WalkTextContent(dom);
    }

    private string WalkTextContent(INode dom)
    {
        var text = new System.Text.StringBuilder();
        foreach (var child in VisibleDomChildren(dom))
        {
            if (child is IComment or IProcessingInstruction) continue;
            text.Append(child is ICharacterData data ? data.Data ?? string.Empty : WalkTextContent(child));
        }
        return text.ToString();
    }

    private static string GetTextContentRecursive(LayoutNode node)
    {
        // A node's OWN textContent: CharacterData returns its data; an element concatenates the
        // textContent of its descendants — but Comment/PI data does NOT contribute to an ancestor's.
        if (node.TagName is "#text" or "#comment" or "#pi") return node.DisplayText;
        if (node.Children.Count == 0) return node.DisplayText;
        return string.Concat(node.Children
            .Where(c => c.TagName is not ("#comment" or "#pi"))
            .Select(GetTextContentRecursive));
    }

    /// <summary>HTMLScriptElement.text (and the legacy alias other elements rarely use): the
    /// element's text content. HTMLBodyElement.text is the obsolete IDL reflection of the body's
    /// text content attribute (HTML §15.3.2), not the body's text content. Loader scripts built
    /// <summary>HTMLBodyElement.text (obsolete IDL, [TreatNullAs=EmptyString]): null stores
    /// "", undefined stores "undefined". On other elements text is a textContent alias with
    /// plain DOMString conversion (null→"null", undefined→"undefined"). Using JsValue as the
    /// property type lets the setter distinguish JS null from JS undefined — object? would
    /// collapse both to C# null via ToObject().</summary>
    public JsValue text
    {
        get => Node.TagName == "BODY" ? BodyColorAttr("text") : textContent;
        set
        {
            if (Node.TagName == "BODY") { SetBodyColorAttr("text", value.IsNull() ? "" : value.AsString()); return; }
            textContent = value.AsString();
        }
    }

    // ---- HTMLBodyElement obsolete color IDL (HTML §15.3.2): reflect the text/bgcolor/
    // link/vlink/alink content attributes (document-color-02..04 mirror through
    // document.bgColor et al) ----
    private string BodyColorAttr(string name) => Node.Attributes.GetValueOrDefault(name, "");
    private void SetBodyColorAttr(string name, string? value)
    {
        if (Node.TagName != "BODY" && Node.TagName != "FRAMESET") return;
        var old = Node.Attributes.GetValueOrDefault(name);
        Node.Attributes[name] = value ?? "";
        OnAttributeChanged(Node, name, old);
    }

    public string bodyBgColor
    {
        get => BodyColorAttr("bgcolor");
        set => SetBodyColorAttr("bgcolor", value);
    }

    public string bodyLink
    {
        get => BodyColorAttr("link");
        set => SetBodyColorAttr("link", value);
    }

    public string bodyVLink
    {
        get => BodyColorAttr("vlink");
        set => SetBodyColorAttr("vlink", value);
    }

    public string bodyALink
    {
        get => BodyColorAttr("alink");
        set => SetBodyColorAttr("alink", value);
    }

    public string innerHTML
    {
        get
        {
            if (DomNode is not IElement element) return HtmlSerializer.SerializeChildren(Node);
            if (!SubtreeContainsOriginSheet(element)) return element.InnerHtml;
            return CloneWithoutOriginSheets(element).InnerHtml;
        }
        set
        {
            if (DomNode is AngleSharp.Html.Dom.IHtmlTemplateElement templateEl)
            {
                templateEl.InnerHtml = value ?? string.Empty;
                if (State?.ParserContext is { LiveParserScripts: true } tplCtx)
                    foreach (var script in templateEl.Content.QuerySelectorAll("script"))
                        tplCtx.LiveExecutedScripts.Add(script);
                var frag = EnsureTemplateContent();
                frag.Children.Clear();
                if (State is { } tplOwner)
                    foreach (var child in Parser.ProjectChildren(templateEl, tplOwner))
                        frag.AddChild(child);
                return;
            }
            if (DomNode is IElement element)
            {
                element.InnerHtml = value ?? string.Empty;
                // Fragment-inserted <script> elements are non-parser-inserted and must never
                // execute when post-parse Traverse collects scripts (HTML §4.11.1).
                if (State?.ParserContext is { LiveParserScripts: true } ctx)
                    foreach (var script in element.QuerySelectorAll("script"))
                        ctx.LiveExecutedScripts.Add(script);
            }
            Node.Children.Clear();
            Node.TextOverride = string.Empty;
            foreach (var child in DomNode is IElement source && State is { } owner
                ? Parser.ProjectChildren(source, owner)
                : Parser.ParseFragment(value ?? string.Empty, Node.TagName, Node.OwningDocument))
                Node.AddChild(child);
        }
    }

    public string outerHTML
    {
        get
        {
            if (DomNode is not IElement element) return HtmlSerializer.SerializeOuter(Node);
            if (!SubtreeContainsOriginSheet(element)) return element.OuterHtml;
            return CloneWithoutOriginSheets(element).OuterHtml;
        }
        set => ReplaceSelfWithFragment(value ?? string.Empty);
    }

    /// <summary>
    /// Parses <paramref name="html"/> and inserts the resulting nodes relative to this
    /// element. position is one of beforebegin, afterbegin, beforeend, afterend.
    /// </summary>
    public void insertAdjacentHTML(string position, string html)
    {
        if (DomNode is IElement element && State is not null)
        {
            var place = position?.ToLowerInvariant();
            if (place is "afterbegin" or "beforeend")
                InsertMarkup(element, () => element.Insert(place == "afterbegin" ? AdjacentPosition.AfterBegin : AdjacentPosition.BeforeEnd, html ?? string.Empty));
            else if (place is "beforebegin" or "afterend" && element.ParentElement is { } parent)
                InsertMarkup(parent, () => element.Insert(place == "beforebegin" ? AdjacentPosition.BeforeBegin : AdjacentPosition.AfterEnd, html ?? string.Empty));
            return;
        }
        var context = position?.ToLowerInvariant() is "afterbegin" or "beforeend" ? Node : Node.Parent ?? Node;
        var nodes = Parser.ParseFragment(html ?? string.Empty, context.TagName, Node.OwningDocument);
        switch (position?.ToLowerInvariant())
        {
            case "beforebegin":
                InsertNodesBefore(nodes, Node);
                break;
            case "afterbegin":
                for (int i = nodes.Count - 1; i >= 0; i--)
                {
                    nodes[i].Parent = Node;
                    Node.Children.Insert(0, nodes[i]);
                }
                break;
            case "beforeend":
                foreach (var n in nodes) Node.AddChild(n);
                break;
            case "afterend":
                InsertNodesAfter(nodes, Node);
                break;
        }
    }

    /// <summary>Inserts plain text at the given position relative to this element.</summary>
    public void insertAdjacentText(string position, string text)
    {
        var textNode = new LayoutNode(null, "#text", text ?? string.Empty, Node.Style);
        InsertAdjacentNode(position, textNode);
    }

    /// <summary>Inserts an element at the given position relative to this element.</summary>
    public JsElement? insertAdjacentElement(string position, JsElement element)
    {
        if (DomNode is { } dom && element.DomNode is not null)
        {
            switch (position?.ToLowerInvariant())
            {
                case "afterbegin": return insertBefore(element, dom.FirstChild is { } first ? Wrap(first) : null);
                case "beforeend": return appendChild(element);
                case "beforebegin" when dom.Parent is IElement parent: return Wrap(parent)!.insertBefore(element, this);
                case "afterend" when dom.Parent is IElement parent:
                    return Wrap(parent)!.insertBefore(element, dom.NextSibling is { } next ? Wrap(next) : null);
                default: return null;
            }
        }
        element.Node.Parent?.Children.Remove(element.Node);
        element.Node.MarkMoved();
        InsertAdjacentNode(position, element.Node);
        StyleResolver.ApplyTree(element.Node);
        return element;
    }

    private void InsertAdjacentNode(string? position, LayoutNode node)
    {
        switch (position?.ToLowerInvariant())
        {
            case "beforebegin": InsertNodesBefore([node], Node); break;
            case "afterbegin":
                node.Parent = Node;
                Node.Children.Insert(0, node);
                break;
            case "beforeend": Node.AddChild(node); break;
            case "afterend": InsertNodesAfter([node], Node); break;
        }
    }

    /// <summary>Lets the document parse markup into <paramref name="parent"/>, then projects it.</summary>
    private void InsertMarkup(IElement parent, Action insert)
    {
        var known = parent.QuerySelectorAll("script").ToHashSet();
        insert();
        // Such <script> elements never execute (HTML §4.11.1), as for innerHTML.
        if (State?.ParserContext is { LiveParserScripts: true } context)
            foreach (var script in parent.QuerySelectorAll("script"))
                if (!known.Contains(script)) context.LiveExecutedScripts.Add(script);
        Parser.ReProjectChildren(parent, State!);
        JsEngine.For(_engine)?.SyncWindowNamedProperties();
    }

    private void ReplaceSelfWithFragment(string html)
    {
        if (DomNode is IElement { ParentElement: { } parent } element && State is not null)
        {
            InsertMarkup(parent, () => element.OuterHtml = html);
            Node.Parent = null;
            return;
        }
        if (Node.Parent is null) return;
        var nodes = Parser.ParseFragment(html, Node.Parent.TagName, Node.OwningDocument);
        InsertNodesBefore(nodes, Node);
        Node.Parent.Children.Remove(Node);
        Node.Parent = null;
    }

    private static void InsertNodesBefore(List<LayoutNode> nodes, LayoutNode reference)
    {
        var parent = reference.Parent;
        if (parent is null) return;
        var idx = parent.Children.IndexOf(reference);
        if (idx < 0) idx = parent.Children.Count;
        foreach (var n in nodes)
        {
            n.Parent = parent;
            parent.Children.Insert(idx++, n);
        }
    }

    private static void InsertNodesAfter(List<LayoutNode> nodes, LayoutNode reference)
    {
        var parent = reference.Parent;
        if (parent is null) return;
        var idx = parent.Children.IndexOf(reference);
        if (idx < 0) idx = parent.Children.Count - 1;
        idx++;
        foreach (var n in nodes)
        {
            n.Parent = parent;
            parent.Children.Insert(idx++, n);
        }
    }

    // ---- form value / checked ----
    /// <summary>Form-control value. Most controls expose a string; HTMLProgressElement and
    /// HTMLMeterElement expose a numeric value (clamped reflection of the <c>value</c> attribute);
    /// HTMLOutputElement's value is its text content.</summary>
    public object value
    {
        get => Node.TagName switch
        {
            "PROGRESS" => ProgressValue(),
            "METER" => MeterValue(),
            "OUTPUT" => textContent,
            // An option's effective value is its `value` attribute, falling back to its text
            // (HTML §4.10.12) — IDL behavior, deliberately not materialized as an attribute.
            "OPTION" => Node.Attributes.TryGetValue("value", out var optionValue)
                ? optionValue : textContent,
            "SELECT" => SelectValue(),
            _ => FormValue(),
        };
        set
        {
            switch (Node.TagName)
            {
                case "PROGRESS":
                case "METER":
                    Node.Attributes["value"] = ToNumStr(value);
                    break;
                case "OUTPUT":
                    textContent = ToStr(value);
                    break;
                default:
                    FormState.TextInputValues[Node.NodeKey] = SanitizeInputValue(ToStr(value));
                    break;
            }
        }
    }

    private string SelectValue()
    {
        if (FormState.TextInputValues.TryGetValue(Node.NodeKey, out var explicitVal))
            return explicitVal;
        if (DomNode is IElement selectEl)
        {
            var options = selectEl.QuerySelectorAll("option");
            if (options.Length == 0) return "";
            IElement? selected = null;
            foreach (var opt in options)
                if (opt.HasAttribute("selected")) selected = opt;
            if (selected is null && !selectEl.HasAttribute("multiple"))
            {
                foreach (var opt in options)
                    if (!opt.HasAttribute("disabled")) { selected = opt; break; }
            }
            if (selected is not null)
                return selected.GetAttribute("value") ?? selected.TextContent ?? "";
            return "";
        }
        return FormValue();
    }

    private string FormValue()
    {
        Node.Attributes.TryGetValue("value", out var defaultVal);
        return SanitizeInputValue(FormState.GetTextValue(Node.NodeKey, defaultVal));
    }

    private string InputType =>
        Node.TagName == "INPUT" ? (Node.Attributes.GetValueOrDefault("type") ?? "text").Trim().ToLowerInvariant() : "";

    /// <summary>HTMLInputElement.valueAsNumber (HTML §4.10.5.5): the current value as an epoch
    /// millisecond number for the date/time states, a floating-point number for number/range,
    /// and NaN for the states that have no numeric value; setting converts back through the
    /// state's string format and throws InvalidStateError/TypeError for non-numeric states or
    /// non-finite values.</summary>
    public object valueAsNumber
    {
        get
        {
            if (Node.TagName != "INPUT") return double.NaN;
            var raw = value as string ?? "";
            return InputType switch
            {
                "number" or "range" => double.TryParse(raw, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : double.NaN,
                "date" => EpochMs(raw, "yyyy-MM-dd", null),
                "month" => raw.Length == 7 ? EpochMs(raw + "-01", "yyyy-MM-dd", null) : double.NaN,
                "week" => WeekMs(raw),
                "time" => TimeMs(raw),
                "datetime-local" => DateTimeMs(raw),
                _ => double.NaN,
            };
        }
        set
        {
            var type = InputType;
            if (type is not ("number" or "range" or "date" or "month" or "week" or "time" or "datetime-local"))
                throw JsErrors.Dom(_engine, "InvalidStateError", "The input element's type does not support numeric values.");
            var number = value switch
            {
                double d => d,
                int i => i,
                long l => l,
                float f => f,
                _ => double.NaN,
            };
            if (double.IsInfinity(number) || double.IsNaN(number))
                throw JsErrors.Native(_engine, "TypeError", "The value provided is not a finite number.");
            switch (type)
            {
                case "number":
                case "range":
                    this.value = number.ToString("0.################", System.Globalization.CultureInfo.InvariantCulture);
                    break;
                case "date":
                    this.value = DateTimeOffset.FromUnixTimeMilliseconds((long)number).UtcDateTime.ToString("yyyy-MM-dd",
                        System.Globalization.CultureInfo.InvariantCulture);
                    break;
                case "month":
                    this.value = DateTimeOffset.FromUnixTimeMilliseconds((long)number).UtcDateTime.ToString("yyyy-MM",
                        System.Globalization.CultureInfo.InvariantCulture);
                    break;
                case "week":
                {
                    var date = DateTimeOffset.FromUnixTimeMilliseconds((long)number).UtcDateTime;
                    this.value = $"{System.Globalization.ISOWeek.GetYear(date):D4}-W{System.Globalization.ISOWeek.GetWeekOfYear(date):D2}";
                    break;
                }
                case "time":
                {
                    var time = DateTimeOffset.FromUnixTimeMilliseconds((long)number).UtcDateTime.TimeOfDay;
                    this.value = time.Milliseconds != 0
                        ? new DateTime(1970, 1, 1).Add(time).ToString("HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture)
                        : new DateTime(1970, 1, 1).Add(time).ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
                    break;
                }
                case "datetime-local":
                    this.value = DateTimeOffset.FromUnixTimeMilliseconds((long)number).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fff",
                        System.Globalization.CultureInfo.InvariantCulture).TrimEnd('0').TrimEnd('.');
                    break;
            }
        }
    }

    // ---- input-element-specific IDL surface (S5 one-batch custody grant) ----

    /// <summary>HTMLInputElement.valueAsDate (HTML §4.10.5.5): a Date object for the
    /// date/month/week/time/datetime-local states, null for all other states. Setting
    /// converts the Date's epoch milliseconds back through the state's string format;
    /// setting null clears the value. Throws InvalidStateError for non-date states.</summary>
    public object? valueAsDate
    {
        get
        {
            if (Node.TagName != "INPUT") return null;
            var type = InputType;
            if (type is not ("date" or "month" or "week" or "time" or "datetime-local"))
                return null;
            var raw = value as string ?? "";
            if (raw.Length == 0) return null;
            var ms = type switch
            {
                "date" => EpochMs(raw, "yyyy-MM-dd", null),
                "month" => raw.Length == 7 ? EpochMs(raw + "-01", "yyyy-MM-dd", null) : double.NaN,
                "week" => WeekMs(raw),
                "time" => TimeMs(raw),
                "datetime-local" => DateTimeMs(raw),
                _ => double.NaN,
            };
            if (double.IsNaN(ms)) return null;
            // JS Date interop: materialize new Date(ms) in the realm.
            return _engine.Evaluate($"new Date({ms.ToString(System.Globalization.CultureInfo.InvariantCulture)})").ToObject();
        }
        set
        {
            var type = InputType;
            if (Node.TagName != "INPUT" || type is not ("date" or "month" or "week" or "time" or "datetime-local"))
                throw JsErrors.Dom(_engine, "InvalidStateError", "The input element's type does not support Date values.");
            if (value is null)
            {
                this.value = "";
                return;
            }
            // Read the JS Date's epoch milliseconds via getTime().
            double ms;
            if (value is JsValue jv && jv.IsObject())
            {
                var getTime = jv.Get("getTime");
                if (getTime.IsCallable())
                    ms = _engine.Invoke(getTime, jv).AsNumber();
                else if (jv.IsNumber())
                    ms = jv.AsNumber();
                else
                    throw JsErrors.Native(_engine, "TypeError", "The value provided is not a Date.");
            }
            else if (value is double d) ms = d;
            else if (value is int i) ms = i;
            else if (value is long l) ms = l;
            else throw JsErrors.Native(_engine, "TypeError", "The value provided is not a Date.");

            if (double.IsNaN(ms) || double.IsInfinity(ms))
                throw JsErrors.Native(_engine, "TypeError", "The value provided is not a finite Date.");

            var dt = DateTimeOffset.FromUnixTimeMilliseconds((long)ms).UtcDateTime;
            this.value = type switch
            {
                "date" => dt.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                "month" => dt.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture),
                "week" => $"{System.Globalization.ISOWeek.GetYear(dt):D4}-W{System.Globalization.ISOWeek.GetWeekOfYear(dt):D2}",
                "time" => dt.TimeOfDay.Milliseconds != 0
                    ? new DateTime(1970, 1, 1).Add(dt.TimeOfDay).ToString("HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture)
                    : new DateTime(1970, 1, 1).Add(dt.TimeOfDay).ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
                "datetime-local" => dt.ToString("yyyy-MM-ddTHH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture).TrimEnd('0').TrimEnd('.'),
                _ => "",
            };
        }
    }

    /// <summary>HTMLInputElement.stepUp(n)/stepDown(n) (HTML §4.10.5.5): increments or
    /// decrements the value by n× the step, clamped to min/max. Throws InvalidStateError
    /// for states that do not support stepping.</summary>
    public void stepUp(int n = 1) => StepBy(n);
    public void stepDown(int n = 1) => StepBy(-n);

    private void StepBy(int direction)
    {
        var type = InputType;
        if (Node.TagName != "INPUT" || type is not ("number" or "range" or "date" or "month" or "week" or "time" or "datetime-local"))
            throw JsErrors.Dom(_engine, "InvalidStateError", "The input element's type does not support stepping.");

        double scale, defaultStep;
        switch (type)
        {
            case "number": case "range": scale = 1; defaultStep = 1; break;
            case "date": scale = 86400000; defaultStep = 1; break;
            case "month": scale = 1; defaultStep = 1; break;
            case "week": scale = 604800000; defaultStep = 1; break;
            case "time": scale = 1000; defaultStep = 60; break;
            case "datetime-local": scale = 1000; defaultStep = 60; break;
            default: return;
        }

        var stepRaw = Node.Attributes.GetValueOrDefault("step", "");
        double step;
        if (stepRaw.Length == 0) step = defaultStep;
        else if (stepRaw.Equals("any", StringComparison.OrdinalIgnoreCase))
            throw JsErrors.Dom(_engine, "InvalidStateError", "The step attribute is 'any'.");
        else if (!double.TryParse(stepRaw, System.Globalization.NumberStyles.Float,
                 System.Globalization.CultureInfo.InvariantCulture, out step) || step <= 0)
            step = defaultStep;

        var current = valueAsNumber;
        double cur = current is double d ? d : double.NaN;
        if (double.IsNaN(cur)) cur = 0;

        var next = cur + direction * step * scale;

        // Clamp to min/max when they parse.
        var minRaw = Node.Attributes.GetValueOrDefault("min", "");
        var maxRaw = Node.Attributes.GetValueOrDefault("max", "");
        if (minRaw.Length > 0 && double.TryParse(minRaw, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var minVal) && type is "number" or "range")
            next = Math.Max(next, minVal);
        if (maxRaw.Length > 0 && double.TryParse(maxRaw, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var maxVal) && type is "number" or "range")
            next = Math.Min(next, maxVal);

        valueAsNumber = next;
    }

    /// <summary>HTMLInputElement.select() (HTML §4.10.5.6): selects all text in the control.
    /// No-op for states that do not support selection.</summary>
    public void select()
    {
        if (Node.TagName != "INPUT" && Node.TagName != "TEXTAREA") return;
        var type = InputType;
        if (Node.TagName == "INPUT" && type is not ("text" or "search" or "tel" or "url" or "password"))
            return;
        var len = (value as string ?? "").Length;
        FormState.SetSelection(Node.NodeKey, 0, len, "none");
    }

    /// <summary>HTMLInputElement.selectionStart (HTML §4.10.5.6): the start of the current
    /// selection, or null for states that do not support selection.</summary>
    public object? selectionStart
    {
        get => SupportsSelection() ? FormState.GetSelection(Node.NodeKey).Start : null;
        set
        {
            if (!SupportsSelection())
                throw JsErrors.Dom(_engine, "InvalidStateError", "The input element's type does not support selection.");
            var (s, e, dir) = FormState.GetSelection(Node.NodeKey);
            FormState.SetSelection(Node.NodeKey, Convert.ToInt32(value), e, dir);
        }
    }

    /// <summary>HTMLInputElement.selectionEnd: the end of the current selection.</summary>
    public object? selectionEnd
    {
        get => SupportsSelection() ? FormState.GetSelection(Node.NodeKey).End : null;
        set
        {
            if (!SupportsSelection())
                throw JsErrors.Dom(_engine, "InvalidStateError", "The input element's type does not support selection.");
            var (s, e, dir) = FormState.GetSelection(Node.NodeKey);
            FormState.SetSelection(Node.NodeKey, s, Convert.ToInt32(value), dir);
        }
    }

    /// <summary>HTMLInputElement.selectionDirection: "forward"/"backward"/"none".</summary>
    public object? selectionDirection
    {
        get => SupportsSelection() ? FormState.GetSelection(Node.NodeKey).Direction : null;
        set
        {
            if (!SupportsSelection())
                throw JsErrors.Dom(_engine, "InvalidStateError", "The input element's type does not support selection.");
            var (s, e, _) = FormState.GetSelection(Node.NodeKey);
            FormState.SetSelection(Node.NodeKey, s, e, ToStr(value));
        }
    }

    /// <summary>HTMLInputElement.setSelectionRange(start, end, direction).</summary>
    public void setSelectionRange(int start, int end, string direction = "none")
    {
        if (!SupportsSelection())
            throw JsErrors.Dom(_engine, "InvalidStateError", "The input element's type does not support selection.");
        FormState.SetSelection(Node.NodeKey, start, end, direction);
    }

    private bool SupportsSelection()
    {
        if (Node.TagName == "TEXTAREA") return true;
        if (Node.TagName != "INPUT") return false;
        return InputType is "text" or "search" or "tel" or "url" or "password";
    }

    /// <summary>HTMLInputElement.placeholder (HTML §4.10.5.2): reflects the placeholder
    /// content attribute.</summary>
    public string placeholder
    {
        get => Node.Attributes.GetValueOrDefault("placeholder", "");
        set => Node.Attributes["placeholder"] = value;
    }

    /// <summary>HTMLInputElement.list (HTML §4.10.5.3): the datalist element whose id
    /// matches the list content attribute, or null.</summary>
    public JsElement? list
    {
        get
        {
            if (Node.TagName != "INPUT") return null;
            var listId = Node.Attributes.GetValueOrDefault("list", "");
            if (listId.Length == 0) return null;
            var root = ProjectedNode;
            while (root.Parent is not null) root = root.Parent;
            foreach (var n in DescendantsOf(root))
                if (n.TagName == "DATALIST" && n.Attributes.GetValueOrDefault("id", "") == listId)
                    return For(_engine, n);
            return null;
        }
    }

    /// <summary>HTMLInputElement.step (HTML §4.10.5.4): reflects the step content attribute.</summary>
    public string step
    {
        get => Node.Attributes.GetValueOrDefault("step", "");
        set => Node.Attributes["step"] = ToStr(value);
    }

    /// <summary>HTMLInputElement.readOnly / HTMLTextAreaElement.readOnly: reflects the
    /// readonly content attribute. Only applies to INPUT and TEXTAREA per §4.10.5.2 —
    /// on other elements the IDL attribute does not exist, so the setter is a no-op and
    /// the getter returns false.</summary>
    public bool readOnly
    {
        get => (Node.TagName == "INPUT" || Node.TagName == "TEXTAREA") &&
            Node.Attributes.ContainsKey("readonly");
        set
        {
            if (Node.TagName != "INPUT" && Node.TagName != "TEXTAREA") return;
            if (value) Node.Attributes["readonly"] = ""; else Node.Attributes.Remove("readonly");
        }
    }

    /// <summary>HTMLInputElement.multiple: reflects the multiple content attribute.</summary>
    public bool multiple
    {
        get => Node.Attributes.ContainsKey("multiple");
        set { if (value) Node.Attributes["multiple"] = ""; else Node.Attributes.Remove("multiple"); }
    }

    /// <summary>HTMLInputElement.pattern: reflects the pattern content attribute.</summary>
    public string pattern
    {
        get => Node.Attributes.GetValueOrDefault("pattern", "");
        set => Node.Attributes["pattern"] = value;
    }

    /// <summary>HTMLInputElement.required: reflects the required content attribute.</summary>
    public bool required
    {
        get => Node.Attributes.ContainsKey("required");
        set { if (value) Node.Attributes["required"] = ""; else Node.Attributes.Remove("required"); }
    }

    private static IEnumerable<LayoutNode> DescendantsOf(LayoutNode root)
    {
        var stack = new Stack<LayoutNode>();
        for (int i = root.Children.Count - 1; i >= 0; i--) stack.Push(root.Children[i]);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            yield return n;
            for (int i = n.Children.Count - 1; i >= 0; i--) stack.Push(n.Children[i]);
        }
    }

    private static double EpochMs(string value, string format, string? suffix)
    {
        if (!DateTime.TryParseExact(value, format, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal,
                out var date)) return double.NaN;
        return new DateTimeOffset(date).ToUnixTimeMilliseconds();
    }

    private static double WeekMs(string value)
    {
        if (value.Length != 8 || value[4] != '-' || value[5] != 'W' ||
            !int.TryParse(value[..4], out var year) || !int.TryParse(value[6..], out var week) ||
            week < 1 || week > System.Globalization.ISOWeek.GetWeeksInYear(year)) return double.NaN;
        var date = System.Globalization.ISOWeek.ToDateTime(year, week, DayOfWeek.Monday);
        return new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
    }

    private static double TimeMs(string value)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(value,
                @"^([01][0-9]|2[0-3]):[0-5][0-9](:[0-5][0-9](\.\d{1,3})?)?$")) return double.NaN;
        if (!TimeSpan.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out var time)) return double.NaN;
        return (long)time.TotalMilliseconds;
    }

    private static double DateTimeMs(string value)
    {
        var t = value.IndexOf('T');
        if (t <= 0) return double.NaN;
        var date = EpochMs(value[..t], "yyyy-MM-dd", null);
        var time = TimeMs(value[(t + 1)..]);
        return double.IsNaN(date) || double.IsNaN(time) ? double.NaN : date + time;
    }

    /// <summary>HTMLInputElement.maxLength/minLength (HTML §4.10.5.3): the non-negative integer
    /// content attribute, or -1 when absent/malformed/negative; setting a negative value throws
    /// IndexSizeError and a non-numeric value converts to 0.</summary>
    public long maxLength
    {
        get => LengthAttribute("maxlength");
        set => SetLengthAttribute("maxlength", value);
    }

    public long minLength
    {
        get => LengthAttribute("minlength");
        set => SetLengthAttribute("minlength", value);
    }

    private long LengthAttribute(string name) =>
        Node.Attributes.TryGetValue(name, out var raw) && long.TryParse(raw.Trim(), out var value) && value >= 0 ? value : -1;

    private void SetLengthAttribute(string name, object? value)
    {
        var number = value switch
        {
            double d => (long)d,
            int i => i,
            long l => l,
            float f => (long)f,
            string s when long.TryParse(s.Trim(), out var parsed) => parsed,
            _ => 0L,
        };
        if (number < 0) throw JsErrors.Dom(_engine, "IndexSizeError", $"The {name} attribute cannot be negative.");
        Node.Attributes[name] = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The per-type value sanitization algorithm (HTML §4.10.5.5): a control's value
    /// is the raw current value run through the type's rules, so a color input with a malformed
    /// value reads #000000, a number with garbage reads empty, and text strips newlines.</summary>
    private string SanitizeInputValue(string? raw)
    {
        if (Node.TagName != "INPUT") return raw ?? "";
        var value = raw ?? "";
        var type = (Node.Attributes.GetValueOrDefault("type") ?? "text").Trim().ToLowerInvariant();
        switch (type)
        {
            case "text":
            case "search":
            case "tel":
            case "password":
                return value.Replace("\r", "").Replace("\n", "");
            case "url":
                return value.Replace("\r", "").Replace("\n", "").Trim();
            case "email":
            {
                // §4.10.5.1.5 value sanitization: strip newlines, then (non-multiple) strip
                // leading/trailing whitespace. The @ check is a validity concern (typeMismatch),
                // not sanitization — an invalid email still reads back as its raw value.
                var cleaned = value.Replace("\r", "").Replace("\n", "");
                if (Node.Attributes.ContainsKey("multiple")) return cleaned;
                return cleaned.Trim();
            }
            case "number":
            {
                var cleaned = value.Replace("\r", "").Replace("\n", "").Trim();
                return double.TryParse(cleaned, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var number) && !double.IsNaN(number) && !double.IsInfinity(number)
                    ? cleaned : "";
            }
            case "range":
            {
                var cleaned = value.Replace("\r", "").Replace("\n", "").Trim();
                if (!double.TryParse(cleaned, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var number) ||
                    double.IsNaN(number) || double.IsInfinity(number))
                    return "50";
                var min = NumAttr("min", 0);
                var max = NumAttr("max", 100);
                var clamped = Math.Clamp(number, min, max);
                return clamped.ToString("0.################", System.Globalization.CultureInfo.InvariantCulture);
            }
            case "color":
            {
                var cleaned = value.Trim();
                return cleaned.Length == 7 && cleaned[0] == '#' &&
                    cleaned.Skip(1).All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f')
                    ? cleaned : "#000000";
            }
            case "date":
                return IsValidDate(value) ? value : "";
            case "month":
                return IsValidMonth(value) ? value : "";
            case "week":
                return IsValidWeek(value) ? value : "";
            case "time":
                return IsValidTime(value) ? value : "";
            case "datetime-local":
                return IsValidDateTimeLocal(value) ? value : "";
            case "checkbox":
            case "radio":
                return value.Length == 0 ? "on" : value;
            default:
                return value;
        }
    }

    private static bool IsValidDate(string value) => FormValidation.IsValidDateStr(value);

    private static bool IsValidMonth(string value) => FormValidation.IsValidMonthStr(value);

    private static bool IsValidWeek(string value) => FormValidation.IsValidWeekStr(value);

    private static bool IsValidTime(string value) => FormValidation.IsValidTimeStr(value);

    private static bool IsValidDateTimeLocal(string value) => FormValidation.IsValidDateTimeLocalStr(value);

    // ---- progress / meter (HTMLProgressElement, HTMLMeterElement) ----

    private double NumAttr(string name, double fallback) =>
        Node.Attributes.TryGetValue(name, out var s) &&
        double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)
            ? v : fallback;

    private double ProgressMax() { var m = NumAttr("max", 1); return m <= 0 ? 1 : m; }
    private double ProgressValue() => Math.Clamp(NumAttr("value", 0), 0, ProgressMax());
    private double MeterMin() => NumAttr("min", 0);
    private double MeterMax() { var min = MeterMin(); var m = NumAttr("max", 1); return m < min ? min : m; }
    private double MeterValue() => Math.Clamp(NumAttr("value", 0), MeterMin(), MeterMax());

    /// <summary>HTMLProgressElement.max / HTMLMeterElement.max (reflected, defaulting to 1).</summary>
    /// <summary>HTMLMeterElement.max (reflected, defaulting to 1); HTMLInputElement.max is the
    /// verbatim content attribute string for the non-numeric states (date/time/color...).</summary>
    public object max
    {
        get => Node.TagName switch
        {
            "PROGRESS" => ProgressMax(),
            "METER" => MeterMax(),
            _ => Node.Attributes.GetValueOrDefault("max", ""),
        };
        set
        {
            if (Node.TagName is "PROGRESS" or "METER") Node.Attributes["max"] = ToNumStr(value);
            else Node.Attributes["max"] = ToStr(value);
        }
    }

    /// <summary>HTMLMeterElement.min (reflected, defaulting to 0); HTMLInputElement.min is the
    /// verbatim content attribute string for the non-numeric states.</summary>
    public object min
    {
        get => Node.TagName switch
        {
            "METER" => MeterMin(),
            _ => Node.Attributes.GetValueOrDefault("min", ""),
        };
        set
        {
            if (Node.TagName == "METER") Node.Attributes["min"] = ToNumStr(value);
            else Node.Attributes["min"] = ToStr(value);
        }
    }

    /// <summary>HTMLProgressElement.position — value/max for a determinate bar, or -1 when
    /// the element is indeterminate (no <c>value</c> attribute).</summary>
    public double position => Node.Attributes.ContainsKey("value") ? ProgressValue() / ProgressMax() : -1;

    /// <summary>HTMLMeterElement.low (reflected; clamped to [min,max], defaulting to min).</summary>
    public double low { get { var lo = NumAttr("low", MeterMin()); return Math.Clamp(lo, MeterMin(), MeterMax()); } }

    /// <summary>HTMLMeterElement.high (reflected; clamped to [low,max], defaulting to max).</summary>
    public double high { get { var hi = NumAttr("high", MeterMax()); return Math.Clamp(hi, low, MeterMax()); } }

    /// <summary>HTMLMeterElement.optimum (reflected; clamped to [min,max], default midpoint).</summary>
    public double optimum { get { var min = MeterMin(); var max = MeterMax(); return Math.Clamp(NumAttr("optimum", (min + max) / 2), min, max); } }

    private static string ToStr(object? v)
    {
        if (v is JsValue jv) v = jv.ToObject();
        return v switch
        {
            null => string.Empty,
            string s => s,
            double d => d.ToString(System.Globalization.CultureInfo.InvariantCulture),
            bool b => b ? "true" : "false",
            _ => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
        };
    }

    private static string ToNumStr(object? v)
    {
        if (v is JsValue jv) v = jv.ToObject();
        if (v is double d) return d.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (v is string s && double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var p))
            return p.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return ToStr(v);
    }

    public bool @checked
    {
        get => FormState.IsChecked(Node.NodeKey, Node.Attributes.ContainsKey("checked"));
        set
        {
            FormState.SetChecked(Node.NodeKey, value);
            // Checking a radio unchecks the rest of its group (HTML §4.10.5.1.16).
            if (!value || InputType != "radio") return;
            foreach (var other in OtherRadiosInGroup())
                if (CurrentChecked(other)) FormState.SetChecked(other.NodeKey, false);
        }
    }

    /// <summary>LinkStyle.sheet (CSSOM / HTML §4.2.6): returns the associated CSSStyleSheet
    /// for connected &lt;style&gt; and &lt;link&gt; elements, or null otherwise.</summary>
    public JsStyleSheet? sheet =>
        Node.TagName is "STYLE" or "LINK" &&
        Node.DomNode is AngleSharp.Dom.ILinkStyle linkStyle &&
        linkStyle.Sheet is AngleSharp.Css.Dom.ICssStyleSheet cssSheet
            ? new JsStyleSheet(_engine, cssSheet)
            : null;

    /// <summary>Form controls reflect the disabled attribute; a &lt;style&gt; element's
    /// disabled toggles its style sheet in and out of the cascade (CSSOM), re-collecting the
    /// engine's rule view and recascading the whole document.</summary>
    public bool disabled
    {
        get => Node.TagName == "STYLE"
            ? State?.ParserContext is { } parseState &&
              Parser.IsStyleSheetSuspended(parseState, (Node.DomNode as AngleSharp.Dom.IElement)!)
            : Node.Attributes.ContainsKey("disabled");
        set
        {
            if (Node.TagName == "STYLE")
            {
                if (Node.DomNode is not AngleSharp.Dom.IElement styleElement ||
                    State?.ParserContext is not { } parseState) return;
                if (Parser.IsStyleSheetSuspended(parseState, styleElement) == value) return;
                Parser.SetStyleSheetSuspended(parseState, styleElement, value);
                JsEngine.For(_engine)?.RecascadeAll();
                return;
            }
            if (value) Node.Attributes["disabled"] = ""; else Node.Attributes.Remove("disabled");
        }
    }

    /// <summary>HTMLDetailsElement/HTMLDialogElement.open — reflects the <c>open</c> attribute.
    /// Layout collapses a closed &lt;details&gt;'s non-summary content / a closed &lt;dialog&gt;
    /// entirely on the next reflow.</summary>
    public bool open
    {
        get => Node.Attributes.ContainsKey("open");
        set
        {
            if (value) setAttribute("open", ""); else removeAttribute("open");
        }
    }

    /// <summary>HTMLDialogElement.returnValue (backed by an internal attribute on the node).</summary>
    public string returnValue
    {
        get => Node.Attributes.GetValueOrDefault("_returnValue", string.Empty);
        set => Node.Attributes["_returnValue"] = value;
    }

    /// <summary>HTMLDialogElement.show() — opens the dialog (non-modal).</summary>
    public void show() => Node.Attributes["open"] = "";

    /// <summary>HTMLDialogElement.showModal() — opens the dialog as modal (top-layer/backdrop are
    /// approximated; the open state + layout reveal are the conformance-visible behaviour).</summary>
    public void showModal() => Node.Attributes["open"] = "";

    /// <summary>HTMLDialogElement.close([returnValue]) — closes the dialog and fires a 'close' event.</summary>
    public void close(string? returnValue = null)
    {
        if (returnValue != null) Node.Attributes["_returnValue"] = returnValue;
        if (Node.Attributes.Remove("open")) FireSimpleEvent("close");
    }

    /// <summary>Queues a non-bubbling event of <paramref name="type"/> on this node (macrotask).</summary>
    private void FireSimpleEvent(string type)
    {
        if (JsEngine.For(_engine) is not { } eng) return;
        eng.EnqueueMacrotask(() =>
        {
            var evt = new JsEvent();
            evt.Init(type, false, false);
            evt.target = For(eng.RawEngine, Node);
            EventDispatcher.DispatchEvent(Node, evt, eng);
        });
    }

    public string type
    {
        get => Node.TagName == "OUTPUT"
            ? "output"
            : Node.Attributes.GetValueOrDefault("type", Node.TagName == "INPUT" ? "text" : string.Empty);
        set => Node.Attributes["type"] = value;
    }

    /// <summary>Whether this element counts as HTML-namespace for interface gating: a bound
    /// AngleSharp element carries its real namespace; the layout-only projections (no DomNode —
    /// innerHTML fragment content among them) can only ever be HTML-namespace.</summary>
    private bool IsHtmlNamespaced => DomNode is null || namespaceURI == JsHtmlCollection.HtmlNamespace;

    /// <summary>Reflects the <c>for</c> content attribute. &lt;output&gt; exposes it as a
    /// DOMTokenList (HTMLOutputElement.htmlFor) and &lt;label&gt;/&lt;script&gt; as a string
    /// (HTMLLabelElement.htmlFor, obsolete HTMLScriptElement.htmlFor); the property does not
    /// exist on other elements (dom/lists/DOMTokenList-coverage-for-attributes).
    /// JsValue type so the setter distinguishes JS null ("null") from undefined ("undefined")
    /// per plain DOMString conversion — object? collapses both to C# null.</summary>
    public JsValue htmlFor
    {
        get
        {
            // SCRIPT's htmlFor (obsolete IDL) reflects the for content attribute.
            if (Node.TagName == "SCRIPT") return ReflectString("for");
            if (Node.TagName == "OUTPUT" && IsHtmlNamespaced)
                return JsValue.FromObject(_engine, new JsClassList(Node, "for"));
            if (Node.TagName == "LABEL") return Node.Attributes.GetValueOrDefault("for", string.Empty);
            return JsValue.Undefined;
        }
        set
        {
            // Plain DOMString conversion (SCRIPT/LABEL): null→"null", undefined→"undefined".
            // OUTPUT's DOMTokenList setter accepts a string of space-separated tokens.
            var str = value.IsNull() ? "null" : value.IsUndefined() ? "undefined" : value.AsString();
            Node.Attributes["for"] = str;
        }
    }

    /// <summary>HTMLOutputElement.defaultValue — the value used on form reset (backed by an internal
    /// attribute; defaults to the current text content until explicitly set).</summary>
    public string defaultValue
    {
        get => Node.Attributes.TryGetValue("_defaultValue", out var d) ? d : textContent;
        set => Node.Attributes["_defaultValue"] = value;
    }

    /// <summary>HTMLSelectElement.options / HTMLDataListElement.options — the contained &lt;option&gt;s.</summary>
    public JsElement[] options => getElementsByTagName("option").Snapshot().ToArray();

    /// <summary>HTMLTemplateElement.content — the inert DocumentFragment holding the template's
    /// parsed content (null on non-template elements).</summary>
    private LayoutNode EnsureTemplateContent()
    {
        if (Node.TemplateContent is not null) return Node.TemplateContent;
        var frag = new LayoutNode(null, "#document-fragment", "", null)
        {
            DomNode = (DomNode as AngleSharp.Html.Dom.IHtmlTemplateElement)?.Content
        };
        Node.TemplateContent = frag;
        return frag;
    }

    /// <summary>HTMLTemplateElement.content (the inert fragment), or HTMLMetaElement.content
    /// reflecting the content attribute. testharness.js reads <c>meta.content === "long"</c>
    /// for <c>&lt;meta name=timeout content=long&gt;</c>; a null here held every long WPT page
    /// to the 10 s harness timeout.</summary>
    public object? content
    {
        get => Node.TagName switch
        {
            "TEMPLATE" => For(_engine, EnsureTemplateContent()),
            "META" when IsHtmlNamespaced => ReflectString("content"),
            _ => null,
        };
        set { if (Node.TagName == "META" && IsHtmlNamespaced) SetReflectedString("content", value?.ToString()); }
    }

    // ---- iframe nested browsing context (Phase C) ----
    /// <summary>HTMLIFrameElement.contentWindow — a WindowProxy into the child Page (same-origin).</summary>
    internal void EnsureLiveIframe()
    {
        if (Node.TagName == "IFRAME" && Node.ChildPage is null &&
            JsEngine.For(_engine) is { LiveParserMode: true } liveParent)
            Parser.EnsureLiveIframeLoaded(Node, liveParent);
    }

    public object? contentWindow
    {
        get
        {
            EnsureLiveIframe();
            var childEng = Node.LiveChildEngine ?? Node.ChildPage?.Engine;
            return childEng is not null && JsEngine.For(_engine) is { } eng ? eng.GetWindowProxy(childEng) : null;
        }
    }

    /// <summary>HTMLIFrameElement.contentDocument — the child Page's document, exposed only
    /// same-origin: a sandboxed frame without allow-same-origin (opaque child origin) or a
    /// genuinely cross-origin frame reads null (HTML §6.5.2, §4.8.5).</summary>
    public JsDocument? contentDocument
    {
        get
        {
            EnsureLiveIframe();
            if (Node.LiveChildEngine is { } liveChild && JsEngine.For(_engine) is { } parentEng &&
                parentEng.IsSameOriginAs(liveChild))
                return liveChild.DocumentFacade;
            return Node.ChildPage is { } p && JsEngine.For(_engine) is { } eng && eng.IsSameOriginAs(p.Engine)
                // The facade is cached on the frame element so a script's captured reference
                // stays THE frame document across the open/write/close stream (HTML §8.5.1);
                // frame loads install each new document's facade into the same slot.
                ? Node.CachedFrameDocument ??= p.Engine.DocumentFacade
                : null;
        }
    }

    /// <summary>HTMLImageElement.src / HTMLSourceElement.src — reflects the <c>src</c> attribute.</summary>
    public string src
    {
        get
        {
            if (!Node.Attributes.TryGetValue("src", out var value)) return string.Empty;
            return Uri.TryCreate(Node.OwningDocument?.BaseUrl, UriKind.Absolute, out var basis) &&
                Uri.TryCreate(basis, value, out var absolute) ? absolute.AbsoluteUri : value;
        }
        set => setAttribute("src", value);
    }

    /// <summary>HTMLImageElement.currentSrc — the URL actually chosen for display (after
    /// &lt;picture&gt;/&lt;source&gt; selection), falling back to the <c>src</c> attribute.</summary>
    public string currentSrc
    {
        get
        {
            if (Node.Attributes.TryGetValue("_currentSrc", out var c)) return c;
            if (IsMedia && DomNode is IElement mediaEl &&
                Parser.ResolveMediaCurrentSrc(mediaEl, JsEngine.For(_engine)) is { Length: > 0 } resolved)
            {
                Node.Attributes["_currentSrc"] = resolved;
                return resolved;
            }
            return Node.Attributes.GetValueOrDefault("src", string.Empty);
        }
    }

    public string name
    {
        get => DomNode is IDocumentType doctype ? doctype.Name
            : Node.Attributes.GetValueOrDefault("name", string.Empty);
        set => Node.Attributes["name"] = value;
    }

    /// <summary>DocumentType limbs (DOM): the doctype's public and system identifiers, empty
    /// when absent. The html5lib tree dumps print `<!DOCTYPE name>` vs the quoted-id form
    /// from exactly these three members.</summary>
    public string publicId => (DomNode as IDocumentType)?.PublicIdentifier ?? string.Empty;
    public string systemId => (DomNode as IDocumentType)?.SystemIdentifier ?? string.Empty;

    // ---- HTMLMediaElement (audio/video) — Phase D ----

    private bool IsMedia => Node.TagName is "AUDIO" or "VIDEO";

    /// <summary>Gets the element's media backend, creating + loading it on first use (when
    /// <paramref name="create"/>) — the timeline is decoder-free (<see cref="Media.SimulatedMediaBackend"/>).</summary>
    private Media.IMediaBackend? MediaBackend(bool create)
    {
        if (!IsMedia) return null;
        if (Node.Media is null && create && JsEngine.For(_engine) is { } eng)
        {
            var node = Node;
            var backend = Media.MediaBackends.Create(
                schedule: a => eng.EnqueueMacrotask(a),
                dispatch: evtName => EventDispatcher.DispatchToNode(node, evtName, eng));
            Node.Media = backend;
            eng.TrackMedia(backend);
            backend.Load(currentSrc, MediaDurationHint(), Node.Attributes.ContainsKey("loop"));
        }
        return Node.Media;
    }

    // The simulated backend has no real media, so the duration comes from an optional test hook
    // (data-duration, in seconds) or a small default.
    private double MediaDurationHint() =>
        Node.Attributes.TryGetValue("data-duration", out var d) &&
        double.TryParse(d, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0
            ? v : 4.0;

    private bool GetBoolAttr(string n) => Node.Attributes.ContainsKey(n);
    private void SetBoolAttr(string n, bool value) { if (value) Node.Attributes[n] = ""; else Node.Attributes.Remove(n); }

    /// <summary>HTMLMediaElement.play() — begins playback; returns a resolved Promise.</summary>
    public JsValue play()
    {
        MediaBackend(true)?.Play();
        return _engine.Evaluate("Promise.resolve()");
    }
    public void pause() => MediaBackend(false)?.Pause();
    public void load() { Node.Media?.Dispose(); Node.Media = null; MediaBackend(true); }

    public bool paused => MediaBackend(false)?.Paused ?? true;
    public bool ended => MediaBackend(false)?.Ended ?? false;
    public double duration => MediaBackend(false) is { } b ? b.Duration : double.NaN;
    // HTMLTrackElement.readyState (NONE/LOADING/LOADED/ERROR) shares its name with the media
    // element's readyState; the tag decides which enum answers (S8 patch s8-b1-jsElement-texttracks).
    public int readyState => Node.TagName == "TRACK"
        ? (int)Media.TextTrackSurface.GetReadiness(Node)
        : MediaBackend(false)?.ReadyState ?? 0;
    public int networkState => currentSrc.Length > 0 ? 1 : 0;   // IDLE=1 when a source is selected

    public double currentTime
    {
        get => MediaBackend(false)?.CurrentTime ?? 0.0;
        set { var b = MediaBackend(true); if (b != null) b.CurrentTime = value; }
    }
    public double volume
    {
        get => MediaBackend(false)?.Volume ?? 1.0;
        set { var b = MediaBackend(true); if (b != null) b.Volume = value; }
    }
    public bool muted
    {
        get => MediaBackend(false)?.Muted ?? GetBoolAttr("muted");
        set { var b = MediaBackend(true); if (b != null) b.Muted = value; }
    }

    public bool autoplay { get => GetBoolAttr("autoplay"); set => SetBoolAttr("autoplay", value); }
    /// <summary>HTMLMediaElement.loop is the boolean presence reflection; HTMLMarqueeElement.loop
    /// is the obsolete numeric loop count (a positive integer, else -1). One host member shadows
    /// both prototypes, so the tag decides which IDL shape answers.</summary>
    public object loop
    {
        get => Node.TagName == "MARQUEE" ? marqueeLoop : GetBoolAttr("loop");
        set
        {
            if (Node.TagName == "MARQUEE")
            {
                marqueeLoop = value is bool marqueeBool ? (marqueeBool ? 1L : 0L) : Convert.ToInt64(value);
                return;
            }
            SetBoolAttr("loop", value is bool b ? b : Convert.ToBoolean(value));
        }
    }
    public bool controls { get => GetBoolAttr("controls"); set => SetBoolAttr("controls", value); }
    public string preload { get => Node.Attributes.GetValueOrDefault("preload", ""); set => Node.Attributes["preload"] = value; }
    public string poster { get => Node.Attributes.GetValueOrDefault("poster", ""); set => Node.Attributes["poster"] = value; }

    // readyState constants (HTMLMediaElement)
    public int HAVE_NOTHING => 0;
    public int HAVE_METADATA => 1;
    public int HAVE_CURRENT_DATA => 2;
    public int HAVE_FUTURE_DATA => 3;
    public int HAVE_ENOUGH_DATA => 4;

    // ---- text tracks (HTML 5.0 §4.7.10/§4.7.10.12.5; S8 batch 1, patch s8-b1-jsElement-texttracks) ----
    // The capability lives in Lite/Media/TextTracks (S8 custody); this region is only the
    // element-facing entry points. Track loading (fetching src and parsing WebVTT into cues)
    // is a follow-on patch: it needs the network stack and the track processing model wiring,
    // and syncing <track> children into the parent's list needs a DOM-insertion hook.

    /// <summary>HTMLMediaElement.textTracks — the media element's list of text tracks (§4.7.10).</summary>
    public Media.JsTextTrackList? textTracks
    {
        get
        {
            if (!IsMedia) return null;
            var list = Media.TextTrackSurface.ForMediaElement(Node);
            Media.JsTextTrackList.WireEvents(_engine, list);
            return Media.JsTextTrackList.For(_engine, list);
        }
    }

    /// <summary>HTMLMediaElement.addTextTrack(kind, label = "", language = "") (§4.7.10): the
    /// kind argument must be one of the five TextTrackKind enum values exactly, else TypeError
    /// (WPT HTMLMediaElement/addTextTrack's bogus-arg matrix). The new track starts hidden.</summary>
    public Media.JsTextTrack? addTextTrack(string kind, string label = "", string language = "")
    {
        if (!IsMedia) return null;
        if (!Media.TextTrackSurface.TryParseKindExact(kind, out var parsed))
            throw JsErrors.Native(_engine, "TypeError",
                $"Failed to execute 'addTextTrack' on 'HTMLMediaElement': The provided value '{kind}' is not a valid enum value of type TextTrackKind.");
        var model = new Media.TextTrackModel(parsed, label, language)
        {
            CurrentTime = () => MediaBackend(false)?.CurrentTime ?? 0.0
        };
        var list = Media.TextTrackSurface.ForMediaElement(Node);
        Media.JsTextTrackList.WireEvents(_engine, list);
        list.Add(model);
        return Media.JsTextTrack.For(_engine, model);
    }

    /// <summary>HTMLTrackElement.track — the track element's corresponding text track
    /// (§4.7.10.12.3); the same object answers every read.</summary>
    public Media.JsTextTrack? track => Node.TagName == "TRACK"
        ? Media.JsTextTrack.For(_engine, Media.TextTrackSurface.ForTrackElement(Node))
        : null;

    /// <summary>HTMLTrackElement.kind — reflected limited to only known values (§4.7.9):
    /// missing → "subtitles", an ASCII case-insensitive match wins, anything else → "metadata".</summary>
    public string? kind
    {
        get => Node.TagName == "TRACK"
            ? Media.TextTrackSurface.KindToString(Media.TextTrackSurface.ParseKindReflected(Node.Attributes.GetValueOrDefault("kind")))
            : null;
        set { if (Node.TagName == "TRACK") SetReflectedString("kind", value); }
    }

    /// <summary>HTMLTrackElement.srclang — reflects the srclang content attribute (§4.7.9).</summary>
    public string? srclang
    {
        get => Node.TagName == "TRACK" ? ReflectString("srclang") : null;
        set { if (Node.TagName == "TRACK") SetReflectedString("srclang", value); }
    }

    /// <summary>HTMLTrackElement.label — reflects the label content attribute (§4.7.9).</summary>
    public string? label
    {
        get => Node.TagName == "TRACK" ? ReflectString("label") : null;
        set { if (Node.TagName == "TRACK") SetReflectedString("label", value); }
    }

    /// <summary>HTMLTrackElement.default — reflects the default content attribute (§4.7.9).</summary>
    public bool @default
    {
        get => Node.TagName == "TRACK" && GetBoolAttr("default");
        set { if (Node.TagName == "TRACK") SetBoolAttr("default", value); }
    }

    /// <summary>HTMLMediaElement.canPlayType — "probably" (type + codecs), "maybe", or "".</summary>
    public string canPlayType(string? type)
    {
        if (string.IsNullOrWhiteSpace(type) || !Parser.IsPlayableMediaType(type)) return "";
        return type.Contains("codecs", StringComparison.OrdinalIgnoreCase) ? "probably" : "maybe";
    }

    // ---- form association & constraint validation ----

    /// <summary>The containing &lt;form&gt;, or null.</summary>
    public JsElement? form
    {
        get
        {
            for (var p = Node.Parent; p != null; p = p.Parent)
                if (p.TagName == "FORM") return JsElement.For(_engine, p);
            return null;
        }
    }

    /// <summary>contentEditable (HTML §7.5.1): "true"/"false" reflect the attribute; "inherit"
    /// is the default. isContentEditable resolves the inherited state up the tree.</summary>
    public string contentEditable
    {
        get
        {
            var raw = Node.Attributes.GetValueOrDefault("contenteditable");
            return raw switch
            {
                "true" => "true",
                "false" => "false",
                "plaintext-only" => "plaintext-only",
                _ => "inherit",
            };
        }
        set
        {
            var v = value switch
            {
                "true" => "true",
                "false" => "false",
                "plaintext-only" => "plaintext-only",
                _ => "inherit",
            };
            if (v == "inherit") Node.Attributes.Remove("contenteditable");
            else Node.Attributes["contenteditable"] = v;
        }
    }

    public bool isContentEditable
    {
        get
        {
            // designMode="on" makes the entire document editable unless an ancestor
            // explicitly sets contenteditable="false" (HTML §7.5.3, WPT
            // contenteditable-false-in-design-mode.html).
            var doc = JsEngine.For(_engine)?.DocumentFacade;
            bool designMode = doc?.IsDesignMode ?? false;

            for (var node = (LayoutNode?)Node; node != null; node = node.Parent)
            {
                var raw = node.Attributes.GetValueOrDefault("contenteditable");
                if (raw == "true" || raw == "plaintext-only") return true;
                if (raw == "false") return false;
            }
            return designMode;
        }
    }

    /// <summary>spellcheck (HTML §7.5.2): enumerated attribute with keywords "true"/"false",
    /// ASCII case-insensitive. The IDL getter returns the resolved checking-enabled state:
    /// the element's own attribute value if valid, else the nearest ancestor's, else the
    /// default (true). Non-ASCII lookalikes (e.g. "falſe" with U+017F) are invalid and
    /// fall through to the ancestor chain (WPT spellcheck-enumerated-ascii-case-insensitive).
    /// The setter reflects "true"/"false" to the content attribute.</summary>
    public bool spellcheck
    {
        get
        {
            for (var node = (LayoutNode?)Node; node != null; node = node.Parent)
            {
                if (!node.Attributes.TryGetValue("spellcheck", out var raw)) continue;
                if (raw.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
                if (raw.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
                // Invalid value (including non-ASCII lookalikes): fall through to ancestor.
            }
            return true; // default: spellcheck enabled
        }
        set => Node.Attributes["spellcheck"] = value ? "true" : "false";
    }

    // ---- obsolete-element reflection (HTML §15.3.1, the elements-obsolete matrix) ----
    // The reflected IDL attributes of the marquee/frameset/frame/dir/font elements: enum
    // attributes read their keyword or the declared default, unsigned longs parse a
    // non-negative integer with the fallback default, booleans reflect presence.

    /// <summary>Reflects an enumerated content attribute: a value outside the keyword set
    /// reads as the default (HTML §15.3.1 marquee behavior/direction).</summary>
    private string ReflectEnum(string attribute, string[] keywords, string defaultVal)
    {
        var raw = Node.Attributes.GetValueOrDefault(attribute, defaultVal);
        foreach (var k in keywords) if (raw == k) return raw;
        return defaultVal;
    }

    /// <summary>Reflects an unsigned long content attribute with a fallback default: a value
    /// that fails the non-negative-integer parse (or is absent) reads the default.</summary>
    private long ReflectULong(string attribute, long defaultVal)
    {
        var raw = Node.Attributes.GetValueOrDefault(attribute);
        if (raw is null) return defaultVal;
        return long.TryParse(raw.Trim(), out var v) && v >= 0 ? v : defaultVal;
    }

    /// <summary>Reflects a boolean content attribute (presence = true; set stores an empty
    /// value, unset removes).</summary>
    private bool ReflectBoolean(string attribute)
    {
        if (!Node.Attributes.TryGetValue(attribute, out var v)) return false;
        return v != "false";
    }

    private void SetReflectedBoolean(string attribute, bool value)
    {
        if (value) Node.Attributes[attribute] = "";
        else Node.Attributes.Remove(attribute);
    }

    private string ReflectString(string attribute) => Node.Attributes.GetValueOrDefault(attribute, "");

    private void SetReflectedString(string attribute, string? value) =>
        Node.Attributes[attribute] = value ?? "";

    public string marqueeBehavior
    {
        get => Node.TagName == "MARQUEE" ? ReflectEnum("behavior", ["scroll", "slide", "alternate"], "scroll") : "";
        set { if (Node.TagName == "MARQUEE") SetReflectedString("behavior", value); }
    }

    public string marqueeBgColor
    {
        get => Node.TagName == "MARQUEE" ? ReflectString("bgcolor") : "";
        set { if (Node.TagName == "MARQUEE") SetReflectedString("bgcolor", value); }
    }

    public string marqueeDirection
    {
        get => Node.TagName == "MARQUEE" ? ReflectEnum("direction", ["up", "right", "down", "left"], "left") : "";
        set { if (Node.TagName == "MARQUEE") SetReflectedString("direction", value); }
    }

    public string marqueeHeight
    {
        get => Node.TagName == "MARQUEE" ? ReflectString("height") : "";
        set { if (Node.TagName == "MARQUEE") SetReflectedString("height", value); }
    }

    public long marqueeHspace
    {
        get => Node.TagName == "MARQUEE" ? ReflectULong("hspace", 0) : 0;
        set { if (Node.TagName == "MARQUEE") SetReflectedString("hspace", value.ToString()); }
    }

    /// <summary>marquee.loop: a positive integer reads back; an absent, malformed, zero or
    /// negative value reads -1 (HTML §15.3.1's loop processing rules).</summary>
    public long marqueeLoop
    {
        get
        {
            if (Node.TagName != "MARQUEE") return -1;
            var raw = Node.Attributes.GetValueOrDefault("loop");
            return raw is not null && long.TryParse(raw.Trim(), out var v) && v >= 1 ? v : -1;
        }
        set { if (Node.TagName == "MARQUEE") SetReflectedString("loop", value.ToString()); }
    }

    public long marqueeScrollAmount
    {
        get => Node.TagName == "MARQUEE" ? ReflectULong("scrollamount", 6) : 6;
        set { if (Node.TagName == "MARQUEE") SetReflectedString("scrollamount", value.ToString()); }
    }

    public long marqueeScrollDelay
    {
        get => Node.TagName == "MARQUEE" ? ReflectULong("scrolldelay", 85) : 85;
        set { if (Node.TagName == "MARQUEE") SetReflectedString("scrolldelay", value.ToString()); }
    }

    public bool marqueeTrueSpeed
    {
        get => Node.TagName == "MARQUEE" && ReflectBoolean("truespeed");
        set { if (Node.TagName == "MARQUEE") SetReflectedBoolean("truespeed", value); }
    }

    public long marqueeVspace
    {
        get => Node.TagName == "MARQUEE" ? ReflectULong("vspace", 0) : 0;
        set { if (Node.TagName == "MARQUEE") SetReflectedString("vspace", value.ToString()); }
    }

    public string marqueeWidth
    {
        get => Node.TagName == "MARQUEE" ? ReflectString("width") : "";
        set { if (Node.TagName == "MARQUEE") SetReflectedString("width", value); }
    }

    public string framesetCols
    {
        get => Node.TagName == "FRAMESET" ? ReflectString("cols") : "";
        set { if (Node.TagName == "FRAMESET") SetReflectedString("cols", value); }
    }

    public string framesetRows
    {
        get => Node.TagName == "FRAMESET" ? ReflectString("rows") : "";
        set { if (Node.TagName == "FRAMESET") SetReflectedString("rows", value); }
    }

    /// <summary>The node with its projected relatives current, for APIs that walk the
    /// projection instead of the DOM (see <see cref="JsEngine.EnsureLiveProjection"/>).</summary>
    private LayoutNode ProjectedNode
    {
        get
        {
            JsEngine.For(_engine)?.EnsureLiveProjection();
            return Node;
        }
    }

    // ---- HTMLTableElement / HTMLTableSectionElement / HTMLTableRowElement (HTML §4.9) ----
    public JsElement[] tableRows
    {
        get
        {
            if (Node.TagName != "TABLE") return [];
            var children = ProjectedNode.Children;
            var result = new List<JsElement>();
            foreach (var child in children)
                if (child.TagName == "THEAD")
                    foreach (var r in child.Children)
                        if (r.TagName == "TR") result.Add(For(_engine, r));
            foreach (var child in children)
            {
                if (child.TagName == "TR") result.Add(For(_engine, child));
                else if (child.TagName == "TBODY")
                    foreach (var r in child.Children)
                        if (r.TagName == "TR") result.Add(For(_engine, r));
            }
            foreach (var child in children)
                if (child.TagName == "TFOOT")
                    foreach (var r in child.Children)
                        if (r.TagName == "TR") result.Add(For(_engine, r));
            return result.ToArray();
        }
    }

    public JsElement[] tableBodies => Node.TagName == "TABLE"
        ? ProjectedNode.Children.Where(c => c.TagName == "TBODY").Select(c => For(_engine, c)).ToArray()
        : [];

    public JsElement? tableHead => Node.TagName == "TABLE" && ProjectedNode.Children.FirstOrDefault(c => c.TagName == "THEAD") is { } th
        ? For(_engine, th) : null;

    public JsElement? tableFoot => Node.TagName == "TABLE" && ProjectedNode.Children.FirstOrDefault(c => c.TagName == "TFOOT") is { } tf
        ? For(_engine, tf) : null;

    public JsElement? tableCaption => Node.TagName == "TABLE" && ProjectedNode.Children.FirstOrDefault(c => c.TagName == "CAPTION") is { } cap
        ? For(_engine, cap) : null;

    public JsElement[] tableSectionRows => Node.TagName is "TBODY" or "THEAD" or "TFOOT"
        ? ProjectedNode.Children.Where(c => c.TagName == "TR").Select(c => For(_engine, c)).ToArray()
        : [];

    public JsElement[] tableRowCells => Node.TagName == "TR"
        ? ProjectedNode.Children.Where(c => c.TagName is "TD" or "TH").Select(c => For(_engine, c)).ToArray()
        : [];

    public string frameName
    {
        get => Node.TagName == "FRAME" ? ReflectString("name") : "";
        set { if (Node.TagName == "FRAME") SetReflectedString("name", value); }
    }

    public string frameScrolling
    {
        get => Node.TagName == "FRAME" ? ReflectString("scrolling") : "";
        set { if (Node.TagName == "FRAME") SetReflectedString("scrolling", value); }
    }

    public string frameSrc
    {
        get => Node.TagName == "FRAME" ? ReflectString("src") : "";
        set { if (Node.TagName == "FRAME") SetReflectedString("src", value); }
    }

    public string frameBorder
    {
        get => Node.TagName == "FRAME" ? ReflectString("frameborder") : "";
        set { if (Node.TagName == "FRAME") SetReflectedString("frameborder", value); }
    }

    public string frameLongDesc
    {
        get => Node.TagName == "FRAME" ? ReflectString("longdesc") : "";
        set { if (Node.TagName == "FRAME") SetReflectedString("longdesc", value); }
    }

    public bool frameNoResize
    {
        get => Node.TagName == "FRAME" && ReflectBoolean("noresize");
        set { if (Node.TagName == "FRAME") SetReflectedBoolean("noresize", value); }
    }

    public string frameMarginHeight
    {
        get => Node.TagName == "FRAME" ? ReflectString("marginheight") : "";
        set { if (Node.TagName == "FRAME") SetReflectedString("marginheight", value ?? ""); }
    }

    public string frameMarginWidth
    {
        get => Node.TagName == "FRAME" ? ReflectString("marginwidth") : "";
        set { if (Node.TagName == "FRAME") SetReflectedString("marginwidth", value ?? ""); }
    }

    public bool dirCompact
    {
        get => Node.TagName == "DIR" && ReflectBoolean("compact");
        set { if (Node.TagName == "DIR") SetReflectedBoolean("compact", value); }
    }

    public string fontColor
    {
        get => Node.TagName == "FONT" ? ReflectString("color") : "";
        set { if (Node.TagName == "FONT") SetReflectedString("color", value ?? ""); }
    }

    public string fontFace
    {
        get => Node.TagName == "FONT" ? ReflectString("face") : "";
        set { if (Node.TagName == "FONT") SetReflectedString("face", value); }
    }

    public string fontSize
    {
        get => Node.TagName == "FONT" ? ReflectString("size") : "";
        set { if (Node.TagName == "FONT") SetReflectedString("size", value); }
    }

    public bool willValidate => FormValidation.IsCandidate(ProjectedNode);
    public ValidityState validity => FormValidation.GetValidity(ProjectedNode);

    /// <summary>checkValidity() (HTML §4.10.21.3): returns true when the control is valid;
    /// fires a cancelable invalid event at the control when it is not. For a form element,
    /// checks all submittable controls and fires invalid at each invalid one.</summary>
    public bool checkValidity()
    {
        if (Node.TagName == "FORM") return FormCheckValidity(fireInvalid: true);
        if (!willValidate) return true;
        var v = validity;
        if (v.valid) return true;
        FireInvalidEvent();
        return false;
    }

    /// <summary>reportValidity() (HTML §4.10.21.3): like checkValidity() plus UI report
    /// (the UI half is a no-op in a headless engine).</summary>
    public bool reportValidity() => checkValidity();

    private bool FormCheckValidity(bool fireInvalid)
    {
        bool allValid = true;
        foreach (var ctrl in FormDescendants(ProjectedNode))
        {
            if (ctrl.TagName is not ("INPUT" or "SELECT" or "TEXTAREA" or "BUTTON")) continue;
            if (!FormValidation.IsCandidate(ctrl)) continue;
            var v = FormValidation.GetValidity(ctrl);
            if (v.valid) continue;
            allValid = false;
            if (fireInvalid && JsEngine.For(_engine) is { } eng)
            {
                var evt = new JsEvent();
                evt.Init("invalid", false, true);
                evt.target = For(_engine, ctrl);
                EventDispatcher.DispatchEvent(ctrl, evt, eng);
            }
        }
        return allValid;
    }

    private void FireInvalidEvent()
    {
        if (JsEngine.For(_engine) is not { } eng) return;
        var evt = new JsEvent();
        evt.Init("invalid", false, true); // invalid does not bubble, but is cancelable
        evt.target = For(_engine, Node);
        EventDispatcher.DispatchEvent(Node, evt, eng);
    }

    private static IEnumerable<LayoutNode> FormDescendants(LayoutNode root)
    {
        var stack = new Stack<LayoutNode>();
        for (int i = root.Children.Count - 1; i >= 0; i--) stack.Push(root.Children[i]);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            yield return n;
            for (int i = n.Children.Count - 1; i >= 0; i--) stack.Push(n.Children[i]);
        }
    }

    /// <summary>The control's validation message (custom message or a built-in one; empty if valid).</summary>
    public string validationMessage => FormValidation.GetValidationMessage(Node);

    /// <summary>Sets a custom validity message; a non-empty message makes the control invalid.</summary>
    public void setCustomValidity(string message)
    {
        if (string.IsNullOrEmpty(message)) Node.Attributes.Remove("_customValidity");
        else Node.Attributes["_customValidity"] = message;
    }

    /// <summary>HTMLInputElement.files — the chosen files for an &lt;input type=file&gt;
    /// (null on any other element, per the spec).</summary>
    public JsFileList? files =>
        Node.TagName == "INPUT" && Node.Attributes.GetValueOrDefault("type", "text").ToLowerInvariant() == "file"
            ? new JsFileList(FormState.GetFiles(Node.NodeKey))
            : null;

    /// <summary>HTMLFormElement.submit() — submits WITHOUT firing a submit event (per spec).
    /// No-op on non-form elements.</summary>
    public void submit()
    {
        if (Node.TagName != "FORM") return;
        if (JsEngine.For(_engine) is { } engine)
            FormSubmitter.Submit(Node, engine, fireSubmitEvent: false, submitter: null, engine.RequestNavigation);
    }

    /// <summary>HTMLFormElement.requestSubmit() — fires a cancelable submit event first, then
    /// submits only if it wasn't prevented.</summary>
    public void requestSubmit(JsElement? submitter = null)
    {
        if (Node.TagName != "FORM" || JsEngine.For(_engine) is not { } engine) return;
        FormSubmitter.Submit(Node, engine, fireSubmitEvent: true, submitter?.Node, engine.RequestNavigation);
    }

    /// <summary>Resets the form's controls to their defaults (HTMLFormElement.reset).</summary>
    public void reset()
    {
        if (Node.TagName == "FORM") FormSubmitter.Reset(Node);
    }

    // ---- style ----
    /// <summary>CSSOM §6.6: 'style' forwards an assignment to its cssText ([PutForwards=cssText]).</summary>
    public object style
    {
        get => _style ??= new JsStyle(Node);
        set => ((JsStyle)style).cssText = value?.ToString() ?? "";
    }
    public string className
    {
        get => Node.Attributes.GetValueOrDefault("class", string.Empty);
        set
        {
            var old = Node.Attributes.GetValueOrDefault("class");
            Node.Attributes["class"] = value;
            // The shared attribute path: lost-rule fallbacks, dependents (descendant and sibling
            // combinators — background-root-101's head.after + body) and the MutationRecord.
            OnAttributeChanged(Node, "class", old);
        }
    }

    /// <summary>HTMLElement.lang reflects the 'lang' attribute (HTML 5.1 §2.6.4; CSS 2.1
    /// §5.8.1 attribute selectors and §5.11.4 :lang() read the live value). Without the IDL
    /// property `root.lang = "en-after"` created a JS expando and never touched the DOM, so
    /// html[lang] rules kept matching the old value (background-root-103).</summary>
    public string lang
    {
        get => Node.Attributes.GetValueOrDefault("lang", string.Empty);
        set
        {
            var old = Node.Attributes.GetValueOrDefault("lang");
            Node.Attributes["lang"] = value;
            OnAttributeChanged(Node, "lang", old);
        }
    }

    /// <summary>HTMLElement.hidden — boolean reflector of the 'hidden' content attribute
    /// (HTML 5.0 §7.1). Present (any value, including empty) → true; absent → false.
    /// PR-S5-12: the IDL reflector was entirely absent; hidden-1c and hidden-idl failed
    /// because `el.hidden = true` created a JS expando instead of setting the attribute.
    /// The UA stylesheet's [hidden] → display:none mapping is S1 custody (landed batch 13).</summary>
    public bool hidden
    {
        get => GetBoolAttr("hidden");
        set
        {
            var old = Node.Attributes.ContainsKey("hidden");
            SetBoolAttr("hidden", value);
            if (old != value) OnAttributeChanged(Node, "hidden", old ? "" : null);
        }
    }

    // ---- attributes ----

    /// <summary>DOM §4.6 attribute-name case rules: for an HTML-namespace element in an HTML
    /// document the qualified name is stored and matched ASCII-lowercased (setAttribute("Abc")
    /// stores "abc"; SVG attributes in the same document stay case-sensitive); every other
    /// document keeps names verbatim. case.js drives the matrix.</summary>
    internal static string AsciiLower(string input)
    {
        var chars = input.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
            if (chars[i] is >= 'A' and <= 'Z') chars[i] = (char)(chars[i] + 32);
        return new string(chars);
    }

    private bool FoldsAttributeNames =>
        (Node.DomNode as IElement)?.NamespaceUri == "http://www.w3.org/1999/xhtml" &&
        State is { } state && string.Equals(state.MediaType, "text/html", StringComparison.OrdinalIgnoreCase);

    private string FoldAttributeName(string name) => FoldsAttributeNames ? AsciiLower(name) : name;

    public string? getAttribute(string name)
    {
        name = FoldAttributeName(name);
        return DomNode is IElement element ? element.GetAttribute(name) :
            Node.Attributes.TryGetValue(name, out var v) ? v : null;
    }

    public void setAttribute(string name, string val)
    {
        name = FoldAttributeName(name);
        var old = Node.Attributes.TryGetValue(name, out var o) ? o : null;
        if (DomNode is IElement element) element.SetAttribute(name, val);
        Node.Attributes[name] = val;
        OnAttributeChanged(Node, name, old);
    }

    public void removeAttribute(string name)
    {
        name = FoldAttributeName(name);
        var old = Node.Attributes.TryGetValue(name, out var o) ? o : null;
        if (DomNode is IElement element) element.RemoveAttribute(name);
        if (!Node.Attributes.Remove(name)) return;
        OnAttributeChanged(Node, name, old);
    }

    /// <summary>DOM §4.9 getAttributeNS: exact (namespace, localName) match without HTML
    /// ASCII-lowercasing; empty string namespace normalizes to null.</summary>
    public string? getAttributeNS(string? ns, string localName)
    {
        if (string.IsNullOrEmpty(ns)) ns = null;
        if (DomNode is IElement element)
        {
            foreach (var attr in element.Attributes)
            {
                var attrNs = string.IsNullOrEmpty(attr.NamespaceUri) ? null : attr.NamespaceUri;
                if (attrNs == ns && attr.LocalName == localName) return attr.Value;
            }
            return null;
        }
        return ns is null && Node.Attributes.TryGetValue(localName, out var v) ? v : null;
    }

    public bool hasAttributeNS(string? ns, string localName) => getAttributeNS(ns, localName) is not null;

    public void setAttributeNS(string? ns, string qualifiedName, string val)
    {
        if (string.IsNullOrEmpty(ns)) ns = null;
        if (JsEngine.For(_engine) is { } eng)
            eng.DocumentFacade.ValidateNamespaceQualifiedName(ns, qualifiedName);
        if (DomNode is IElement element)
        {
            // The fork's NS SetAttribute stores the attribute with the caller's exact
            // casing — no HTML lowercasing (DOM §4.9 setAttributeNS). Do NOT mirror into
            // Node.Attributes here: DomAttributeDictionary's setter calls the non-NS
            // element.SetAttribute(name, value), which HTML-lowercases the name and would
            // overwrite the correctly-cased NS attribute (case.js getAttributeNS Abc/ABC).
            element.SetAttribute(ns, qualifiedName, val);
            return;
        }
        if (ns is null) Node.Attributes[qualifiedName] = val;
    }

    public void removeAttributeNS(string? ns, string localName)
    {
        if (string.IsNullOrEmpty(ns)) ns = null;
        if (DomNode is IElement element)
        {
            // Same reasoning as setAttributeNS: the fork's NS RemoveAttribute is
            // authoritative; mirroring into Node.Attributes would route through the
            // non-NS RemoveAttribute (HTML-lowercasing) and remove the wrong attribute.
            element.RemoveAttribute(ns, localName);
            return;
        }
        if (ns is null) Node.Attributes.Remove(localName);
    }

    /// <summary>Shared attribute-change side effects: re-cascade for selector-affecting attributes
    /// and queue a MutationRecord. Used by setAttribute/removeAttribute and Attr.value.</summary>
    internal static void OnAttributeChanged(LayoutNode node, string name, string? oldValue)
    {
        if (node.DomNode is IElement element && !name.StartsWith('_'))
        {
            if (node.Attributes.TryGetValue(name, out var value)) element.SetAttribute(name, value);
            else element.RemoveAttribute(name);
        }
        if (IsPresentationalHintAttribute(name)) Parser.RefreshPresentationalHints(node);
        // The attribute is the element's inline style (CSSOM §6.6.1).
        if (name == "style") StyleResolver.InlineStyleChanged(node, oldValue);
        RecascadeForAttribute(node, name, oldValue);
        // CSS 2.1 §12.2: attr() reads the attribute's current value, so a generated box whose
        // 'content' uses attr() must re-evaluate its text after the change
        // (before-after-dynamic-attr-001).
        if (!name.StartsWith('_')) Parser.RefreshGeneratedAttributeContent(node, name);
        if ((node.OwningDocument?.Engine ?? JsEngine.Instance) is { } eng)
        {
            MutationObserverRegistry.NotifyAttribute(eng.RawEngine, node, name, oldValue);
            if (node.TagName == "DETAILS" && name == "open" &&
                (oldValue is not null) != node.Attributes.ContainsKey("open"))
                QueueDetailsToggle(node, eng);
            if (node.TagName == "IFRAME" && name is "src" or "srcdoc")
                For(eng.RawEngine, node).LoadInsertedIframe();
        }
    }

    /// <summary><c>element.style</c> wrote the style attribute (CSSOM §6.6.1 "update style
    /// attribute for"): the side effects of <see cref="OnAttributeChanged"/> that such a frequent
    /// write needs.</summary>
    internal static void OnInlineStyleWritten(LayoutNode node, string? oldValue)
    {
        StyleResolver.InlineStyleChanged(node, oldValue);
        if (node.OwningDocument?.StyleAttributeIsSelected == true) RecascadeForAttribute(node, "style", oldValue);
        if ((node.OwningDocument?.Engine ?? JsEngine.Instance) is { } eng)
            MutationObserverRegistry.NotifyAttribute(eng.RawEngine, node, "style", oldValue);
    }

    private static void RecascadeForAttribute(LayoutNode node, string name, string? oldValue)
    {
        node.OwningDocument?.SiblingStyles?.AttributeChanged(node.DomNode);
        // CSS 2.1 §5.8.1: attribute selectors are matched against the CURRENT attribute
        // values, so a changed attribute that a selector reads must re-run the cascade — not
        // only class/id/data-* (html[lang="en-after"] > body must restyle the body when the
        // root's lang changes: background-root-103). :lang() reads the attribute too (§5.11.4).
        if (name is "class" or "id" || name.StartsWith("data-") || AttributeIsReadBySelectors(node, name))
        {
            // Rules that matched the OLD attribute value but not the new one lose their
            // winners entirely; collect their properties so the recascade stamps the
            // initial/inherited fallbacks instead of leaving the parse-time cascade exposed
            // (table-anonymous-objects-053's cell stayed display:table-cell after its id
            // went away).
            var lost = new List<string>();
            using var rest = Interaction.PseudoClassState.Rest();
            if (!string.IsNullOrEmpty(oldValue))
            {
                // The new value is already in place; recreate the OLD value just long enough
                // to collect the rules that matched it, then restore the current state.
                var hadNew = node.Attributes.TryGetValue(name, out var current);
                node.Attributes[name] = oldValue!;
                foreach (var rule in node.OwningDocument?.StyleRules ?? Parser.CssRules)
                {
                    bool ok;
                    try { ok = SelectorEngine.Matches(node, rule.Selector); }
                    catch { continue; }
                    if (ok) lost.AddRange(rule.Properties.Keys);
                }
                if (hadNew) node.Attributes[name] = current!;
                else node.Attributes.Remove(name);
            }
            StyleResolver.ApplyAndPropagate(node, lost.Distinct().ToList());
            RecascadeDependents(node, name, oldValue);
        }
    }

    /// <summary>The attributes the presentational-hint pass reads: changing one re-runs the
    /// pass so the new value repaints (body bgcolor yellow → green).</summary>
    private static bool IsPresentationalHintAttribute(string name) => name is
        "bgcolor" or "text" or "link" or "vlink" or "alink" or "align" or "valign" or
        "width" or "height" or "border" or "cellpadding" or "cellspacing" or "nowrap" or
        "color" or "face" or "size" or "hspace" or "vspace" or "background" or "bgproperties";

    /// <summary>The attributes a selector can read: an attribute selector (<c>[lang]</c>,
    /// <c>[*|lang]</c>) or the <c>:lang()</c> pseudo-class. Scanned case-insensitively because
    /// HTML attribute names and selector keywords are case-insensitive (CSS 2.1 §4.1.1).</summary>
    private static bool AttributeIsReadBySelectors(LayoutNode node, string name) =>
        (node.OwningDocument?.StyleRules ?? Parser.CssRules)
            .Any(rule => SelectorReadsAttribute(rule.Selector, name));

    internal static bool SelectorReadsAttribute(string selector, string name) =>
        selector.Contains("[" + name, StringComparison.OrdinalIgnoreCase) ||
        selector.Contains("|" + name, StringComparison.OrdinalIgnoreCase) ||
        (name.Equals("lang", StringComparison.OrdinalIgnoreCase) &&
         selector.Contains(":lang(", StringComparison.OrdinalIgnoreCase));

    /// <summary>A class/id change can change what matches the element's DESCENDANTS and its
    /// FOLLOWING SIBLINGS (descendant, child and sibling combinators): background-root-101's
    /// <c>head.after + body</c> must repaint the canvas green once the head's class changes.
    /// Only rules whose selector mentions the old or new token can change, so each candidate
    /// is re-cascaded only when such a rule matches it before or after the change — and the
    /// rules it lost hand their properties to the fallback stamping, as on the element itself.</summary>
    private static void RecascadeDependents(LayoutNode node, string name, string? oldValue)
    {
        node.Attributes.TryGetValue(name, out var newValue);
        var tokens = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in new[] { oldValue, newValue })
        {
            if (string.IsNullOrEmpty(value)) continue;
            if (name == "class")
                foreach (var cls in value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) tokens.Add("." + cls);
            else if (name == "id") tokens.Add("#" + value);
        }
        // An attribute selector's token is the attribute name, independent of the value — for
        // class and id too: '[class=foo] + div' reads the class attribute without a '.foo'
        // token (CSS 2.1 §5.8, dynamic-sibling-combinator-001).
        tokens.Add("[" + name);
        if (name.StartsWith("data-") || name is not ("class" or "id"))
        {
            if (name.Equals("lang", StringComparison.OrdinalIgnoreCase)) tokens.Add(":lang(");
        }
        if (tokens.Count == 0) return;
        var relevant = (node.OwningDocument?.StyleRules ?? Parser.CssRules)
            .Where(r => tokens.Any(t => r.Selector.Contains(t, StringComparison.OrdinalIgnoreCase))).ToList();
        if (relevant.Count == 0) return;

        var candidates = new List<LayoutNode>();
        void Collect(LayoutNode n)
        {
            if (n.TagName.StartsWith('#')) return;
            candidates.Add(n);
            foreach (var c in n.Children) Collect(c);
        }
        foreach (var c in node.Children) Collect(c);
        if (node.Parent is { } parent)
            foreach (var sibling in parent.Children.SkipWhile(c => !ReferenceEquals(c, node)).Skip(1)) Collect(sibling);

        static List<Parser.CssRule> MatchingOf(List<Parser.CssRule> rules, LayoutNode target) => rules.Where(r =>
        {
            try { return SelectorEngine.Matches(target, r.Selector); }
            catch { return false; }
        }).ToList();
        List<Parser.CssRule> Matching(LayoutNode target) => MatchingOf(relevant, target);

        // A :hover, :active or :focus rule matches nothing at rest: whether it could apply counts.
        var dynamic = relevant.Where(r => Parser.IsDynamicSelector(r.Selector)).ToList();
        bool CouldMatch(LayoutNode target)
        {
            if (dynamic.Count == 0) return false;
            using (AngleSharp.Dom.DynamicPseudoState.AssumingAll()) return MatchingOf(dynamic, target).Count > 0;
        }

        foreach (var target in candidates)
        {
            var now = Matching(target);
            var restyle = CouldMatch(target);
            // Re-create the old attribute state to see what matched before the change.
            if (oldValue is null) node.Attributes.Remove(name); else node.Attributes[name] = oldValue;
            var before = Matching(target);
            restyle |= CouldMatch(target);
            if (newValue is null) node.Attributes.Remove(name); else node.Attributes[name] = newValue;
            if (now.Count == 0 && before.Count == 0 && !restyle) continue;
            StyleResolver.ApplyAndPropagate(target, before.Except(now).SelectMany(r => r.Properties.Keys).Distinct().ToList());
        }
    }

    internal static void QueueDetailsToggle(LayoutNode node, JsEngine engine)
    {
        // The parse passes queue the initial notification of each <details open> they have not seen
        // yet. One that a parser-inserted script opened is queued here already; queuing it again
        // would cancel this task and move the event behind the timers that expired meanwhile.
        if (engine.LiveParserMode && node.DomNode is AngleSharp.Dom.IElement element)
            engine.DocumentState.ParserContext?.QueuedDetailsElements.Add(element);
        var version = ++node.DetailsToggleVersion;
        engine.EnqueueMacrotask(() =>
        {
            // HTML 5.3 aborts an older notification if another is queued after it.
            if (version != node.DetailsToggleVersion) return;
            var evt = new JsEvent();
            evt.Init("toggle", false, false);
            evt.isTrusted = true;
            evt.target = For(engine.RawEngine, node);
            EventDispatcher.DispatchEvent(node, evt, engine);
        });
    }

    /// <summary>Element.setAttributeNode(attr) — sets the named attribute from the Attr's value.</summary>
    public JsAttr? setAttributeNode(JsAttr attr)
    {
        var old = Node.Attributes.TryGetValue(attr.name, out var o) ? o : null;
        Node.Attributes[attr.name] = attr.value;
        OnAttributeChanged(Node, attr.name, old);
        return old is null ? null : new JsAttr(Node, attr.name);
    }

    /// <summary>Element.removeAttributeNode(attr) — removes the attribute the Attr refers to.</summary>
    public JsAttr? removeAttributeNode(JsAttr attr)
    {
        var old = Node.Attributes.TryGetValue(attr.name, out var o) ? o : null;
        Node.Attributes.Remove(attr.name);
        OnAttributeChanged(Node, attr.name, old);
        return attr;
    }

    public bool hasAttribute(string name)
    {
        name = FoldAttributeName(name);
        return DomNode is IElement element ? element.HasAttribute(name) : Node.Attributes.ContainsKey(name);
    }

    /// <summary>NamedNodeMap of this element's attributes (Element.attributes).</summary>
    public JsNamedNodeMap attributes => new(Node);

    /// <summary>True if the element has any attributes (excludes engine-internal keys).</summary>
    public bool hasAttributes() => DomNode is IElement element ? element.Attributes.Length > 0 :
        Node.Attributes.Keys.Any(k => !k.StartsWith('_'));

    /// <summary>The element's attribute names (Element.getAttributeNames()).</summary>
    public string[] getAttributeNames() => DomNode is IElement element
        ? element.Attributes.Select(a => a.Name).ToArray()
        : Node.Attributes.Keys.Where(k => !k.StartsWith('_')).ToArray();

    /// <summary>Returns the Attr node for the given name, or null.</summary>
    public JsAttr? getAttributeNode(string name) =>
        Node.Attributes.ContainsKey(name) ? new JsAttr(Node, name) : null;

    /// <summary>Toggles an attribute. With <paramref name="force"/>, sets/removes per the flag;
    /// otherwise flips presence. Returns whether the attribute is present afterwards.</summary>
    public bool toggleAttribute(string name, bool? force = null)
    {
        var present = Node.Attributes.ContainsKey(name);
        var shouldHave = force ?? !present;
        if (shouldHave && !present)
        {
            setAttribute(name, "");
        }
        else if (!shouldHave && present)
        {
            removeAttribute(name);
        }
        return shouldHave;
    }

    // ---- tree navigation ----

    /// <summary>
    /// Ensures text-only elements have their text represented as a child text node,
    /// matching real browser DOM behavior. Called lazily when child access is needed.
    /// </summary>
    private void EnsureTextChildMaterialized()
    {
        if (Node.Children.Count == 0 && !string.IsNullOrEmpty(Node.DisplayText) && Node.TagName != "#text")
        {
            var textNode = new LayoutNode(null, "#text", Node.DisplayText, Node.Style);
            Node.AddChild(textNode);
            // Clear parent's direct text — it's now in the child
            Node.TextOverride = "";
        }
    }

    public JsHtmlCollection children => _childrenCollection ??= new JsHtmlCollection(() =>
        DomNode is { } dom ? VisibleDomChildren(dom).OfType<IElement>().Select(Wrap).ToArray() :
        Node.Children.Where(c => c.TagName != "#text").Select(c => For(_engine, c)).ToArray());

    public JsNodeList childNodes => _childNodeList ??= new JsNodeList(() =>
    {
        if (DomNode is { } dom) return VisibleDomChildren(dom).Select(Wrap).ToArray();
        EnsureTextChildMaterialized();
        return Node.Children.Select(c => For(_engine, c)).ToArray();
    });

    /// <summary>The element's DOM children as script sees them. The engine-injected origin
    /// sheets (the UA and user style elements the parser writes into the source to give the
    /// cascade its origins) are DOM members for rule collection but are not author content:
    /// a conforming UA keeps them out of script-visible child lists, and the html5lib tree
    /// dumps read head.childNodes directly. innerHTML/outerHTML apply the same filter while
    /// serializing (CloneWithoutOriginSheets), and the collection/querySelector suppliers apply
    /// the element-level predicate (IsOriginSheet) to their results.</summary>
    private IEnumerable<INode> VisibleDomChildren(INode dom)
    {
        var parse = JsEngine.For(_engine)?.DocumentState?.ParserContext;
        if (parse is null || !parse.InjectedStyleElements.Any()) return dom.ChildNodes;
        return dom.ChildNodes.Where(c => !parse.InjectedStyleElements.Any(e => ReferenceEquals(e, c)));
    }

    /// <summary>Query-path visibility of an element: the engine-injected origin sheets (UA and
    /// user) are not script-visible members anywhere. The child lists filtered them first; the
    /// collection and querySelector suppliers apply this predicate to their results, closing the
    /// documented query-path limitation of the origin-sheet visibility boundary.</summary>
    internal static bool IsOriginSheet(Engine engine, IElement element)
    {
        var parse = JsEngine.For(engine)?.DocumentState?.ParserContext;
        return parse is not null && parse.InjectedStyleElements.Any(e => ReferenceEquals(e, element));
    }

    /// <summary>Whether an engine-injected origin sheet sits inside this element's subtree (or
    /// is the element itself). Serialization must omit the sheets at every depth — not just the
    /// direct children the child lists filter — because serializing <c>documentElement</c> or
    /// <c>head</c> descends through them. The walk goes up from each sheet (there are at most a
    /// handful), so it costs ancestor depth, not subtree size.</summary>
    private bool SubtreeContainsOriginSheet(IElement element)
    {
        var parse = JsEngine.For(_engine)?.DocumentState?.ParserContext;
        return parse is not null && parse.InjectedStyleElements.Any(sheet =>
            ReferenceEquals(sheet, element) || sheet.Ancestors().Contains(element));
    }

    /// <summary>A detached copy of the subtree with the origin sheets omitted at every level.
    /// Detaching keeps AngleSharp's own formatter byte-exact for everything author-visible —
    /// void elements, literal-text elements, attribute escaping — while the injected sheets
    /// never surface. Template content is re-cloned deep: a shallow template clone copies its
    /// content children shallowly, and no sheet can live inside template content anyway.</summary>
    private IElement CloneWithoutOriginSheets(IElement element)
    {
        var clone = (IElement)element.Clone(deep: false);
        AppendVisibleClones(clone, element);
        return clone;
    }

    private void AppendVisibleClones(IElement clone, IElement source)
    {
        foreach (var child in VisibleDomChildren(source))
        {
            if (child is IElement childElement)
            {
                var childClone = (IElement)childElement.Clone(deep: false);
                AppendVisibleClones(childClone, childElement);
                clone.AppendChild(childClone);
            }
            else
            {
                clone.AppendChild(child.Clone(deep: true));
            }
        }

        if (source is IHtmlTemplateElement { Content: { } content } &&
            clone is IHtmlTemplateElement { Content: { } clonedContent })
        {
            while (clonedContent.HasChildNodes)
                clonedContent.RemoveChild(clonedContent.FirstChild!);
            foreach (var child in content.ChildNodes)
                clonedContent.AppendChild(child.Clone(deep: true));
        }
    }

    public JsElement? parentElement => DomNode is { } dom ?
        dom.Parent is IElement parent ? Wrap(parent) : null :
        Node.Parent is { } p ? For(_engine, p) : null;

    public object? parentNode => DomNode is { } dom ? dom.Parent switch
    {
        IDocument => ownerDocument,
        { } parent => Wrap(parent),
        _ => null
    } : parentElement;

    public JsElement? firstChild
    {
        get
        {
            if (DomNode is { } dom)
            {
                foreach (var child in VisibleDomChildren(dom)) return Wrap(child);
                return null;
            }
            EnsureTextChildMaterialized();
            return Node.Children.Count > 0 ? JsElement.For(_engine, Node.Children[0]) : null;
        }
    }

    public JsElement? lastChild
    {
        get
        {
            if (DomNode is { } dom)
            {
                INode? last = null;
                foreach (var child in VisibleDomChildren(dom)) last = child;
                return last is not null ? Wrap(last) : null;
            }
            EnsureTextChildMaterialized();
            return Node.Children.Count > 0 ? JsElement.For(_engine, Node.Children[^1]) : null;
        }
    }

    public JsElement? firstElementChild => DomNode is { } dom
        ? dom.ChildNodes.OfType<IElement>().FirstOrDefault() is { } first ? Wrap(first) : null
        : Node.Children.FirstOrDefault(c => c.TagName != "#text") is { } n ? For(_engine, n) : null;

    public JsElement? lastElementChild => DomNode is { } dom
        ? dom.ChildNodes.OfType<IElement>().LastOrDefault() is { } last ? Wrap(last) : null
        : Node.Children.LastOrDefault(c => c.TagName != "#text") is { } n ? For(_engine, n) : null;

    public JsElement? nextSibling
    {
        get
        {
            if (DomNode is { } dom) return dom.NextSibling is { } next ? Wrap(next) : null;
            if (Node.Parent is null) return null;
            var siblings = Node.Parent.Children;
            var idx = siblings.IndexOf(Node);
            return idx >= 0 && idx + 1 < siblings.Count ? JsElement.For(_engine, siblings[idx + 1]) : null;
        }
    }

    public JsElement? previousSibling
    {
        get
        {
            if (DomNode is { } dom) return dom.PreviousSibling is { } previous ? Wrap(previous) : null;
            if (Node.Parent is null) return null;
            var siblings = Node.Parent.Children;
            var idx = siblings.IndexOf(Node);
            return idx > 0 ? JsElement.For(_engine, siblings[idx - 1]) : null;
        }
    }

    public JsElement? nextElementSibling
    {
        get
        {
            if (DomNode is { } dom)
            {
                for (var next = dom.NextSibling; next is not null; next = next.NextSibling)
                    if (next is IElement) return Wrap(next);
                return null;
            }
            if (Node.Parent is null) return null;
            var siblings = Node.Parent.Children;
            var idx = siblings.IndexOf(Node);
            for (int i = idx + 1; i < siblings.Count; i++)
                if (siblings[i].TagName != "#text") return JsElement.For(_engine, siblings[i]);
            return null;
        }
    }

    public JsElement? previousElementSibling
    {
        get
        {
            if (DomNode is { } dom)
            {
                for (var previous = dom.PreviousSibling; previous is not null; previous = previous.PreviousSibling)
                    if (previous is IElement) return Wrap(previous);
                return null;
            }
            if (Node.Parent is null) return null;
            var siblings = Node.Parent.Children;
            var idx = siblings.IndexOf(Node);
            for (int i = idx - 1; i >= 0; i--)
                if (siblings[i].TagName != "#text") return JsElement.For(_engine, siblings[i]);
            return null;
        }
    }

    public int childElementCount => DomNode is { } dom
        ? dom.ChildNodes.OfType<IElement>().Count() : Node.Children.Count(c => c.TagName != "#text");

    // ---- tree mutation ----

    /// <summary>Checks if childNode is an ancestor of parentNode (would create a cycle).</summary>
    private static bool IsAncestor(LayoutNode childNode, LayoutNode parentNode)
    {
        for (var n = parentNode; n != null; n = n.Parent)
            if (n == childNode) return true;
        return false;
    }

    /// <summary>Inserting a &lt;script&gt; into the document executes it (HTML §4.11.1 “prepare the
    /// script element”). Execution is deferred onto the engine's event loop — fetching/running it
    /// synchronously here would re-enter the engine during a host callback. External sources are
    /// fetched through the page session (cookies, UA) like parser-collected scripts. Each queued
    /// execution re-checks connectivity: a later-inserted script removed by an earlier-inserted
    /// script must not run (dom/nodes/insertion-removing-steps).</summary>
    private void ExecuteInsertedScript()
    {
        if (Node.TagName != "SCRIPT") return;
        var js = JsEngine.For(_engine);
        if (js is null) return;
        // Dynamically-inserted scripts execute via this hook; mark them in LiveExecutedScripts
        // so post-parse Traverse/CollectScript never executes them a second time.
        if (State?.ParserContext is { LiveParserScripts: true } ctx && DomNode is IElement scriptEl)
            ctx.LiveExecutedScripts.Add(scriptEl);
        var type = Node.Attributes.GetValueOrDefault("type");
        if (type?.Equals("module", StringComparison.OrdinalIgnoreCase) == true)
        {
            var specifier = js.ResolveAgainstCurrent(Node.Attributes.GetValueOrDefault("src"));
            if (specifier is not null)
                js.EnqueueMacrotask(() =>
                {
                    if (!For(_engine, Node).isConnected) return;
                    js.ImportModule(specifier);
                });
            return;
        }
        if (Node.Attributes.GetValueOrDefault("src") is { Length: > 0 } src)
        {
            var url = js.ResolveAgainstCurrent(src);
            if (url is null) return;
            var session = js.DocumentState.Session;
            if (session is null) return;
            js.RunInBackground(async () =>
            {
                string code;
                try { code = await session.Client.GetStringAsync(url).ConfigureAwait(false); }
                catch (Exception ex)
                {
                    session.Diagnostics.Enqueue($"script {url}: {ex.Message}");
                    return;
                }
                js.EnqueueMacrotask(() =>
                {
                    if (!For(_engine, Node).isConnected) return;
                    js.Execute(code, url);
                });
            });
        }
        else if (!string.IsNullOrWhiteSpace(GetTextContentRecursive(Node)))
        {
            var code = GetTextContentRecursive(Node);
            // HTML "prepare a script": a script-inserted inline classic script that is already in
            // a document runs synchronously once the insertion operation completes. Deferring it
            // would let later synchronous code reassign globals the script reads
            // (dom/nodes/insertion-removing-steps). Scripts inserted into detached trees stay on
            // the event loop and re-check connectivity, so attaching the tree later still runs them.
            if (For(_engine, Node).isConnected)
            {
                js.Execute(code, js.DocumentBaseUrl);
                return;
            }
            js.EnqueueMacrotask(() =>
            {
                if (!For(_engine, Node).isConnected) return;
                js.Execute(code, js.DocumentBaseUrl);
            });
        }
    }

    /// <summary>PR-S5-8: natively focusable elements (HTML 5.0 §7.4.2) return tabIndex 0
    /// when no tabindex content attribute is present; non-focusable elements return -1.
    /// Elements with tabindex="N" return N regardless of native focusability.</summary>
    private bool IsNativelyFocusable
    {
        get
        {
            if (Node.Attributes.ContainsKey("tabindex")) return true;
            if (Node.Attributes.ContainsKey("contenteditable")) return true;
            return Node.TagName switch
            {
                "A" or "AREA" => Node.Attributes.ContainsKey("href"),
                "INPUT" => !string.Equals(Node.Attributes.GetValueOrDefault("type"), "hidden", StringComparison.OrdinalIgnoreCase),
                "SELECT" or "TEXTAREA" or "BUTTON" or "IFRAME" or "OBJECT" => true,
                "AUDIO" or "VIDEO" => Node.Attributes.ContainsKey("controls"),
                _ => false,
            };
        }
    }

    public int tabIndex
    {
        get
        {
            if (int.TryParse(Node.Attributes.GetValueOrDefault("tabindex"), out var value)) return value;
            return IsNativelyFocusable ? 0 : -1;
        }
        set => setAttribute("tabindex", value.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>HTMLElement.focus() — moves focus here per §3.2.2. The optional
    /// FocusOptions dictionary is accepted; its preventScroll member is not honored yet
    /// (this viewport model scrolls only when needed, which satisfies the common case).</summary>
    public void focus(object? options = null)
    {
        if (!isConnected || JsEngine.For(_engine) is not { } engine) return;
        var state = engine.DocumentState;
        if (ReferenceEquals(state.ActiveElement, Node)) return;
        if (state.ActiveElement is { } previous)
        {
            EventDispatcher.DispatchToNode(previous, "blur", engine, trusted: true);
            EventDispatcher.DispatchToNode(previous, "focusout", engine, bubbles: true, trusted: true);
        }
        state.ActiveElement = Node;
        Interaction.PseudoClassState.SetFocus(Node);
        if (Node.TagName is "INPUT" or "TEXTAREA" or "SELECT")
            FormState.FocusedInput = Node.NodeKey;
        EventDispatcher.DispatchToNode(Node, "focus", engine, trusted: true);
        EventDispatcher.DispatchToNode(Node, "focusin", engine, bubbles: true, trusted: true);
    }

    public void blur()
    {
        if (JsEngine.For(_engine) is not { } engine ||
            !ReferenceEquals(engine.DocumentState.ActiveElement, Node)) return;
        engine.DocumentState.ActiveElement = null;
        Interaction.PseudoClassState.SetFocus(null);
        if (FormState.FocusedInput == Node.NodeKey) FormState.FocusedInput = null;
        EventDispatcher.DispatchToNode(Node, "blur", engine, trusted: true);
        EventDispatcher.DispatchToNode(Node, "focusout", engine, bubbles: true, trusted: true);
    }

    /// <summary>Navigate an iframe inserted by script after the current JS call returns.</summary>
    private void LoadInsertedIframe()
    {
        if (Node.TagName != "IFRAME" || JsEngine.For(_engine) is not { } parent) return;
        var node = Node;
        var navigationVersion = ++node.FrameNavigationVersion;
        var srcdoc = node.Attributes.GetValueOrDefault("srcdoc");
        var src = node.Attributes.GetValueOrDefault("src");
        var baseUrl = parent.DocumentBaseUrl;
        var width = int.TryParse(node.Attributes.GetValueOrDefault("width"), out var w) && w > 0 ? w : 300;
        var height = int.TryParse(node.Attributes.GetValueOrDefault("height"), out var h) && h > 0 ? h : 150;
        node.StyleOverrides.TryAdd("display", "block");
        node.StyleOverrides.TryAdd("width", width + "px");
        node.StyleOverrides.TryAdd("height", height + "px");
        if (srcdoc is null && string.IsNullOrWhiteSpace(src))
        {
            // A frame with no source shows about:blank immediately: the blank child page is
            // assigned synchronously so contentDocument works in the same script that inserted
            // the frame (the html5lib write runner calls contentDocument.open() right after
            // inserting one), and no macrotask can replace it afterwards.
            if (navigationVersion != node.FrameNavigationVersion || !For(_engine, node).isConnected) return;
            var blank = Parser.ParseChildPage("<!doctype html><html><body></body></html>", true,
                baseUrl, width, height, parent.DocumentState.Session, parent, node);
            blank.IsInitialAboutBlank = true;
            blank.Engine.SetCurrentUrl("about:blank");
            node.ChildPage = blank;
            return;
        }
        parent.EnqueueMacrotask(() =>
        {
            if (navigationVersion != node.FrameNavigationVersion || !For(_engine, node).isConnected) return;
            try
            {
                Page child;
                if (srcdoc is not null)
                    child = Parser.ParseChildPage(srcdoc, true, baseUrl, width, height,
                        parent.DocumentState.Session, parent, node);
                else if (!string.IsNullOrWhiteSpace(src) && src.StartsWith("blob:", StringComparison.Ordinal))
                    // blob: URLs resolve through the in-process registry; no relative resolution.
                    child = Parser.ParseChildPage(src, false, src, width, height,
                        parent.DocumentState.Session, parent, node);
                else if (!string.IsNullOrWhiteSpace(src) &&
                    parent.ResolveAgainstCurrent(src) is { } childUrl &&
                    Uri.TryCreate(childUrl, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "blob")
                    child = Parser.ParseChildPage(childUrl, false, childUrl, width, height,
                        parent.DocumentState.Session, parent, node);
                else
                {
                    child = Parser.ParseChildPage("<!doctype html><html><body></body></html>", true,
                        baseUrl, width, height, parent.DocumentState.Session, parent, node);
                    child.IsInitialAboutBlank = true;
                    child.Engine.SetCurrentUrl("about:blank");
                }
                node.ChildPage = child;
                if (!child.IsInitialAboutBlank)
                    EventDispatcher.DispatchToNode(node, "load", parent);
            }
            catch (Exception ex)
            {
                parent.DocumentState.Session?.Diagnostics.Enqueue($"iframe {src}: {ex.Message}");
                Console.WriteLine($"[iframe load] {ex.Message}");
            }
        });
    }

    public JsElement appendChild(JsElement child)
    {
        // CharacterData (Text/Comment/PI) and other leaf node types cannot contain children.
        if (IsCharacterData)
            ThrowDom("HierarchyRequestError", $"A {nodeName} node cannot have children.");
        // DOM4 pre-insert validity: a document type node is never insertable.
        if (child.Node.TagName == "#document-type")
            ThrowDom("HierarchyRequestError", $"A {child.nodeName} node cannot be a child of a {nodeName}.");
        if (IsAncestor(child.Node, Node))
            throw new InvalidOperationException("The new child element contains the parent.");
        if (DomNode is { } parentDom && child.DomNode is { } childDom)
        {
            // Mirror into the authoritative DOM first, then rebuild this element's LayoutNode
            // children in DOM order. A direct splice cannot find its insertion point once the
            // layout normalizers have wrapped children in anonymous boxes (block-in-inline
            // pieces, anonymous table rows/cells) — re-projection restores DOM order instead.
            // The node may come from another parent: the DOM move detaches it there, and that
            // parent's projection must drop its stale box too (execCommand('bold') moved a
            // block <h6> into the new wrapper and left it also under the old span, so the same
            // LayoutNode appeared twice and the margin chain never terminated).
            var previousDomParent = childDom.Parent;
            if (JsEngine.For(_engine)?.AppendBefore(parentDom, childDom) is { } next) parentDom.InsertBefore(childDom, next);
            else parentDom.AppendChild(childDom);
            ReProjectAfterMutation();
            ReProjectPreviousParent(previousDomParent, parentDom);
            var idx = Node.Children.IndexOf(child.Node);
            var prev = idx > 0 ? Node.Children[idx - 1] : null;
            MutationObserverRegistry.NotifyChildList(_engine, Node, [child.Node], null, prev, null);
        }
        else
        {
            // Layout-only fallback (no DOM mirror): the LayoutNode tree is the authority.
            child.Node.Parent?.Children.Remove(child.Node);
            Node.AddChild(child.Node);
            StyleResolver.ApplyTree(child.Node);
            var prev = Node.Children.Count >= 2 ? Node.Children[^2] : null;
            MutationObserverRegistry.NotifyChildList(_engine, Node, [child.Node], null, prev, null);
        }
        child.ExecuteInsertedScript();
        child.LoadInsertedIframe();
        return child;
    }

    public JsElement removeChild(JsElement? child)
    {
        if (child is null) throw new InvalidOperationException("The node to be removed is not a child of this node.");
        if (DomNode is { } parentDom && child.DomNode is { } childDom)
        {
            if (!ReferenceEquals(childDom.Parent, parentDom))
                ThrowDom("NotFoundError", "The node to be removed is not a child of this node.");
            parentDom.RemoveChild(childDom);
            var idx = Node.Children.IndexOf(child.Node);
            var prev = idx > 0 ? Node.Children[idx - 1] : null;
            var next = idx >= 0 && idx + 1 < Node.Children.Count ? Node.Children[idx + 1] : null;
            ReProjectAfterMutation();
            child.Node.Parent = null;
            MutationObserverRegistry.NotifyChildList(_engine, Node, null, [child.Node], prev, next);
            return child;
        }
        var layoutIdx = Node.Children.IndexOf(child.Node);
        var layoutPrev = layoutIdx > 0 ? Node.Children[layoutIdx - 1] : null;
        var layoutNext = layoutIdx >= 0 && layoutIdx + 1 < Node.Children.Count ? Node.Children[layoutIdx + 1] : null;
        Node.Children.Remove(child.Node);
        child.Node.Parent = null;
        MutationObserverRegistry.NotifyChildList(_engine, Node, null, [child.Node], layoutPrev, layoutNext);
        return child;
    }

    public JsElement insertBefore(JsElement newNode, JsElement? refNode)
    {
        if (IsCharacterData)
            ThrowDom("HierarchyRequestError", $"A {nodeName} node cannot have children.");
        if (newNode.Node.TagName == "#document-type")
            ThrowDom("HierarchyRequestError", $"A {newNode.nodeName} node cannot be a child of a {nodeName}.");
        if (IsAncestor(newNode.Node, Node))
            throw new InvalidOperationException("The new child element contains the parent.");
        if (DomNode is { } parentDom && newNode.DomNode is { } childDom)
        {
            if (refNode?.DomNode is { } reference && !ReferenceEquals(reference.Parent, parentDom))
                ThrowDom("NotFoundError", "Reference node not found");
            var previousDomParent = childDom.Parent;
            parentDom.InsertBefore(childDom, refNode is null ? JsEngine.For(_engine)?.AppendBefore(parentDom, childDom) : refNode.DomNode);
            ReProjectAfterMutation();
            ReProjectPreviousParent(previousDomParent, parentDom);
            StyleResolver.ApplyTree(newNode.Node);
            MutationObserverRegistry.NotifyChildList(_engine, Node, [newNode.Node], null, null, refNode?.Node);
            newNode.ExecuteInsertedScript();
            newNode.LoadInsertedIframe();
            return newNode;
        }
        newNode.Node.Parent?.Children.Remove(newNode.Node);
        if (refNode is null)
        {
            Node.AddChild(newNode.Node);
        }
        else
        {
            var idx = Node.Children.IndexOf(refNode.Node);
            if (idx < 0 && DomNode is null) throw new InvalidOperationException("Reference node not found");
            if (idx < 0) idx = Node.Children.Count;
            newNode.Node.Parent = Node;
            Node.Children.Insert(idx, newNode.Node);
        }
        StyleResolver.ApplyTree(newNode.Node);
        MutationObserverRegistry.NotifyChildList(_engine, Node, [newNode.Node], null, null, refNode?.Node);
        newNode.ExecuteInsertedScript();
        newNode.LoadInsertedIframe();
        return newNode;
    }

    public JsElement replaceChild(JsElement newNode, JsElement oldNode)
    {
        if (IsCharacterData)
            ThrowDom("HierarchyRequestError", $"A {nodeName} node cannot have children.");
        if (newNode.Node.TagName == "#document-type")
            ThrowDom("HierarchyRequestError", $"A {newNode.nodeName} node cannot be a child of a {nodeName}.");
        if (IsAncestor(newNode.Node, Node))
            throw new InvalidOperationException("The new child element contains the parent.");
        if (DomNode is { } parentDom && newNode.DomNode is { } newDom && oldNode.DomNode is { } oldDom)
        {
            if (!ReferenceEquals(oldDom.Parent, parentDom))
                ThrowDom("NotFoundError", "Old node not found");
            var previousDomParent = newDom.Parent;
            parentDom.ReplaceChild(newDom, oldDom);
            ReProjectAfterMutation();
            ReProjectPreviousParent(previousDomParent, parentDom);
            StyleResolver.ApplyTree(newNode.Node);
            oldNode.Node.Parent = null;
            newNode.ExecuteInsertedScript();
            newNode.LoadInsertedIframe();
            return oldNode;
        }
        // Remove newNode from its old parent first (may shift indices)
        newNode.Node.Parent?.Children.Remove(newNode.Node);
        // Re-find idx after potential removal
        var idx = Node.Children.IndexOf(oldNode.Node);
        if (idx < 0 && DomNode is null) throw new InvalidOperationException("Old node not found");
        if (idx < 0) Node.AddChild(newNode.Node);
        else Node.Children[idx] = newNode.Node;
        newNode.Node.Parent = Node;
        oldNode.Node.Parent = null;
        StyleResolver.ApplyTree(newNode.Node);
        newNode.ExecuteInsertedScript();
        newNode.LoadInsertedIframe();
        return oldNode;
    }

    // ---- document arguments (DOM4 mutation validation) ----
    // The document wrapper is not a JsElement, so the binding falls through to these overloads
    // and script sees the spec's DOMException instead of a conversion error (the shape the
    // TreeWalker-realm survey recorded as a raw-CLR-wrapper leak: s.removeChild(doc)).

    public JsElement appendChild(JsDocument document) =>
        throw JsErrors.Dom(_engine, "HierarchyRequestError", "A document cannot be appended to an element.");

    public JsElement insertBefore(JsDocument document, JsElement? refNode) =>
        throw JsErrors.Dom(_engine, "HierarchyRequestError", "A document cannot be inserted into an element.");

    public JsElement replaceChild(JsDocument document, JsElement oldNode) =>
        throw JsErrors.Dom(_engine, "HierarchyRequestError", "A document cannot replace a child of an element.");

    public JsElement removeChild(JsDocument document) =>
        throw JsErrors.Dom(_engine, "NotFoundError", "The node to be removed is not a child of this node.");

    // ---- modern mutation convenience methods (DOM Living Standard) ----

    /// <summary>Appends nodes/strings as the last children of this element.</summary>
    public void append(params JsValue[] items)
    {
            var inserted = new List<LayoutNode>();
            foreach (var (layout, dom) in ToInsertionNodes(items))
            {
                DetachInsertionNode(layout, dom);
                Node.AddChild(layout);
                MirrorAppend(dom);
                // Else the re-projection styles it, generated content included.
                if (dom is null || DomNode is null) StyleResolver.ApplyTree(layout);
                inserted.Add(layout);
            }
            // The splices above placed every node; the re-projection restores DOM order for the
            // DOM-backed ones (repairing any normalizer-wrapped topology) and is a no-op otherwise.
            ReProjectAfterMutation();
            RunInsertedHooks(inserted);
        }

        /// <summary>Inserts nodes/strings as the first children of this element.</summary>
        public void prepend(params JsValue[] items)
        {
            var inserted = new List<LayoutNode>();
            foreach (var (layout, dom) in ToInsertionNodes(items))
            {
                DetachInsertionNode(layout, dom);
                layout.Parent = Node;
                var index = inserted.Count;
                Node.Children.Insert(index, layout);
                // Before what follows the node in the layout tree, where it already is.
                MirrorInsertAt(DomNode, dom, Node, index + 1);
                if (dom is null || DomNode is null) StyleResolver.ApplyTree(layout);
                inserted.Add(layout);
            }
            ReProjectAfterMutation();
            RunInsertedHooks(inserted);
        }

        /// <summary>Inserts nodes/strings into this element's parent, just before it. Anchored at the
        /// first preceding sibling not among the inserted nodes (DOM §4.2.8 "viable previous sibling"),
        /// so this node itself may be one of the arguments. CharacterData anchors always resolve
        /// through the authoritative DOM: their projection folds content, so the wrapper's tree
        /// position flips between folded and materialized forms as re-projections land.</summary>
        public void before(params JsValue[] items)
        {
            var nodes = ToInsertionNodes(items);
            if (IsCharacterData || Node.Parent is null || IsLaidOutApart)
            {
                InsertThroughDom(nodes, beforeSelf: true, removeSelf: false);
                return;
            }
            InsertRelative(nodes, before: true);
        }

        /// <summary>Inserts nodes/strings into this element's parent, just after it. Anchored at the
        /// first following sibling not among the inserted nodes (DOM §4.2.8 "viable next sibling").</summary>
        public void after(params JsValue[] items)
        {
            var nodes = ToInsertionNodes(items);
            if (IsCharacterData || Node.Parent is null || IsLaidOutApart)
            {
                InsertThroughDom(nodes, beforeSelf: false, removeSelf: false);
                return;
            }
            InsertRelative(nodes, before: false);
        }

        /// <summary>Replaces this element with the given nodes/strings. This node itself may be among
        /// the arguments; the insertion point then falls back to the viable next sibling (DOM §4.2.8).</summary>
        public void replaceWith(params JsValue[] items)
        {
            var nodes = ToInsertionNodes(items);
            if (IsCharacterData || Node.Parent is null || IsLaidOutApart)
            {
                InsertThroughDom(nodes, beforeSelf: false, removeSelf: true);
                return;
            }
            var parent = Node.Parent;
            if (parent is null) return;
            var parentDom = parent.DomNode;
            var viableNext = ViableSibling(parent, nodes, before: false);
            foreach (var (layout, dom) in nodes) DetachInsertionNode(layout, dom);
            int idx;
            if (Node.Parent == parent)
            {
                idx = parent.Children.IndexOf(Node);
                parent.Children.RemoveAt(idx);
                Node.Parent = null;
                if (DomNode is { } selfDom) parentDom?.RemoveChild(selfDom);
            }
            else
            {
                // This node was one of the arguments and has already been detached above.
                idx = viableNext is null ? parent.Children.Count : parent.Children.IndexOf(viableNext);
            }
            var inserted = new List<LayoutNode>();
            foreach (var (layout, dom) in nodes)
            {
                InsertLayoutNode(parent, idx, layout, parentDom, dom);
                inserted.Add(layout);
                idx++;
            }
            RunInsertedHooks(inserted);
        }

        private void InsertRelative(List<(LayoutNode Layout, INode? Dom)> nodes, bool before)
        {
            var parent = Node.Parent;
            if (parent is null) return;
            var parentDom = parent.DomNode;
            var viable = ViableSibling(parent, nodes, before);
            foreach (var (layout, dom) in nodes) DetachInsertionNode(layout, dom);
            // One insertion point for the whole list: every node lands before the same reference
            // (this node, or the viable sibling for after()), so argument order is preserved.
            var idx = before
                ? viable is null ? 0 : parent.Children.IndexOf(viable) + 1
                : viable is null ? parent.Children.Count : parent.Children.IndexOf(viable);
            var inserted = new List<LayoutNode>();
            foreach (var (layout, dom) in nodes)
            {
                InsertLayoutNode(parent, idx, layout, parentDom, dom);
                inserted.Add(layout);
                idx++;
            }
            RunInsertedHooks(inserted);
        }

        /// <summary>Whether layout moved this node's box out of its DOM parent's: a block hoisted out
        /// of the inline it broke (§9.2.1.1), or a cell under an anonymous row. Its siblings in the
        /// layout tree are then not its DOM siblings, so only the DOM can place an insertion.</summary>
        private bool IsLaidOutApart =>
            DomNode?.Parent is IElement domParent && !ReferenceEquals(Node.Parent?.DomNode, domParent);

        /// <summary>DOM-anchored fallback for relative insertions when the projection has no
        /// reliable tree position for this node: folded text and comment carriers hold content,
        /// not node identity, so <see cref="Node.Parent"/> can be null or stale even though the
        /// AngleSharp node still lives under its parent element. The authoritative DOM decides
        /// the position and the parent's projection re-syncs afterwards, keeping both the
        /// folded-text contract and the ChildNode anchoring semantics (DOM §4.2.8).</summary>
        private void InsertThroughDom(List<(LayoutNode Layout, INode? Dom)> nodes, bool beforeSelf, bool removeSelf)
        {
            if (DomNode is not { } selfDom || selfDom.Parent is not IElement domParent) return;
            var state = JsEngine.For(_engine)?.DocumentState;
            var argDoms = new HashSet<INode>();
            foreach (var (_, dom) in nodes)
                if (dom is not null) argDoms.Add(dom);
            // One insertion point for the whole list: the first sibling on this side that the
            // operation does not move. before() anchors at this node itself; after() and
            // replaceWith() start past it (replaceWith then removes this node). This node may
            // itself be an argument — it detaches with the others and re-inserts in list order.
            var siblings = domParent.ChildNodes.ToArray();
            var selfIdx = Array.IndexOf(siblings, selfDom);
            INode? anchor = null;
            var start = beforeSelf ? Math.Max(selfIdx, 0) : selfIdx + 1;
            for (var i = start; i < siblings.Length && anchor is null; i++)
                if (!argDoms.Contains(siblings[i])) anchor = siblings[i];
            if (removeSelf) DetachInsertionNode(Node, selfDom);
            foreach (var (layout, dom) in nodes) DetachInsertionNode(layout, dom);
            var inserted = new List<LayoutNode>();
            foreach (var (layout, dom) in nodes)
            {
                if (dom is null)
                {
                    // Layout-only argument (no DOM mirror was created for it): the DOM is the
                    // position authority here, so materialize a text node in its place.
                    if (domParent.Owner is { } document)
                        domParent.InsertBefore(document.CreateTextNode(layout.DisplayText ?? string.Empty), anchor);
                }
                else if (anchor is not null) domParent.InsertBefore(dom, anchor);
                else domParent.AppendChild(dom);
                if (dom is null || state is null) StyleResolver.ApplyTree(layout);
                inserted.Add(layout);
            }
            if (state is not null) Parser.ReProjectChildren(domParent, state);
            RunInsertedHooks(inserted);
        }

        /// <summary>First sibling on the given side of this node that is not among the inserted
        /// nodes (DOM §4.2.8 "viable previous/next sibling").</summary>
        private LayoutNode? ViableSibling(LayoutNode parent,
            List<(LayoutNode Layout, INode? Dom)> nodes, bool before)
        {
            var self = parent.Children.IndexOf(Node);
            if (before)
            {
                for (var i = self - 1; i >= 0; i--)
                    if (!nodes.Any(n => n.Layout == parent.Children[i])) return parent.Children[i];
            }
            else
            {
                for (var i = self + 1; i < parent.Children.Count; i++)
                    if (!nodes.Any(n => n.Layout == parent.Children[i])) return parent.Children[i];
            }
            return null;
        }

        private static void DetachInsertionNode(LayoutNode layout, INode? dom)
        {
            layout.Parent?.Children.Remove(layout);
            layout.Parent = null;
            layout.MarkMoved();
            if (dom?.Parent is { } domParent) domParent.RemoveChild(dom);
    }

        /// <summary>Inserts a node into the layout tree at <paramref name="idx"/> and mirrors the
        /// same position into the authoritative DOM: before the first sibling at or after
        /// <paramref name="idx"/> that has a DOM node, or appended when none does.</summary>
        private void InsertLayoutNode(LayoutNode parent, int idx, LayoutNode layout,
            INode? parentDom, INode? dom)
        {
            INode? reference = null;
            for (var i = idx; i < parent.Children.Count; i++)
                if (parent.Children[i].DomNode is { } next) { reference = next; break; }
            layout.Parent = parent;
            parent.Children.Insert(idx, layout);
            if (dom is not null && parentDom is not null)
            {
                if (reference is not null) parentDom.InsertBefore(dom, reference);
                else parentDom.AppendChild(dom);
            }
            StyleResolver.ApplyTree(layout);
        }

        private void MirrorAppend(INode? dom)
        {
            if (dom is not null && DomNode is { } parentDom) parentDom.AppendChild(dom);
        }

        /// <summary>After the AngleSharp DOM was mutated, rebuilds <paramref name="target"/>'s
        /// (default: this element's) LayoutNode child list in DOM order — see
        /// <see cref="Parser.ReProjectChildren"/>. Pages without a DOM mirror (layout-only
        /// fallback) keep the direct splices their mutation performed.</summary>
        private void ReProjectAfterMutation(LayoutNode? target = null)
        {
            var node = target ?? Node;
            if (node.DomNode is IElement parentElement && node.DocumentState is { } owner)
                Parser.ReProjectChildren(parentElement, owner);
            JsEngine.For(_engine)?.SyncWindowNamedProperties();
        }

        /// <summary>Re-projects the parent a moved DOM node came from, when it is not the new
        /// parent: the DOM move detached the child there, but its LayoutNode child list still
        /// holds the old box (the stale copy then aliases the real one in the new parent).</summary>
        private void ReProjectPreviousParent(INode? previousParent, INode currentParent)
        {
            if (previousParent is IElement previousElement && !ReferenceEquals(previousParent, currentParent)
                && Node.DocumentState is { } owner)
                Parser.ReProjectChildren(previousElement, owner);
        }

        /// <summary>Runs the inserted-content hooks (script execution, iframe load) after the whole
        /// insertion operation has completed, so a script executed this way already sees its later
        /// siblings in the document (HTML "prepare a script" ordering).</summary>
        private void RunInsertedHooks(List<LayoutNode> nodes)
        {
            foreach (var layout in nodes)
            {
                var inserted = JsElement.For(_engine, layout);
                inserted.ExecuteInsertedScript();
                inserted.LoadInsertedIframe();
            }
        }

        /// <summary>Inserts <paramref name="dom"/> before the first sibling at or after layout-tree
        /// index <paramref name="idx"/> that has a DOM node (or appends it when none does).</summary>
        private static void MirrorInsertAt(INode? parentDom, INode? dom, LayoutNode parent, int idx)
        {
            if (dom is null || parentDom is null) return;
            INode? reference = null;
            for (var i = idx; i < parent.Children.Count; i++)
                if (parent.Children[i].DomNode is { } next) { reference = next; break; }
            if (reference is not null) parentDom.InsertBefore(dom, reference);
            else parentDom.AppendChild(dom);
        }

        /// <summary>Removes this element from its parent.</summary>
        public void remove()
        {
            DomNode?.Parent?.RemoveChild(DomNode);
            Node.Parent?.Children.Remove(Node);
            Node.Parent = null;
        }

        /// <summary>Coerces append/prepend/before/after/replaceWith arguments (Node or DOMString) into
        /// insertable nodes, carrying each node's authoritative DOM counterpart so both trees can be
        /// mutated together. WebIDL: every non-Node argument stringifies (null → "null", undefined →
        /// "undefined"); a DocumentFragment argument contributes its children; a node passed twice
        /// ends up at its last argument position.</summary>
        private List<(LayoutNode Layout, INode? Dom)> ToInsertionNodes(JsValue[] items)
        {
            var result = new List<(LayoutNode, INode?)>();
            var state = State;
            foreach (var item in items)
            {
                if (item.ToObject() is JsElement element)
                {
                    if (element.Node.TagName == "#document-fragment")
                    {
                        foreach (var child in element.Node.Children.ToList())
                        {
                            result.Remove((child, child.DomNode));
                            result.Add((child, child.DomNode));
                        }
                    }
                    else
                    {
                        result.Remove((element.Node, element.Node.DomNode));
                        result.Add((element.Node, element.Node.DomNode));
                    }
                }
                else
                {
                    // WebIDL (Node or DOMString): every non-Node argument stringifies, including
                    // null → "null" and undefined → "undefined".
                    var text = TypeConverter.ToString(item);
                    LayoutNode textNode;
                    if (state?.Document is { } document)
                    {
                        textNode = state.ForDomNode(document.CreateTextNode(text));
                    }
                    else
                    {
                        textNode = new LayoutNode(null, "#text", text, Node.Style);
                    }
                    textNode.StyleOverrides["display"] = "inline";
                    result.Add((textNode, textNode.DomNode));
                }
            }
            return result;
        }

    public JsElement cloneNode(bool deep = false)
    {
        // The authoritative-DOM clone (DOM §4.4 cloneNode): AngleSharp's own Clone preserves
        // the namespace, the verbatim tag spelling, the attribute store and the child
        // structure — facts the projection-only copy cannot reconstruct (a clone of a
        // createElement'd element lost its namespaceURI). Fresh projections are minted for
        // the detached clone subtree, so script reads and later insertion both derive from
        // the real clone.
        if (Node.DomNode is INode dom && State is { } state)
        {
            var projection = state.ForDomNode(dom.Clone(deep));
            // Parse-time font-size resolution (§15.7) is carried across: a cloned subtree
            // keeps its em basis instead of re-resolving against no parent.
            projection.ComputedFontSize = Node.ComputedFontSize;
            // The clone's cascade was computed while it was detached (no ancestors for
            // `body > span > span` to match), exactly like createElement's: the insertion's
            // re-projection reuses this bound node, so it must resolve again once connected
            // or a cloned block-in-inline span lays out inline (block-in-inline-append-001).
            projection.NeedsStyleResolution = true;
            return For(_engine, projection);
        }

        var clone = new LayoutNode(Node.Id, Node.TagName, Node.Text, Node.Style, Node.Href);
        foreach (var kvp in Node.Attributes) clone.Attributes[kvp.Key] = kvp.Value;
        foreach (var kvp in Node.StyleOverrides) clone.StyleOverrides[kvp.Key] = kvp.Value;
        clone.TextOverride = Node.TextOverride;
        // The computed font size is parse-time state (§15.7 resolves em chains once); without it
        // a cloned subtree falls back to resolving lengths against no base — a cloned table row
        // rendered at 128px against its 32px siblings.
        clone.ComputedFontSize = Node.ComputedFontSize;
        if (deep)
        {
            foreach (var child in Node.Children)
            {
                var childEl = JsElement.For(_engine, child);
                var childClone = childEl.cloneNode(true);
                clone.AddChild(childClone.Node);
            }
        }
        return JsElement.For(_engine, clone);
    }

    public bool contains(JsValue? other)
    {
        if (other is null || other.IsNull() || other.IsUndefined()) return false;
        var otherNode = NodeOf(_engine, other);
        // The authoritative-DOM answer: walk the other node's real ancestor chain — the
        // projection's folded representation cannot decide containment across #text children.
        var selfDom = Node.DomNode;
        var otherDom = otherNode.DomNode;
        if (selfDom is not null && otherDom is not null)
        {
            for (var n = otherDom; n is not null; n = n.Parent)
                if (ReferenceEquals(n, selfDom)) return true;
            return false;
        }
        for (var n = (LayoutNode?)otherNode; n is not null; n = n.Parent)
            if (ReferenceEquals(n, Node)) return true;
        return false;
    }

    /// <summary>node.hasChildNodes() (DOM §4.4): the DOM's child list decides — the projection
    /// folds an element's pure-text content into its own text (no #text child), so the child
    /// list alone would report false for a detached text-bearing element.</summary>
    public bool hasChildNodes() => Node.DomNode is { } dom
        ? dom.HasChildNodes
        : Node.Children.Count > 0;

    // ---- DOM §3.7 namespace lookup (in-scope namespace resolution) ----

    private const string XmlNamespaceUri = "http://www.w3.org/XML/1998/namespace";
    private const string XmlnsNamespaceUri = "http://www.w3.org/2000/xmlns/";

    /// <summary>element.lookupNamespaceURI(prefix): walk self and ancestors for an in-scope
    /// namespace binding — an intrinsic one (the xml/xmlns prefixes) or an xmlns(:prefix)
    /// attribute — then the node's own namespace when its prefix matches. Documents delegate
    /// to their document element; fragments and doctypes resolve null.</summary>
    public string? lookupNamespaceURI(JsValue? prefix)
    {
        // The DOMString? prefix conversion: undefined and null both mean the default namespace.
        var key = prefix is null || prefix.IsUndefined() || prefix.IsNull() ? null : prefix.ToString();
        if (Node.TagName is "#document-fragment" or "#document-type") return null;
        if (Node.TagName == "#document")
        {
            var element = State?.Document?.DocumentElement;
            return element is null ? null : For(_engine, State!.ForDomNode(element)).lookupNamespaceURI(prefix);
        }
        for (var node = Node; node is not null; node = node.Parent)
        {
            var value = NamespaceFor(node, key);
            if (value is not null) return value == string.Empty ? null : value;
        }
        return null;
    }

    private static string? NamespaceFor(LayoutNode node, string? prefix)
    {
        if (node.TagName.StartsWith('#')) return null;
        if (prefix is null)
        {
            // The default namespace: an xmlns attribute, or the element's own namespace when
            // the element itself carries no prefix.
            if (node.Attributes.TryGetValue("xmlns", out var xmlns)) return xmlns;
            var own = (node.DomNode as IElement)?.NamespaceUri;
            if (own is not null && (node.DomNode as IElement)?.Prefix is null) return own;
            return null;
        }
        if (prefix == "xml") return XmlNamespaceUri;
        if (prefix == "xmlns") return XmlnsNamespaceUri;
        if (node.Attributes.TryGetValue("xmlns:" + prefix, out var bound)) return bound;
        var element = node.DomNode as IElement;
        return element is { } && element.Prefix == prefix ? element.NamespaceUri : null;
    }

    /// <summary>element.isDefaultNamespace(namespace): whether the null prefix resolves to
    /// the given namespace (DOM §3.7).</summary>
    public bool isDefaultNamespace(JsValue? namespaceUri)
    {
        var ns = namespaceUri is null || namespaceUri.IsUndefined() ? null : namespaceUri.ToString();
        var resolved = lookupNamespaceURI(JsValue.Null);
        return (resolved ?? "") == (ns ?? "");
    }

    /// <summary>element.lookupPrefix(namespace): walk self and ancestors for an xmlns(:prefix)
    /// attribute or an element whose own prefix binds the namespace (DOM §3.7).</summary>
    public string? lookupPrefix(JsValue? namespaceUri)
    {
        var ns = namespaceUri is null || namespaceUri.IsUndefined() || namespaceUri.IsNull()
            ? null : namespaceUri.ToString();
        if (Node.TagName is "#document-fragment" or "#document-type") return null;
        if (Node.TagName == "#document")
        {
            var element = State?.Document?.DocumentElement;
            return element is null ? null : For(_engine, State!.ForDomNode(element)).lookupPrefix(namespaceUri);
        }
        for (var node = Node; node is not null; node = node.Parent)
        {
            if (ns is null) return null;
            if (node.TagName.StartsWith('#')) continue;
            if (ns == XmlNamespaceUri) return "xml";
            foreach (var attribute in node.Attributes)
            {
                if (!attribute.Key.StartsWith("xmlns:", StringComparison.Ordinal)) continue;
                if (attribute.Value == ns) return attribute.Key["xmlns:".Length..];
            }
            var element = node.DomNode as IElement;
            if (element is { } && element.Prefix is { } p && element.NamespaceUri == ns &&
                !node.Attributes.TryGetValue("xmlns:" + p, out _))
                return p;
        }
        return null;
    }

    // ---- node identity and equality (DOM §4.2) ----

    /// <summary>The LayoutNode a node-typed argument refers to: element wrappers carry their
    /// own node; document facades resolve to their document-rooted node; non-node values
    /// raise the WebIDL TypeError.</summary>
    internal static LayoutNode NodeOf(Engine engine, JsValue? value)
    {
        var obj = value?.ToObject();
        if (obj is JsElement element) return element.Node;
        if (obj is JsDocument document) return document.RootNode;
        throw JsErrors.Dom(engine, "TypeError", "The value is not a Node.");
    }

    /// <summary>node.isSameNode(other): the identity comparison (this === other in the DOM's
    /// terms — the same underlying node).</summary>
    public bool isSameNode(JsValue? other)
    {
        if (other is null || other.IsUndefined() || other.IsNull()) return false;
        return NodeOf(_engine, other) == Node;
    }

    // ---- DOM §4.4 compareDocumentPosition ----

    private const int PositionDisconnected = 1;
    private const int PositionPreceding = 2;
    private const int PositionFollowing = 4;
    private const int PositionContains = 8;
    private const int PositionContainedBy = 16;
    private const int PositionImplementationSpecific = 32;

    /// <summary>node.compareDocumentPosition(other) (DOM §4.4): the bitmask over real tree
    /// order — computed through the authoritative DOM whenever both sides carry one (the
    /// projection's folded text and synthetic wrappers cannot represent document order across
    /// #text children and foreign documents), the projection walk otherwise. The
    /// disconnected case carries DISCONNECTED | IMPLEMENTATION_SPECIFIC and a stable
    /// PRECEDING/FOLLOWING tie-break so repeated queries answer consistently.</summary>
    public int compareDocumentPosition(JsValue? other)
    {
        if (other is null || other.IsNull() || other.IsUndefined())
            throw JsErrors.Dom(_engine, "TypeError", "The value is not a Node.");
        if (other.ToObject() is JsDocument otherDoc && otherDoc.SourceDocument is { } otherDocNode && Node.DomNode is { } myDom)
            return ComparePositionDom(myDom, otherDocNode, Node.NodeKey, otherDoc.RootNode.NodeKey);
        var otherNode = NodeOf(_engine, other);
        if (ReferenceEquals(otherNode, Node)) return 0;
        var selfDom = Node.DomNode;
        var otherDom = otherNode.DomNode;
        if (selfDom is not null && otherDom is not null)
            return ComparePositionDom(selfDom, otherDom, Node.NodeKey, otherNode.NodeKey);
        return ComparePositionLayout(Node, otherNode);
    }

    internal static int ComparePositionDom(INode self, INode other, Guid selfKey, Guid otherKey)
    {
        var selfChain = AncestorChain(self);
        var otherChain = AncestorChain(other);
        if (!ReferenceEquals(selfChain[0], otherChain[0]))
            return PositionDisconnected | PositionImplementationSpecific |
                   (selfKey.CompareTo(otherKey) < 0 ? PositionPreceding : PositionFollowing);
        var common = 0;
        while (common < selfChain.Count && common < otherChain.Count &&
               ReferenceEquals(selfChain[common], otherChain[common])) common++;
        if (common == otherChain.Count) return PositionContains | PositionPreceding;
        if (common == selfChain.Count) return PositionContainedBy | PositionFollowing;
        // Siblings below the common ancestor: the pre-order position of the first differing
        // children decides. ChildNodes includes text and comments — real tree order.
        var selfIndex = IndexInParent(selfChain[common]);
        var otherIndex = IndexInParent(otherChain[common]);
        return selfIndex < otherIndex ? PositionFollowing : PositionPreceding;
    }

    private static int ComparePositionLayout(LayoutNode self, LayoutNode other)
    {
        var selfChain = new List<LayoutNode>();
        for (var p = (LayoutNode?)self; p is not null; p = p.Parent) selfChain.Add(p);
        selfChain.Reverse();
        var otherChain = new List<LayoutNode>();
        for (var p = (LayoutNode?)other; p is not null; p = p.Parent) otherChain.Add(p);
        otherChain.Reverse();
        if (!ReferenceEquals(selfChain[0], otherChain[0]))
            return PositionDisconnected | PositionImplementationSpecific |
                   (self.NodeKey.CompareTo(other.NodeKey) < 0 ? PositionPreceding : PositionFollowing);
        var common = 0;
        while (common < selfChain.Count && common < otherChain.Count &&
               ReferenceEquals(selfChain[common], otherChain[common])) common++;
        if (common == otherChain.Count) return PositionContains | PositionPreceding;
        if (common == selfChain.Count) return PositionContainedBy | PositionFollowing;
        var selfIndex = selfChain[common].Parent!.Children.IndexOf(selfChain[common]);
        var otherIndex = otherChain[common].Parent!.Children.IndexOf(otherChain[common]);
        return selfIndex < otherIndex ? PositionFollowing : PositionPreceding;
    }

    private static List<INode> AncestorChain(INode node)
    {
        var chain = new List<INode>();
        for (var p = (INode?)node; p is not null; p = p.Parent) chain.Add(p);
        chain.Reverse(); // root-first, self last
        return chain;
    }

    private static int IndexInParent(INode node)
    {
        var siblings = node.Parent?.ChildNodes;
        if (siblings is null) return -1;
        for (var i = 0; i < siblings.Length; i++)
            if (ReferenceEquals(siblings[i], node)) return i;
        return -1;
    }

    /// <summary>node.isEqualNode(other): deep structural equality — same type and name, equal
    /// data for character nodes, equal attribute sets, and equal child recursion (DOM §4.2).</summary>
    public bool isEqualNode(JsValue? other)
    {
        if (other is null || other.IsUndefined() || other.IsNull()) return false;
        return EqualNode(Node, NodeOf(_engine, other));
    }

    private static bool EqualNode(LayoutNode a, LayoutNode b)
    {
        if (!string.Equals(a.TagName, b.TagName, StringComparison.Ordinal)) return false;
        if (a.TagName == "#document-type")
        {
            if (!string.Equals(a.Attributes.GetValueOrDefault("_public_id"), b.Attributes.GetValueOrDefault("_public_id"), StringComparison.Ordinal) ||
                !string.Equals(a.Attributes.GetValueOrDefault("_system_id"), b.Attributes.GetValueOrDefault("_system_id"), StringComparison.Ordinal))
                return false;
        }
        if (a.TagName is "#pi" && a.Attributes.GetValueOrDefault("_pi_target") != b.Attributes.GetValueOrDefault("_pi_target"))
            return false;
        if (a.TagName is "#text" or "#cdata" or "#comment" or "#pi" &&
            !string.Equals(a.DomNode?.TextContent ?? a.TextOverride ?? a.Text,
                b.DomNode?.TextContent ?? b.TextOverride ?? b.Text, StringComparison.Ordinal))
            return false;
        if (!a.TagName.StartsWith('#'))
        {
            var aAttrs = a.Attributes.Where(kv => !kv.Key.StartsWith('_')).OrderBy(kv => kv.Key, StringComparer.Ordinal).ToArray();
            var bAttrs = b.Attributes.Where(kv => !kv.Key.StartsWith('_')).OrderBy(kv => kv.Key, StringComparer.Ordinal).ToArray();
            if (aAttrs.Length != bAttrs.Length) return false;
            for (var i = 0; i < aAttrs.Length; i++)
                if (aAttrs[i].Key != bAttrs[i].Key || aAttrs[i].Value != bAttrs[i].Value) return false;
        }
        var aChildren = a.Children;
        var bChildren = b.Children;
        if (aChildren.Count != bChildren.Count) return false;
        for (var i = 0; i < aChildren.Count; i++)
            if (!EqualNode(aChildren[i], bChildren[i])) return false;
        return true;
    }

    /// <summary>node.baseURI — the owning document's base URL (DOM §4.3).</summary>
    public string baseURI => JsEngine.For(_engine)?.DocumentBaseUrl ?? Parser.BaseUrl ?? "";

    // ---- Text.splitText (DOM §4.4) ----

    /// <summary>Text.splitText(offset): splits this text node at the offset — the node keeps
    /// the leading text, a new text node holding the remainder is inserted after (mirrored
    /// through the authoritative DOM when one exists).</summary>
    public JsElement splitText(int offset)
    {
        if (!IsCharacterData) ThrowDom("NotSupportedError", "splitText is a Text interface member.");
        var whole = DomNode?.TextContent ?? Node.TextOverride ?? Node.Text;
        if (offset < 0 || offset > whole.Length)
            ThrowDom("IndexSizeError", $"The offset {offset} is out of range for text of length {whole.Length}.");
        var tail = whole[offset..];
        SetCharacterData(whole[..offset]);
        var engine = JsEngine.For(_engine)!;
        var state = engine.DocumentState;
        LayoutNode created;
        if (state is { } && state.Document is { } document)
        {
            var dom = document.CreateTextNode(tail);
            created = state.ForDomNode(dom);
            if (DomNode is { } domNode && domNode.Parent is { } parent)
                parent.InsertBefore(dom, domNode.NextSibling);
            if (Node.Parent is { } parentLayout)
                parentLayout.Children.Insert(parentLayout.Children.IndexOf(Node) + 1, created);
        }
        else
        {
            created = new LayoutNode(null, "#text", tail, Node.Style);
            if (Node.Parent is { } parentLayout)
                parentLayout.Children.Insert(parentLayout.Children.IndexOf(Node) + 1, created);
            StyleResolver.ApplyTree(created);
        }
        if (Node.Parent is { } parentLayout2)
            MutationObserverRegistry.NotifyChildList(_engine, parentLayout2, [created], null, Node, null);
        return For(_engine, created);
    }

    /// <summary>DOM Normalizer: merges adjacent #text children and removes empty ones,
    /// keeping the AngleSharp document and the projection in sync.</summary>
    public void normalize() => NormalizeNode(Node);

    /// <summary>element.closest(selectors): the closest ancestor-or-self matching the selector
    /// (DOM §4.4.2); null when nothing matches. Selector matching runs through the ONE
    /// authoritative route — the mirror's engine for an element whose page has an authoritative
    /// DOM, the projection engine only for synthetic roots — so closest/matches/querySelector
    /// can never disagree about the same element and selector string.</summary>
    public JsElement? closest(string selectors)
    {
        if (selectors is null || selectors.Trim().Length == 0)
            ThrowDom("SyntaxError", "'closest' called on an object that does not implement interface Element.");
        if (DomNode is IElement dom)
        {
            for (var node = (IElement?)dom; node is not null; node = node.ParentElement)
            {
                try
                {
                    if (node.Matches(selectors)) return Wrap(node);
                }
                catch (Exception)
                {
                    ThrowDom("SyntaxError", $"'{selectors}' is not a valid selector.");
                }
            }
            return null;
        }
        for (var node = Node; node is not null; node = node.Parent)
        {
            if (node.TagName.StartsWith('#') && node.TagName != "#document") continue;
            try
            {
                if (SelectorEngine.Matches(node, selectors)) return For(_engine, node);
            }
            catch (Exception)
            {
                ThrowDom("SyntaxError", $"'{selectors}' is not a valid selector.");
            }
        }
        return null;
    }

    /// <summary>element.matches(selectors) (DOM §4.4) and its webkitMatchesSelector alias: the
    /// same authoritative route as closest/querySelector — the mirror's engine when one exists,
    /// the projection engine for synthetic roots — with invalid selectors raising catchable
    /// SyntaxErrors on both paths.</summary>
    public bool matches(string selectors) => MatchesSelector(selectors);

    public bool webkitMatchesSelector(string selectors) => MatchesSelector(selectors);

    private bool MatchesSelector(string selectors)
    {
        if (selectors is null || selectors.Trim().Length == 0)
            ThrowDom("SyntaxError", $"'{selectors}' is not a valid selector.");
        if (DomNode is IElement dom)
        {
            try { return dom.Matches(selectors); }
            catch (Exception) { throw JsErrors.Dom(_engine, "SyntaxError", $"'{selectors}' is not a valid selector."); }
        }
        try { return SelectorEngine.Matches(Node, selectors); }
        catch (Exception) { throw JsErrors.Dom(_engine, "SyntaxError", $"'{selectors}' is not a valid selector."); }
    }

    internal static void NormalizeNode(LayoutNode node)
    {
        foreach (var child in node.Children) NormalizeNode(child);
        for (var i = node.Children.Count - 1; i > 0; i--)
        {
            var current = node.Children[i];
            var previous = node.Children[i - 1];
            if (current.TagName != "#text" || previous.TagName != "#text") continue;
            var merged = (previous.DomNode?.TextContent ?? previous.TextOverride ?? previous.Text) +
                (current.DomNode?.TextContent ?? current.TextOverride ?? current.Text);
            if (previous.DomNode is not null) previous.DomNode.TextContent = merged;
            previous.TextOverride = merged;
            if (current.DomNode?.Parent is { } domParent) domParent.RemoveChild(current.DomNode);
            node.Children.RemoveAt(i);
        }
        for (var i = node.Children.Count - 1; i >= 0; i--)
        {
            var child = node.Children[i];
            if (child.TagName != "#text") continue;
            var value = child.DomNode?.TextContent ?? child.TextOverride ?? child.Text;
            if (value.Length != 0) continue;
            if (child.DomNode?.Parent is { } domParent) domParent.RemoveChild(child.DomNode);
            node.Children.RemoveAt(i);
        }
    }

    // ---- class list (minimal) ----
    public JsClassList classList => new(Node);

    // ---- per-interface DOMTokenList attributes (dom/lists/DOMTokenList-coverage-for-attributes):
    // the property exists — a DOMTokenList over its attribute — only where the element's interface
    // and namespace declare it, and reads undefined everywhere else.
    /// <summary>HTMLScriptElement.event/htmlFor (obsolete IDL): reflect the event/for
    /// content attributes, empty-string default (script-IDL-event-htmlfor).</summary>
    public string scriptEvent
    {
        get => Node.TagName == "SCRIPT" ? ReflectString("event") : "";
        set { if (Node.TagName == "SCRIPT") SetReflectedString("event", value); }
    }

    public string htmlForScript
    {
        get => Node.TagName == "SCRIPT" ? ReflectString("for") : "";
        set { if (Node.TagName == "SCRIPT") SetReflectedString("for", value); }
    }

    public object? relList
    {
        get
        {
            var local = localName;
            var ns = namespaceURI;
            var covered = local is "a" or "area" or "link" && (IsHtmlNamespaced
                || (ns == "http://www.w3.org/2000/svg" && local == "a"));
            return covered ? new JsClassList(Node, "rel") : JsValue.UndefinedMarker;
        }
    }

    public object? sandbox =>
        localName == "iframe" && IsHtmlNamespaced
            ? new JsClassList(Node, "sandbox") : JsValue.UndefinedMarker;

    public object? sizes =>
        localName == "link" && IsHtmlNamespaced
            ? new JsClassList(Node, "sizes") : JsValue.UndefinedMarker;

    // ---- dataset (data-* attributes) ----
    private JsDataset? _dataset;
    public JsDataset dataset => _dataset ??= new(Node);

    // ---- events ----
    /// <summary>on* IDL attribute properties (element.onload = fn). Assignment replaces the
    /// previously registered handler for the same event type, per HTML §8.1.5.2.</summary>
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
    public JsValue? onfocus { get => GetOnProperty("onfocus"); set => SetOnProperty("onfocus", value); }
    public JsValue? onblur { get => GetOnProperty("onblur"); set => SetOnProperty("onblur", value); }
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
    public JsValue? oncanplay { get => GetOnProperty("oncanplay"); set => SetOnProperty("oncanplay", value); }
    public JsValue? ondurationchange { get => GetOnProperty("ondurationchange"); set => SetOnProperty("ondurationchange", value); }
    public JsValue? onemptied { get => GetOnProperty("onemptied"); set => SetOnProperty("onemptied", value); }
    public JsValue? onended { get => GetOnProperty("onended"); set => SetOnProperty("onended", value); }
    public JsValue? onloadeddata { get => GetOnProperty("onloadeddata"); set => SetOnProperty("onloadeddata", value); }
    public JsValue? onloadedmetadata { get => GetOnProperty("onloadedmetadata"); set => SetOnProperty("onloadedmetadata", value); }
    public JsValue? onloadstart { get => GetOnProperty("onloadstart"); set => SetOnProperty("onloadstart", value); }
    public JsValue? onpause { get => GetOnProperty("onpause"); set => SetOnProperty("onpause", value); }
    public JsValue? onplay { get => GetOnProperty("onplay"); set => SetOnProperty("onplay", value); }
    public JsValue? onplaying { get => GetOnProperty("onplaying"); set => SetOnProperty("onplaying", value); }
    public JsValue? onprogress { get => GetOnProperty("onprogress"); set => SetOnProperty("onprogress", value); }
    public JsValue? onratechange { get => GetOnProperty("onratechange"); set => SetOnProperty("onratechange", value); }
    public JsValue? onseeked { get => GetOnProperty("onseeked"); set => SetOnProperty("onseeked", value); }
    public JsValue? onseeking { get => GetOnProperty("onseeking"); set => SetOnProperty("onseeking", value); }
    public JsValue? onstalled { get => GetOnProperty("onstalled"); set => SetOnProperty("onstalled", value); }
    public JsValue? onsuspend { get => GetOnProperty("onsuspend"); set => SetOnProperty("onsuspend", value); }
    public JsValue? ontimeupdate { get => GetOnProperty("ontimeupdate"); set => SetOnProperty("ontimeupdate", value); }
    public JsValue? onvolumechange { get => GetOnProperty("onvolumechange"); set => SetOnProperty("onvolumechange", value); }
    public JsValue? onwaiting { get => GetOnProperty("onwaiting"); set => SetOnProperty("onwaiting", value); }
    public JsValue? ontoggle { get => GetOnProperty("ontoggle"); set => SetOnProperty("ontoggle", value); }
    public JsValue? onunload { get => GetOnProperty("onunload"); set => SetOnProperty("onunload", value); }
    public JsValue? onhashchange { get => GetOnProperty("onhashchange"); set => SetOnProperty("onhashchange", value); }
    public JsValue? onmessage { get => GetOnProperty("onmessage"); set => SetOnProperty("onmessage", value); }
    public JsValue? ononline { get => GetOnProperty("ononline"); set => SetOnProperty("ononline", value); }
    public JsValue? onoffline { get => GetOnProperty("onoffline"); set => SetOnProperty("onoffline", value); }
    public JsValue? onpopstate { get => GetOnProperty("onpopstate"); set => SetOnProperty("onpopstate", value); }
    public JsValue? onstorage { get => GetOnProperty("onstorage"); set => SetOnProperty("onstorage", value); }
    public JsValue? onpagehide { get => GetOnProperty("onpagehide"); set => SetOnProperty("onpagehide", value); }
    public JsValue? onpageshow { get => GetOnProperty("onpageshow"); set => SetOnProperty("onpageshow", value); }
    public JsValue? onafterprint { get => GetOnProperty("onafterprint"); set => SetOnProperty("onafterprint", value); }
    public JsValue? onbeforeprint { get => GetOnProperty("onbeforeprint"); set => SetOnProperty("onbeforeprint", value); }
    public JsValue? onbeforeunload { get => GetOnProperty("onbeforeunload"); set => SetOnProperty("onbeforeunload", value); }
    public JsValue? onundo { get => GetOnProperty("onundo"); set => SetOnProperty("onundo", value); }
    public JsValue? onredo { get => GetOnProperty("onredo"); set => SetOnProperty("onredo", value); }
    // PR-S5-13: drag-and-drop event handler IDL attributes (HTML 5.0 §7.7)
    public JsValue? ondragstart { get => GetOnProperty("ondragstart"); set => SetOnProperty("ondragstart", value); }
    public JsValue? ondrag { get => GetOnProperty("ondrag"); set => SetOnProperty("ondrag", value); }
    public JsValue? ondragenter { get => GetOnProperty("ondragenter"); set => SetOnProperty("ondragenter", value); }
    public JsValue? ondragleave { get => GetOnProperty("ondragleave"); set => SetOnProperty("ondragleave", value); }
    public JsValue? ondragover { get => GetOnProperty("ondragover"); set => SetOnProperty("ondragover", value); }
    public JsValue? ondrop { get => GetOnProperty("ondrop"); set => SetOnProperty("ondrop", value); }
    public JsValue? ondragend { get => GetOnProperty("ondragend"); set => SetOnProperty("ondragend", value); }

    /// <summary>PR-S5-13/S5-15: HTMLElement.draggable — enumerated IDL attribute
    /// (HTML 5.0 §7.7.2). Keywords "true"/"false"; "auto" is both a keyword and the
    /// invalid value default. The auto state maps to IDL true for img and a-with-href
    /// (default-draggable elements), false otherwise. Fixed per PR-S5-15: invalid/auto
    /// values on img/a were returning false instead of the auto-state default.</summary>
    public bool draggable
    {
        get
        {
            var attr = Node.Attributes.GetValueOrDefault("draggable");
            if (attr is not null)
            {
                if (string.Equals(attr, "true", StringComparison.OrdinalIgnoreCase)) return true;
                if (string.Equals(attr, "false", StringComparison.OrdinalIgnoreCase)) return false;
                // "auto" keyword or any invalid value → auto state (fall through)
            }
            // auto state (absent, "auto", or invalid value): img and a-with-href are
            // default-draggable per HTML 5.0 §7.7.2
            return Node.TagName == "IMG" || (Node.TagName == "A" && Node.Attributes.ContainsKey("href"));
        }
        set => setAttribute("draggable", value ? "true" : "false");
    }

    /// <summary>PR-S5-15(c): HTMLElement.title — reflects the title content attribute
    /// (HTML 5.0 §7.5.1). Was entirely absent from JsElement, so el.title read undefined
    /// on all elements (draggable_attribute.html asserts title reflection on many tags).</summary>
    public string title
    {
        get => Node.Attributes.GetValueOrDefault("title", string.Empty);
        set
        {
            var old = Node.Attributes.GetValueOrDefault("title");
            Node.Attributes["title"] = value;
            OnAttributeChanged(Node, "title", old);
        }
    }

    internal JsValue? GetOnProperty(string name) =>
        Node.OnProperties?.TryGetValue(name, out var handler) == true ? handler : null;

    internal void SetOnProperty(string name, JsValue? value)
    {
        Node.OnProperties ??= [];
        if (Node.OnProperties.Remove(name, out var previous) && previous is not null)
            Node.EventListeners.RemoveAll(e => ReferenceEquals(e.Handler, previous));
        // A function stores as-is (the getter returns the same object); null, undefined and
        // the empty string remove the handler; any other string compiles into a function
        // taking the event (HTML §8.1.6 event handler processing).
        if (value is null || value.IsUndefined() || value.IsNull()
            || (value.IsString() && value.AsString().Length == 0)) return;
        var handler = value;
        if (value.IsString())
            handler = _engine.Evaluate("(function (event) {\n" + value.AsString() + "\n})");
        Node.OnProperties[name] = handler;
        Node.EventListeners.Add(new EventListenerEntry(name[2..], handler, null, Capture: false));
    }

    public void addEventListener(string type, JsValue? handler, JsValue? options = null)
    {
        var (capture, once) = EventDispatcher.ParseListenerOptions(options, readOnce: true);
        if (handler is null || handler.IsUndefined() || handler.IsNull()) return;
        // Event types are case-sensitive (DOM §2.7) — "DOMContentLoaded" must not be folded.
        if (Node.EventListeners.Any(l => l.EventType == type && l.Capture == capture && Equals(l.Handler, handler))) return;
        Node.EventListeners.Add(new EventListenerEntry(type, handler, null, capture, once));
    }

    public void removeEventListener(string type, JsValue? handler, JsValue? options = null)
    {
        var (capture, _) = EventDispatcher.ParseListenerOptions(options, readOnce: false);
        if (handler is null || handler.IsUndefined() || handler.IsNull()) return;
        Node.EventListeners.RemoveAll(l =>
            l.EventType == type && l.Capture == capture && Equals(l.Handler, handler));
    }

    // ---- dispatchEvent ----
    public bool dispatchEvent(JsEvent? evt = null)
    {
        if (evt is null)
            throw JsErrors.Native("TypeError",
                "Failed to execute 'dispatchEvent': parameter 1 is not of type 'Event'.");
        if (!evt.Initialized)
            throw JsErrors.Dom("InvalidStateError",
                "Failed to execute 'dispatchEvent': The event provided is uninitialized.");
        evt.isTrusted = false;
        evt.target = this;
        if (JsEngine.For(_engine) is { } engine)
            EventDispatcher.DispatchEvent(Node, evt, engine);
        return !evt.DefaultPrevented;
    }

    // ---- click ----
    public void click()
    {
        var evt = new JsEvent();
        evt.Init("click", true, true);
        evt.target = this;
        if (JsEngine.For(_engine) is { } engine) DispatchClick(evt, engine);
    }

    /// <summary>Dispatches a click, from script or from the mouse, with the checkbox and radio
    /// activation around it. An input's legacy-pre-activation behavior (HTML §4.10.5.3) runs BEFORE
    /// the event is dispatched, so a listener reads the new state (inline-formatting-context-010b);
    /// a canceled event puts the old state back. Returns whether a listener handled the event.</summary>
    internal bool DispatchClick(JsEvent evt, JsEngine engine)
    {
        var changed = PreActivate();
        var handled = EventDispatcher.DispatchEvent(Node, evt, engine);
        if (evt.defaultPrevented)
            foreach (var (key, old) in changed) FormState.SetChecked(key, old);
        return handled;
    }

    /// <summary>Applies the click's new checkedness and lists the controls it changed with their old state.</summary>
    private List<(Guid Key, bool Old)> PreActivate()
    {
        var changed = new List<(Guid Key, bool Old)>();
        void Set(LayoutNode n, bool value)
        {
            if (CurrentChecked(n) == value) return;
            FormState.SetChecked(n.NodeKey, value);
            changed.Add((n.NodeKey, !value));
        }

        if (Node.Attributes.ContainsKey("disabled")) return changed;
        switch (InputType)
        {
            case "checkbox":
                Set(Node, !CurrentChecked(Node));
                break;
            case "radio":
                foreach (var other in OtherRadiosInGroup()) Set(other, false);
                Set(Node, true);
                break;
        }
        return changed;
    }

    /// <summary>A control's checkedness with its default counted even when nothing has read it yet. A
    /// control without a default is left alone, so its checked attribute still works if set later.</summary>
    private static bool CurrentChecked(LayoutNode n) => n.Attributes.ContainsKey("checked")
        ? FormState.IsChecked(n.NodeKey, defaultChecked: true)
        : FormState.CheckedBoxes.Contains(n.NodeKey);

    /// <summary>The other radios in this radio's group (HTML §4.10.5.1.16): same non-empty name and
    /// same form owner, discovered dynamically so removal/insertion is reflected immediately.</summary>
    private IEnumerable<LayoutNode> OtherRadiosInGroup()
    {
        var name = Node.Attributes.GetValueOrDefault("name", "");
        if (name.Length == 0) yield break;
        var formOwner = FormValidation.FindFormOwner(ProjectedNode);
        var root = Node;
        while (root.Parent is not null) root = root.Parent;
        foreach (var n in DescendantsOf(root))
        {
            if (n.TagName != "INPUT" || ReferenceEquals(n, Node)) continue;
            if (!string.Equals(n.Attributes.GetValueOrDefault("type", "text"), "radio",
                    StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.Equals(n.Attributes.GetValueOrDefault("name", ""), name,
                    StringComparison.Ordinal)) continue;
            if (ReferenceEquals(FormValidation.FindFormOwner(n), formOwner)) yield return n;
        }
    }

    // ---- querySelector on element / DocumentFragment (ParentNode) ----
    /// <summary>The first match that belongs to the page: 'style' finds the engine's own sheets first.</summary>
    internal static IElement? FirstMatch(Engine engine, IParentNode parent, string selector) =>
        parent.QuerySelector(selector) is { } first && IsOriginSheet(engine, first)
            ? parent.QuerySelectorAll(selector).FirstOrDefault(e => !IsOriginSheet(engine, e))
            : parent.QuerySelector(selector);

    public JsElement? querySelector(string selector) => DomNode is IParentNode parent
        ? FirstMatch(_engine, parent, selector) is { } found ? Wrap(found) : null
        : SelectorEngine.QuerySelector(Node, selector, _engine);

    public JsNodeList querySelectorAll(string selector)
    {
        var snapshot = DomNode is IParentNode parent
            ? parent.QuerySelectorAll(selector).Where(e => !IsOriginSheet(_engine, e)).Select(Wrap).ToArray()
            : SelectorEngine.QuerySelectorAll(Node, selector, _engine);
        return new JsNodeList(() => snapshot);
    }

    public JsHtmlCollection getElementsByTagName(string tagName)
    {
        var tag = tagName.ToUpperInvariant();
        return new JsHtmlCollection(() => DomNode is IElement element
            ? element.QuerySelectorAll("*").Where(e => TagNameMatches(e, tagName)
                    && !IsOriginSheet(_engine, e))
                .Select(Wrap).ToArray()
            : FindAll(Node, n => tag == "*" || n.TagName == tag)
                .Select(n => For(_engine, n)).ToArray());
    }

    public JsHtmlCollection getElementsByTagNameNS(string? namespaceURI, string localName)
    {
        return new JsHtmlCollection(() => DomNode is IElement element
            ? element.QuerySelectorAll("*").Where(e => MatchesNamespace(e, namespaceURI)
                && (localName == "*" || e.LocalName == localName)
                && !IsOriginSheet(_engine, e)).Select(Wrap).ToArray()
            : FindAll(Node, n => !n.TagName.StartsWith('#')
                && MatchesNamespace(n.DomNode, namespaceURI)
                && (localName == "*" || NodeLocalName(n) == localName))
                .Select(n => For(_engine, n)).ToArray());
    }

    /// <summary>getElementsByTagNameNS namespace match: "*" is any namespace; null (or empty, per
    /// the DOM's DOMString→nullable conversion) matches only elements in no namespace. Note the
    /// empty string is not the wildcard — an empty namespace never matches the XHTML elements.
    /// Shared with the document-level collection (JsDocument.getElementsByTagNameNS).</summary>
    internal static bool MatchesNamespace(INode? node, string? namespaceURI) => node as IElement is not { } element
        ? namespaceURI is null or "*"
        : namespaceURI == "*" || element.NamespaceUri == (namespaceURI.Length == 0 ? null : namespaceURI);

    /// <summary>DOM §4.2 getElementsByTagName match: an HTML-namespace element matches when its
    /// qualified name equals the ASCII-lowercased search (case.js: createElementNS'd SVG and
    /// foreign elements in an HTML document match their name VERBATIM, while HTML elements
    /// match any case); other namespaces compare exactly. "*" matches everything.</summary>
    internal static bool TagNameMatches(IElement element, string search)
    {
        if (search == "*") return true;
        var qualified = element.Prefix is { } prefix ? prefix + ":" + element.LocalName : element.LocalName;
        if (element.NamespaceUri == "http://www.w3.org/1999/xhtml")
            return qualified == AsciiLower(search);
        return qualified == search;
    }

    internal static string NodeLocalName(LayoutNode node) => (node.DomNode as IElement)?.LocalName
        ?? node.TagName.ToLowerInvariant();

    public JsHtmlCollection getElementsByClassName(string classNames)
    {
        var classes = DomWhitespace.Split(classNames);
        return new JsHtmlCollection(() => DomNode is IElement element
            ? element.QuerySelectorAll("*").Where(e => classes.All(c =>
                DomWhitespace.Split(e.GetAttribute("class") ?? "").Contains(c))
                && !IsOriginSheet(_engine, e))
                .Select(Wrap).ToArray()
            : FindAll(Node, n =>
        {
            var nodeClasses = DomWhitespace.Split(n.Attributes.GetValueOrDefault("class", ""));
            return classes.All(c => nodeClasses.Contains(c));
        }).Select(n => For(_engine, n)).ToArray());
    }

    // ---- canvas ----
    private JsCanvasContext2D? _canvasCtx;

    /// <summary>Current canvas bitmap dimensions from the content attributes (defaults 300×150,
    /// HTML 5.0 §4.11.4). Read fresh on every call: the attributes can change after a context
    /// exists, and serialization must see the current values (WPT toBlob.null sets width/height
    /// between calls).</summary>
    private (int W, int H) CanvasDimensions()
    {
        var w = int.TryParse(Node.Attributes.GetValueOrDefault("width", "300"), out var wv) ? wv : 300;
        var h = int.TryParse(Node.Attributes.GetValueOrDefault("height", "150"), out var hv) ? hv : 150;
        return (w, h);
    }

    public object? getContext(string contextType, JsValue? options = null)
    {
        if (Node.TagName != "CANVAS") return null;
        if (contextType == "2d")
        {
            // WebIDL dictionary conversion runs on EVERY call, including cache hits — WPT
            // 2d-getcontext-options asserts the member read order on creation and on caching.
            var settings = Media.CanvasScriptTypes.ReadContextOptions(options);
            if (_canvasCtx == null)
            {
                var (w, h) = CanvasDimensions();
                _canvasCtx = new JsCanvasContext2D(Node, w, h, settings);
            }
            return _canvasCtx;
        }
        return null;
    }

    /// <summary>HTMLCanvasElement.toDataURL(type, quality) (§4.11.4.2). quality is WebIDL `any`:
    /// only a number in [0,1] is honored, anything else uses the default. A zero dimension
    /// serializes as exactly "data:,"; an unsupported type falls back to image/png. Known limit:
    /// if the width/height attributes changed after the context was created, the backing bitmap
    /// is not yet reset (the attribute-change hook is a follow-on), so the serialized pixels can
    /// be stale while the dimensions are current.</summary>
    public string toDataURL(string? type = null, JsValue? quality = null)
    {
        if (Node.TagName != "CANVAS") return "data:,";
        var (w, h) = CanvasDimensions();
        return Media.CanvasSerialization.ToDataUrl(_canvasCtx?.Bitmap, w, h, type,
            Media.CanvasScriptTypes.QualityFromJsValue(quality));
    }

    /// <summary>HTMLCanvasElement.toBlob(callback, type, quality) (§4.11.4.2): the callback runs
    /// asynchronously (queued macrotask — WPT toBlob.null asserts it is not called synchronously)
    /// with a Blob of the serialized bitmap, or null when a dimension is zero. Known limit: JsBlob
    /// is string-backed (File API model), so the bytes ride as a Latin-1 string — content is
    /// lossless as text but a byte-exact .size needs a binary-backed Blob from the File API owner.</summary>
    public void toBlob(JsValue callback, string? type = null, JsValue? quality = null)
    {
        if (Node.TagName != "CANVAS") return;
        if (callback.IsNull() || callback.IsUndefined()) return; // FileCallback? — null delivers nothing
        if (JsEngine.For(_engine) is not { } eng) return;
        var (w, h) = CanvasDimensions();
        var bytes = Media.CanvasSerialization.Encode(_canvasCtx?.Bitmap, w, h, type,
            Media.CanvasScriptTypes.QualityFromJsValue(quality));
        var mime = Media.CanvasSerialization.MimeForType(type);
        eng.EnqueueMacrotask(() =>
        {
            JsValue arg = bytes is null
                ? JsValue.Null
                : JsValue.FromObject(eng.RawEngine, new JsBlob(ToLatin1(bytes), mime));
            eng.RawEngine.Invoke(callback, arg);
        });
    }

    private static string ToLatin1(byte[] bytes)
    {
        var chars = new char[bytes.Length];
        for (var i = 0; i < bytes.Length; i++) chars[i] = (char)bytes[i];
        return new string(chars);
    }

    /// <summary>HTMLCanvasElement.width — the numeric reflection of the width content attribute
    /// (§4.11.4: "The width and height IDL attributes must reflect the respective content
    /// attributes of the same name, with the same defaults"). CANVAS-gated host property; the
    /// JS prototype shim in the S3 patch (s8-b2-canvas-globals) forwards
    /// HTMLCanvasElement.prototype.width here. The distinct host name is deliberate: a C#
    /// `width` member would shadow the marquee/frameset prototype shims on other tags.</summary>
    public long canvasWidth
    {
        get => Node.TagName == "CANVAS" ? CanvasDimensions().W : 0;
        set { if (Node.TagName == "CANVAS") SetReflectedString("width", value.ToString()); }
    }

    /// <summary>HTMLCanvasElement.height — see canvasWidth.</summary>
    public long canvasHeight
    {
        get => Node.TagName == "CANVAS" ? CanvasDimensions().H : 0;
        set { if (Node.TagName == "CANVAS") SetReflectedString("height", value.ToString()); }
    }

    // ---- geometry (Phase 7) ----
    // Querying geometry forces layout so the boxes reflect the current DOM/styles
    // (matches browser forced-reflow; required for headless geometry reads).
    private void EnsureLayout() => JsEngine.For(_engine)?.EnsureLayout();

    public JsBoundingClientRect getBoundingClientRect() { EnsureLayout(); return new(Node); }

    /// <summary>Fragment list for getClientRects(): this box model has one border-box rect per
    /// element (no inline fragmentation yet), which is what the length and [0] reads expect.</summary>
    public JsBoundingClientRect[] getClientRects() { EnsureLayout(); return [new(Node)]; }

    /// <summary>scrollIntoView (§3.4.3): scrolls the document viewport until the element is in
    /// view. Alignment options are accepted and honored as "nearest" (the only mode this
    /// viewport model implements).</summary>
    public void scrollIntoView(object? options = null)
    {
        EnsureLayout();
        JsEngine.For(_engine)?.ScrollIntoView(Node);
    }

    public double offsetWidth { get { EnsureLayout(); return Node.Box.BorderBox.Width; } }
    public double offsetHeight { get { EnsureLayout(); return Node.Box.BorderBox.Height; } }

    /// <summary>The offsetParent (CSSOM View §10, offsetParent attributes): null for the root
    /// element, the body element itself and a fixed-positioned box (its containing block is the
    /// viewport, so nothing owns its position); otherwise the nearest ancestor whose computed
    /// 'position' is not 'static' — a positioned INLINE ancestor included
    /// (adjacent-to-relpos-inline-*: the check-layout script reads offsetParent.style) —
    /// falling back to the body element, which browsers return for an unpositioned chain.</summary>
    public JsElement? offsetParent
    {
        get
        {
            EnsureLayout();
            if (Node.TagName is "HTML" or "BODY" || Node.GetPosition() == PositionType.Fixed)
                return null;
            for (var a = Node.Parent; a is not null; a = a.Parent)
            {
                if (a.TagName is "BODY" or "HTML") return For(_engine, a);
                if (a.GetPosition() != PositionType.Static) return For(_engine, a);
            }
            return null;
        }
    }

    // offsetLeft/offsetTop report the BORDER edge of the box (the CSSOM View convention — the
    // same edge offsetWidth/offsetHeight span), not the margin edge: an element whose margins
    // push it right reads at its border-box left, so 'html { width: 100px; margin-left: auto }'
    // reports innerWidth - 100, not 0 (auto-margins-root-element). The origin is the
    // offsetParent's PADDING edge — the browsers' interoperable reading (inline-static-position-
    // 001's check-layout expects the relative div's inner border: 12345's 50px span reads 50,
    // not the page-absolute 59). A fixed box has no offset parent: its origin is the viewport.
    public double offsetLeft
    {
        get
        {
            EnsureLayout();
            var parent = offsetParent;
            return parent is null ? Node.Box.BorderBox.Left
                : Node.Box.BorderBox.Left - parent.Node.Box.PaddingBox.Left;
        }
    }
    public double offsetTop
    {
        get
        {
            EnsureLayout();
            var parent = offsetParent;
            return parent is null ? Node.Box.BorderBox.Top
                : Node.Box.BorderBox.Top - parent.Node.Box.PaddingBox.Top;
        }
    }
    public double clientWidth { get { EnsureLayout(); return Node.Box.ContentBox.Width; } }
    public double clientHeight { get { EnsureLayout(); return Node.Box.ContentBox.Height; } }
    // Element scroll offsets (§11.1.1): reads/writes go through the layout's scroll state so
    // script-initiated scrolling moves the paint (the live window repaints on its next frame;
    // the headless harness draws after the script runs). A box without a scroll state has
    // nothing to scroll — the offsets read 0, matching a non-scrollable element.
    public double scrollTop
    {
        get { EnsureLayout(); return Node.ScrollState?.ScrollY ?? 0; }
        set { EnsureLayout(); Node.ScrollState?.ScrollTo((float)value); }
    }
    public double scrollLeft
    {
        get { EnsureLayout(); return Node.ScrollState?.ScrollX ?? 0; }
        set { EnsureLayout(); Node.ScrollState?.ScrollXTo((float)value); }
    }
    public double scrollWidth { get { EnsureLayout(); return Node.ScrollState?.ContentWidth ?? Node.Box.ContentBox.Width; } }
    public double scrollHeight { get { EnsureLayout(); return Node.ScrollState?.ContentHeight ?? Node.Box.ContentBox.Height; } }

    // ---- helpers ----
    private static List<LayoutNode> FindAll(LayoutNode node, Func<LayoutNode, bool> predicate)
    {
        var results = new List<LayoutNode>();
        var stack = new Stack<LayoutNode>();
        var visited = new HashSet<LayoutNode>(ReferenceEqualityComparer.Instance);
        for (int i = node.Children.Count - 1; i >= 0; i--)
            stack.Push(node.Children[i]);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (!visited.Add(n)) continue;
            if (predicate(n)) results.Add(n);
            for (int i = n.Children.Count - 1; i >= 0; i--)
                stack.Push(n.Children[i]);
        }
        return results;
    }
}

/// <summary>DOMTokenList API over one attribute — classList (the "class" attribute) and the
/// per-interface token lists (relList, htmlFor, sandbox, sizes). The stringifier and the value
/// getter reflect the attribute verbatim; only a mutation rewrites it as the ordered-set
/// serialization (dom/lists/DOMTokenList-stringifier).</summary>
public class JsClassList
{
    private readonly LayoutNode _node;
    private readonly string _attribute;

    public JsClassList(LayoutNode node) : this(node, "class") { }
    public JsClassList(LayoutNode node, string attribute) => (_node, _attribute) = (node, attribute);

    private string[] GetClasses() => DomWhitespace.Split(_node.Attributes.GetValueOrDefault(_attribute, ""))
        .Distinct().ToArray();
    private void SetClasses(IEnumerable<string> classes)
    {
        var hasTransitions = _node.TransitionSpecs.Count > 0;
        if (hasTransitions) Lite.Animation.AnimationEngine.SnapshotForTransition(_node);
        var old = _node.Attributes.GetValueOrDefault(_attribute);
        _node.Attributes[_attribute] = string.Join(" ", classes);
        // Same path as setAttribute: fallbacks, dependents and the MutationRecord.
        JsElement.OnAttributeChanged(_node, _attribute, old);
        if (hasTransitions) Lite.Animation.AnimationEngine.DetectAndStartTransitions(_node);
    }

    /// <summary>The stringifier and the value getter: the attribute verbatim, empty when absent.</summary>
    public string toString() => _node.Attributes.GetValueOrDefault(_attribute, "");
    public string value
    {
        get => toString();
        set => SetClasses(DomWhitespace.Split(value));
    }

    public void add(string cls)
    {
        var classes = GetClasses().ToList();
        if (!classes.Contains(cls)) { classes.Add(cls); SetClasses(classes); }
    }
    public void remove(string cls)
    {
        var classes = GetClasses().ToList();
        classes.Remove(cls);
        SetClasses(classes);
    }
    public bool contains(string cls) => GetClasses().Contains(cls);
    public bool toggle(string cls)
    {
        if (contains(cls)) { remove(cls); return false; }
        add(cls);
        return true;
    }
    public int length => GetClasses().Length;

    /// <summary>Indexed token access so the collection proxy exposes the supported indices.</summary>
    public string? this[int index]
    {
        get
        {
            var classes = GetClasses();
            return index >= 0 && index < classes.Length ? classes[index] : null;
        }
    }
    public string? item(int index) => this[index];
}

/// <summary>Proxy target for element.dataset — maps data-* attributes to camelCase properties
/// (HTML §2.7.3 DOMStringMap). Property access, deletion and enumeration are implemented by a
/// JS proxy in <see cref="Runtime.QuickJsInterop"/>; this class supplies the underlying lookups.</summary>
public class JsDataset
{
    private readonly LayoutNode _node;
    public JsDataset(LayoutNode node) => _node = node;

    /// <summary>Gets a data-* attribute value by camelCase key.</summary>
    public string? get(string key)
    {
        var attrName = "data-" + CamelToKebab(key);
        return _node.Attributes.GetValueOrDefault(attrName);
    }

    /// <summary>Sets a data-* attribute value by camelCase key.</summary>
    public void set(string key, string value)
    {
        var attrName = "data-" + CamelToKebab(key);
        _node.Attributes[attrName] = value;
    }

    /// <summary>Removes the data-* attribute for a camelCase key (delete dataset.key).</summary>
    public void remove(string key) => _node.Attributes.Remove("data-" + CamelToKebab(key));

    /// <summary>Whether a data-* attribute exists for the camelCase key — presence, not a
    /// non-empty value: a valueless <c>data-date-of-birth</c> is still a supported name.</summary>
    public bool has(string key) => _node.Attributes.ContainsKey("data-" + CamelToKebab(key));

    /// <summary>CamelCase property names of every data-* attribute, in attribute order. The bare
    /// "data-" attribute (empty name) and trailing-hyphen forms are supported names too.</summary>
    public string[] keys() => _node.Attributes.Keys
        .Where(k => k.StartsWith("data-", StringComparison.Ordinal))
        .Select(k => KebabToCamel(k[5..])).ToArray();

    private static string CamelToKebab(string s)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var c in s)
        {
            if (char.IsUpper(c)) { sb.Append('-'); sb.Append(char.ToLowerInvariant(c)); }
            else sb.Append(c);
        }
        return sb.ToString();
    }

    internal static string KebabToCamel(string attribute)
    {
        // HTML §2.7.3 named-access conversion: a '-' followed by a lowercase ASCII letter
        // uppercases the letter; any other '-' (a trailing one, say, from data-id-) stays.
        var sb = new System.Text.StringBuilder();
        for (var i = 0; i < attribute.Length; i++)
        {
            var c = attribute[i];
            if (c == '-' && i + 1 < attribute.Length && AsciiChar.IsLetterLower(attribute[i + 1]))
                sb.Append(char.ToUpperInvariant(attribute[++i]));
            else
                sb.Append(c);
        }
        return sb.ToString();
    }
}

/// <summary>DOMRect returned by getBoundingClientRect().</summary>
public class JsBoundingClientRect
{
    public JsBoundingClientRect(LayoutNode node)
    {
        // CSSOM View §6: an inline's rect unions its non-empty fragments, including the blocks
        // a §9.2.1.1 split hoisted out of it (block-in-inline-client-rects-001).
        var box = Lite.Layout.Viewport.BorderBoxForClientRects(node);
        top = box.Top;
        left = box.Left;
        width = box.Width;
        height = box.Height;
        right = left + width;
        bottom = top + height;
        x = left;
        y = top;
    }
    public double x { get; }
    public double y { get; }
    public double top { get; }
    public double left { get; }
    public double width { get; }
    public double height { get; }
    public double right { get; }
    public double bottom { get; }
}
