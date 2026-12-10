using AngleSharp.Dom;
using Lite.Models;
using Lite.Scripting.Runtime;

namespace Lite.Scripting.Dom;

/// <summary>DOM §4.5 DOMImplementation: createDocumentType/createDocument/createHTMLDocument and
/// hasFeature. The created documents are real AngleSharp documents, each exposed through its own
/// JsDocument facade over that document's root element; their nodes are ordinary wrappers, so
/// element creation, selectors and mutations behave as they do on the page document.</summary>
public class JsDomImplementation
{
    private readonly Engine _engine;
    private readonly IDocument? _document;
    internal JsDomImplementation(Engine engine, IDocument? document)
    {
        _engine = engine;
        _document = document;
    }

    private DocumentState? State => JsEngine.For(_engine)?.DocumentState;

    /// <summary>hasFeature is the legacy compatibility alias: every query answers true
    /// (DOM §4.5 keeps the method and always returns true).</summary>
    public bool hasFeature(string feature, string version) => true;

    /// <summary>DOM §4.5 createDocumentType: a DocumentType node owned by this document, with
    /// NO qualified-name validation (the DOM4 letter dropped it — ("", "", "") is legal) and
    /// WebIDL DOMString conversion (null → "null") on every argument.</summary>
    public object? createDocumentType(string qualifiedName, string publicId, string systemId)
    {
        if (_document is not { } document) return null;
        return Wrap(document.Implementation.CreateDocumentType(
            qualifiedName ?? "null", publicId ?? "null", systemId ?? "null"));
    }

    /// <summary>DOM §4.5 createDocument: a new XML-typed document in the given namespace whose
    /// document element is <paramref name="qualifiedName"/> (null or the empty string creates
    /// no root). The qualified name validates by the createElementNS rules (catchable
    /// InvalidCharacterError/NamespaceError); a doctype argument is adopted into the created
    /// document, so the wrapper's ownerDocument (and doc.doctype identity) follow it.</summary>
    public object? createDocument(string? namespaceUri, string? qualifiedName, JsValue? doctype = null)
    {
        if (_document is not { } document) return null;
        if (qualifiedName is not null && qualifiedName.Length > 0 && JsEngine.For(_engine) is { } engine)
            engine.DocumentFacade.ValidateNamespaceQualifiedName(namespaceUri, qualifiedName);
        var adopted = WebIdlDocumentType(doctype);
        var created = document.Implementation.CreateDocument(
            namespaceUri, qualifiedName, adopted as IDocumentType);
        return Facade(created);
    }

    /// <summary>The WebIDL DocumentType? argument: null/undefined pass through as null; any
    /// other non-DocumentType value raises the catchable TypeError (createDocument(…, false)
    /// must throw, not silently drop the doctype).</summary>
    private object? WebIdlDocumentType(JsValue? value)
    {
        if (value is null || value.IsNull() || value.IsUndefined()) return null;
        if (value.ToObject() is JsElement element && element.Node.TagName == "#document-type")
            return element.Node.DomNode;
        throw JsErrors.Dom(_engine, "TypeError", "The doctype argument is not a DocumentType.");
    }

    /// <summary>DOM §4.5 createHTMLDocument: an HTML document with a title, head and body.</summary>
    public object? createHTMLDocument(JsValue? title = null)
    {
        if (_document is not { } document) return null;
        string? titleStr = title is null || title.IsUndefined() ? null : TypeConverter.ToString(title);
        return Facade(document.Implementation.CreateHtmlDocument(titleStr));
    }

    private JsDocument Facade(IDocument created) => WrapDocument(_engine, created);

    internal static JsDocument WrapDocument(Engine engine, IDocument created)
    {
        var jsEngine = JsEngine.For(engine)
            ?? throw new InvalidOperationException("The engine is not registered.");
        var state = jsEngine.DocumentState
            ?? throw new InvalidOperationException("The implementation is not bound to a document state.");
        // createDocument / DOMParser may create a document with no document element: the facade
        // still needs a rendering root, so a detached one over the engine root's style is used.
        var root = created.DocumentElement is { } element
            ? state.ForDomNode(element)
            : new LayoutNode(null, "HTML", string.Empty, jsEngine.DocumentFacade.RootNode.Style);
        return jsEngine.RegisterFacade(created, new JsDocument(engine, root, created));
    }

    /// <summary>The `new Document()` factory (DOM §3.5's create-a-Document): an XML document
    /// (application/xml) with no doctype and no document element, URL about:blank. Created from
    /// the source document's implementation, so the created document is a real AngleSharp
    /// document whose nodes are ordinary wrappers; the facade is a <see cref="JsStandaloneDocument"/>
    /// so the Web IDL brand reads Document, not HTMLDocument.</summary>
    internal static JsStandaloneDocument NewStandaloneDocument(Engine engine)
    {
        var jsEngine = JsEngine.For(engine)
            ?? throw new InvalidOperationException("The engine is not registered.");
        var state = jsEngine.DocumentState
            ?? throw new InvalidOperationException("The engine has no document state.");
        var created = state.Document.Implementation.CreateDocument(null, "", null);
        var root = created.DocumentElement is { } element
            ? state.ForDomNode(element)
            : new LayoutNode(null, "HTML", string.Empty, jsEngine.DocumentFacade.RootNode.Style);
        return (JsStandaloneDocument)jsEngine.RegisterFacade(created, new JsStandaloneDocument(engine, root, created));
    }

    private object? Wrap(INode node) => State is { } state ? JsElement.For(_engine, state.ForDomNode(node)) : null;
}
