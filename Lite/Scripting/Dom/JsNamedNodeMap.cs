using AngleSharp.Dom;
using Lite.Models;

namespace Lite.Scripting.Dom;

/// <summary>An Attr node (Attr interface): a single attribute name/value pair. May be attached to an
/// owner element (a live view of one of its attributes) or detached (document.createAttribute).</summary>
public class JsAttr
{
    private readonly LayoutNode? _owner;
    private readonly IAttr? _domAttr;
    private string _detachedValue = string.Empty;

    internal JsAttr(LayoutNode owner, string name)
    {
        _owner = owner;
        this.name = name;
    }

    internal JsAttr(LayoutNode owner, IAttr domAttr)
    {
        _owner = owner;
        _domAttr = domAttr;
        this.name = domAttr.Name;
    }

    /// <summary>Creates a detached Attr (document.createAttribute) that holds its own value until
    /// attached to an element via setAttributeNode.</summary>
    internal JsAttr(string name) => this.name = name;

    public string name { get; }
    public string localName => _domAttr?.LocalName ?? name;
    public string? namespaceURI => _domAttr?.NamespaceUri;
    public string? prefix => _domAttr?.Prefix;
    public bool specified => true;
    public int nodeType => 2; // ATTRIBUTE_NODE
    public string nodeName => name;

    /// <summary>The owning element, or null for a detached Attr.</summary>
    public JsElement? ownerElement =>
        _owner is not null && JsEngine.Instance is { } e ? JsElement.For(e.RawEngine, _owner) : null;

    public string value
    {
        get => _owner is null
            ? _detachedValue
            : _domAttr is not null
                ? _domAttr.Value
                : _owner.Attributes.GetValueOrDefault(name, string.Empty);
        set
        {
            if (_owner is null) { _detachedValue = value; return; }
            var old = _domAttr is not null ? _domAttr.Value : _owner.Attributes.GetValueOrDefault(name);
            if (_domAttr is not null) _domAttr.Value = value;
            else if (_owner.DomNode is IElement domEl) domEl.SetAttribute(name, value);
            _owner.Attributes[name] = value;
            // Mutating an Attr's value must be observable (re-cascade + MutationRecord), like setAttribute.
            JsElement.OnAttributeChanged(_owner, name, old);
        }
    }

    public string nodeValue
    {
        get => value;
        set => this.value = value;
    }
}

/// <summary>NamedNodeMap returned by element.attributes — a live view of the element's attributes.
/// The script proxy reads named-property lookup and supported-property-name enumeration through
/// IJsNamedCollection, so attribute names are own properties exactly as the DOM4 draft requires.</summary>
public class JsNamedNodeMap : IJsNamedCollection
{
    private readonly LayoutNode _node;

    internal JsNamedNodeMap(LayoutNode node) => _node = node;

    private IElement? DomElement => _node.DomNode as IElement;

    // Internal attribute keys (prefixed with '_') are engine bookkeeping, not real DOM attributes.
    private List<string> Names => DomElement is { } dom
        ? dom.Attributes.Select(a => a.Name).ToList()
        : _node.Attributes.Keys.Where(k => !k.StartsWith('_')).ToList();

    public int length => DomElement is { } dom ? dom.Attributes.Length : Names.Count;

    public JsAttr? item(double index)
    {
        var u = DomCollections.ToUint32(index);
        if (DomElement is { } dom)
            return u < (uint)dom.Attributes.Length ? new JsAttr(_node, dom.Attributes[(int)u]) : null;
        var names = Names;
        return u < (uint)names.Count ? new JsAttr(_node, names[(int)u]) : null;
    }

    /// <summary>Indexer so attributes[i] works from JS.</summary>
    public JsAttr? this[int index] => item(index);

    public JsAttr? getNamedItem(string name)
    {
        if (DomElement is { } dom)
        {
            var found = dom.Attributes[name];
            return found is not null ? new JsAttr(_node, found) : null;
        }
        return _node.Attributes.ContainsKey(name) ? new JsAttr(_node, name) : null;
    }

    object? IJsNamedCollection.Named(string name) => getNamedItem(name);

    IReadOnlyList<string> IJsNamedCollection.SupportedNames() => Names;

    /// <summary>NamedNodeMap.setNamedItem(attr) — adds/replaces the attribute the Attr describes.</summary>
    public JsAttr? setNamedItem(JsAttr attr)
    {
        var old = DomElement is { } dom ? dom.GetAttribute(attr.name) : (_node.Attributes.TryGetValue(attr.name, out var o) ? o : null);
        if (DomElement is { } domSet) domSet.SetAttribute(attr.namespaceURI, attr.name, attr.value);
        _node.Attributes[attr.name] = attr.value;
        JsElement.OnAttributeChanged(_node, attr.name, old);
        return old is null ? null : new JsAttr(attr.name) { value = old };
    }

    /// <summary>NamedNodeMap.removeNamedItem(name) — removes and returns the named attribute.</summary>
    public JsAttr? removeNamedItem(string name)
    {
        if (DomElement is { } dom)
        {
            var existing = dom.Attributes[name];
            if (existing is null) return null;
            var detached = new JsAttr(existing.Name) { value = existing.Value };
            dom.RemoveAttribute(name);
            _node.Attributes.Remove(name);
            JsElement.OnAttributeChanged(_node, name, existing.Value);
            return detached;
        }
        if (!_node.Attributes.TryGetValue(name, out var old)) return null;
        var det = new JsAttr(name) { value = old };
        _node.Attributes.Remove(name);
        JsElement.OnAttributeChanged(_node, name, old);
        return det;
    }
}
