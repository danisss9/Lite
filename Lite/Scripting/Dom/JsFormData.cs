using Lite.Scripting.Runtime;
using Lite.Interaction;

namespace Lite.Scripting.Dom;

/// <summary>
/// XMLHttpRequest/fetch FormData. Holds string entries, preserving insertion order and duplicate
/// keys like the WHATWG spec. A file control contributes its file's <i>name</i>: the entry store is
/// string-valued, so a <see cref="JsFile"/>-valued entry (XHR2 §5.1's File branch) is not yet
/// representable — recorded as a patch request rather than faked.
/// </summary>
public class JsFormData : IJsIterable
{
    private readonly List<KeyValuePair<string, string>> _entries = [];

    /// <summary>
    /// WebIDL <c>iterable&lt;USVString, USVString&gt;</c> projection (XHR2 §5.1). Each entry
    /// reaches script as a <c>[name, value]</c> JS array via the ordinary host-value rules.
    /// Implemented explicitly: the binder never exposes <c>GetIteratorEntries</c> script-side.
    /// </summary>
    IEnumerable<object?> IJsIterable.GetIteratorEntries() =>
        _entries.Select(p => (object?)new[] { p.Key, p.Value });

    public JsFormData() { }

    /// <summary>
    /// <c>new FormData(form)</c>: the form's <i>entry list</i> (REC §4.10.22.4), not a serialised
    /// body. The difference is observable, so the entry list is read directly rather than built by
    /// serialising a query and decoding it again: constructing an entry list performs no
    /// percent-encoding (a value's <c>%</c> or <c>+</c> comes through as itself), consults no
    /// <c>accept-charset</c> (a form whose charset is windows-1252 hands over the same string it
    /// holds), and does not do the <c>_charset_</c> substitution, which is a step of submission
    /// (§4.10.22.6), not of entry-list construction.
    /// </summary>
    public JsFormData(JsElement? form)
    {
        if (form?.Node is not { } node) return;
        foreach (var entry in FormSubmitter.CollectEntries(node))
            _entries.Add(new(entry.Name, entry.Value));
    }

    public void append(string name, string value) => _entries.Add(new(name, value));

    public void delete(string name) => _entries.RemoveAll(p => p.Key == name);

    public string? get(string name)
    {
        foreach (var p in _entries) if (p.Key == name) return p.Value;
        return null;
    }

    public string[] getAll(string name) =>
        _entries.Where(p => p.Key == name).Select(p => p.Value).ToArray();

    public bool has(string name) => _entries.Any(p => p.Key == name);

    /// <summary>Sets the first occurrence and removes the rest (WHATWG set()).</summary>
    public void set(string name, string value)
    {
        bool replaced = false;
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            if (_entries[i].Key != name) continue;
            if (replaced) _entries.RemoveAt(i);
            else { _entries[i] = new(name, value); replaced = true; }
        }
        if (!replaced) _entries.Add(new(name, value));
    }

    public void forEach(JsValue callback)
    {
        // Page-scoped engine lookup: the callback JsValue carries its realm's Engine.
        // Using JsEngine.Instance here would bind to whichever page ran last — an error
        // built on the wrong runtime degrades to plain Error at the host boundary
        // (S3's PR-S5-6 diagnosis). The callback's own Engine is always the right realm.
        var engine = callback.Engine ?? JsEngine.Instance?.RawEngine;
        if (engine is null) return;
        foreach (var p in _entries.ToList())
            engine.Invoke(callback, p.Value, p.Key, this);
    }

    public string[] keys() => _entries.Select(p => p.Key).ToArray();
    public string[] values() => _entries.Select(p => p.Value).ToArray();
    public string[][] entries() => _entries.Select(p => new[] { p.Key, p.Value }).ToArray();
}
