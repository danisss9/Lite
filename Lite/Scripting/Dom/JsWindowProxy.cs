using Lite.QuickJs;
using Lite.Scripting.Runtime;
using System.Globalization;

namespace Lite.Scripting.Dom;

/// <summary>
/// A cross-context window reference (a WindowProxy), used for an iframe's
/// <c>contentWindow</c> and a child's <c>parent</c>/<c>top</c>. It carries the source context
/// (the one that holds/uses the proxy) and the target context it points at, so
/// <see cref="postMessage"/> can deliver into the target with the source's origin.
/// </summary>
internal sealed class JsWindowProxy : IJsDynamicMembers
{
    private readonly JsEngine _source;
    private JsEngine _target;

    internal JsWindowProxy(JsEngine source, JsEngine target)
    {
        _source = source;
        _target = target;
    }

    /// <summary>The context this proxy points at (used by the opener resolution to read
    /// the opener engine back out of a stored opener global).</summary>
    internal JsEngine TargetEngine => Target;

    /// <summary>The engine this proxy currently points at. An auxiliary context rebinds to
    /// a new engine on navigation, and Rebind keeps the original engine's registry key —
    /// so the proxy follows the record instead of staying pinned to the engine it was
    /// created for (rulings-batch-15: inside an onload handler set after window.open(url),
    /// win.location must read the NAVIGATED document). Targets without a record (iframe
    /// and top-level contexts) resolve to the original engine — unchanged behavior.</summary>
    private JsEngine Target => AuxiliaryBrowsingContexts.RecordFor(_target)?.Engine ?? _target;

    /// <summary>Follows a frame to the document that replaced its previous one: a WindowProxy
    /// stands for the browsing context, not for one document in it.</summary>
    internal void Retarget(JsEngine target) => _target = target;

    /// <summary>
    /// HTML postMessage: validates <paramref name="targetOrigin"/> against the recipient's
    /// origin, structured-clones the message into the target realm, and queues a
    /// <c>message</c> event on the target window carrying the sender's origin and a
    /// WindowProxy back to the sender as <c>event.source</c>.
    /// </summary>
    public void postMessage(JsValue message, JsValue? targetOrigin = null, JsValue? transfer = null)
    {
        Target.CheckPostMessageTargetOrigin(targetOrigin);
        var ports = JsMessagePort.TransferPorts(transfer, Target.MessagePortContext);
        var cloned = StructuredClone.Clone(_source.RawEngine, message, Target.RawEngine);
        var replySource = Target.GetWindowProxy(_source);
        var origin = _source.Origin;
        Target.EnqueueMacrotask(() => Target.DeliverMessage(cloned, origin, replySource, ports));
    }

    public JsWindowProxy self => this;
    public JsWindowProxy window => this;
    public Dictionary<string, object> frames => Target.GetFrameProxies(_source);
    public int length => Target.NestedEngines().Count();
    public JsDocument? document => _source.Origin == Target.Origin ? Target.DocumentFacade : null;
    public JsLocation? location => _source.Origin == Target.Origin ? Target.Location : null;

    /// <summary>The browsing context name (HTML §5.2): the target context's live name
    /// global, so a script-set window.name reads and writes through the proxy.</summary>
    public string name
    {
        get => Target.RawEngine.GetValue("name").ToString();
        set => Target.RawEngine.SetValue("name", value);
    }

    /// <summary>HTML §6.1 closed: true once the context was closed by script. Only
    /// auxiliary contexts carry a record (iframe/top-level contexts are not
    /// script-closable this batch and read false).</summary>
    public bool closed => AuxiliaryBrowsingContexts.RecordFor(_target)?.Closed ?? false;

    public void focus() { }
    public void blur() { }

    /// <summary>HTML §6.1 close(): script-closable contexts (auxiliary contexts created by
    /// window.open) close — the record flips closed and leaves named lookup while the
    /// engine stays alive so captured proxies keep answering property reads. Anything
    /// else is not script-closable and the call is a no-op.</summary>
    public void close()
    {
        if (AuxiliaryBrowsingContexts.RecordFor(_target) is { ScriptClosable: true } record)
            AuxiliaryBrowsingContexts.MarkClosed(record);
    }

    /// <summary>The window's remaining globals, answered in the ACCESSING realm: an interface
    /// name answers a constructor whose instanceof brand-checks the host object (a cross-realm
    /// wrapper cannot be shared as a JS value), and same-origin globals answer primitives or
    /// cross-realm callable wrappers so WPT iframe helpers (contentWindow.run, parent.test,
    /// parent.assert_*, parent.done) work across frames. Cross-origin-accessible members
    /// (opener, indexed child contexts) answer before the origin gate, per HTML §6.1's
    /// cross-origin window member list.</summary>
    public QuickJsValue GetMember(QuickJsRealm requesting, string name)
    {
        if (string.IsNullOrEmpty(name)) return requesting.Undefined();
        if (name == "opener") return GetOpener(requesting);
        if (int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var index))
            return GetIndexedChild(requesting, index);
        if (WebIdlInterfaces.IsInterfaceName(name))
            return Engine.BrandConstructor(requesting, name, value => IsInstanceOf(value, name));
        if (_source.Origin != Target.Origin) return requesting.Undefined();
        var value = Target.RawEngine.GetValue(name);
        return MarshalAcrossRealms(value, Target.RawEngine, _source.RawEngine, requesting, name);
    }

    /// <summary>P-S4-2 (S4, rulings-batch-12): the SET half of the dynamic-members proxy.
    /// <c>win.onload = fn</c> from another realm must land on the TARGET window's own
    /// on{type} global — that is what the window's dispatch reads at event time — instead of
    /// becoming an expando on the accessing realm's wrapper that the target never sees.
    /// Event-handler names (on*) marshal the value into the target realm (a function wraps
    /// as a cross-realm host callable, null/undefined clear the handler); any other name
    /// returns false and keeps the wrapper-expando fallback. Cross-origin targets keep the
    /// fallback too (HTML §6.1's cross-origin member list has no event handlers), and so
    /// does a third realm holding a shared proxy — the value lives in the accessing realm
    /// and only the source engine can marshal it. Activates when the interop half
    /// (IJsDynamicMembers.TrySetMember + the proxy set trap, S3 custody) is integrated.</summary>
    public bool TrySetMember(QuickJsRealm requesting, string name, QuickJsValue value)
    {
        if (string.IsNullOrEmpty(name) || !name.StartsWith("on", StringComparison.Ordinal)) return false;
        if (_source.Origin != Target.Origin) return false;
        if (requesting.Handle != _source.RawEngine.Realm.Handle) return false;
        if (ReferenceEquals(_source, Target))
        {
            // Same-realm proxy: set directly so win.onload === fn identity holds.
            using var direct = value.Clone();
            Target.RawEngine.SetValue(name, new JsValue(Target.RawEngine, direct));
            StashHandlerName(name, value.Kind == QuickJsKind.Function);
            return true;
        }
        // The wrapper the target realm ends up holding captures the source-realm function,
        // so a callable's cloned native value stays alive for as long as that global does —
        // the same ownership pattern as GetMember's cross-realm marshal. Non-callables are
        // copied by value and capture nothing, so their clone is disposed here.
        var jsValue = new JsValue(_source.RawEngine, value.Clone());
        using var marshaled = MarshalAcrossRealms(jsValue, _source.RawEngine, Target.RawEngine,
            Target.RawEngine.Realm, name);
        Target.RawEngine.SetValue(name, new JsValue(Target.RawEngine, marshaled));
        var callable = jsValue.IsCallable();
        if (!callable) jsValue.Native?.Dispose();
        StashHandlerName(name, callable);
        return true;
    }

    /// <summary>Records an event-handler global name on the auxiliary record (rulings-
    /// batch-15) so a navigation re-applies the handler to the next document's engine.
    /// Callables are stashed; null/undefined/non-callable sets (handler cleared) remove
    /// the name. No-ops for targets without an auxiliary record.</summary>
    private void StashHandlerName(string name, bool callable)
    {
        if (AuxiliaryBrowsingContexts.RecordFor(_target) is not { } record) return;
        if (callable)
        {
            if (!record.HandlerNames.Contains(name)) record.HandlerNames.Add(name);
        }
        else
        {
            record.HandlerNames.Remove(name);
        }
    }

    /// <summary>window.opener (HTML §5.2): the WindowProxy of the context that opened or
    /// navigated the target, or null when the relationship was severed (noopener/
    /// noreferrer) or never existed. The opener engine comes from the auxiliary record
    /// when there is one, else from the target's own opener global (a context navigated
    /// by window.open — embedded-opener.html — carries it there without a record). In the
    /// opener's OWN realm the answer is its live globalThis — the host shim aliases
    /// window === globalThis, so that is what makes w.opener === window hold there; other
    /// realms get the shared CLR proxy, whose per-(value, realm) wrapper cache keeps
    /// identity stable across reads.</summary>
    private QuickJsValue GetOpener(QuickJsRealm requesting)
    {
        var record = AuxiliaryBrowsingContexts.RecordFor(_target);
        JsEngine? opener = record?.Opener;
        if (record is null)
        {
            // No auxiliary record: read the target's opener global. It holds either null
            // (never opened / severed) or the CLR proxy stored at parse-time init.
            JsValue global;
            try { global = Target.RawEngine.GetValue("opener"); }
            catch { return requesting.Null(); }
            if (global.IsNull() || global.IsUndefined()) return requesting.Null();
            if (global.Native is { } native && Target.RawEngine.UnwrapHost(native) is JsWindowProxy stored)
                opener = stored.TargetEngine;
            else
                return requesting.Null();
        }
        if (opener is null) return requesting.Null();
        if (opener.RawEngine.Realm.Handle == requesting.Handle)
        {
            var global = opener.RawEngine.GetValue("window");
            if (global.Native is { } native) return native.Clone();
            return requesting.Null();
        }
        var proxy = _source.GetWindowProxy(opener);
        return _source.RawEngine.ConvertToNative(proxy);
    }

    /// <summary>Indexed access (HTML §6.1): the index-th child browsing context's
    /// WindowProxy — w[0] is the first iframe inside the target context.</summary>
    private QuickJsValue GetIndexedChild(QuickJsRealm requesting, int index)
    {
        List<JsEngine> children;
        try { children = Target.NestedEngines().ToList(); }
        catch { return requesting.Undefined(); }
        if (index < 0 || index >= children.Count) return requesting.Undefined();
        var proxy = _source.GetWindowProxy(children[index]);
        return _source.RawEngine.ConvertToNative(proxy);
    }

    /// <summary>Marshals a value from <paramref name="fromEngine"/> into <paramref name="toRealm"/>
    /// (owned by <paramref name="toEngine"/>): primitives copy by value, functions wrap as
    /// cross-realm host callables (supporting bidirectional callbacks like parent.test(fn)),
    /// and plain objects/arrays clone via StructuredClone. Internal so the auxiliary
    /// registry can re-apply stashed handlers across a navigation (rulings-batch-15).</summary>
    internal static QuickJsValue MarshalAcrossRealms(
        JsValue value, Engine fromEngine, Engine toEngine, QuickJsRealm toRealm, string debugName = "crossRealmFn")
    {
        if (value.IsUndefined()) return toRealm.Undefined();
        if (value.IsNull()) return toRealm.Null();
        if (value.IsBoolean()) return toRealm.Bool(value.AsBoolean());
        if (value.IsNumber()) return toRealm.Number(value.AsNumber());
        if (value.IsString()) return toRealm.String(value.AsString());
        if (value.IsCallable())
        {
            var fnCopy = value;
            return toRealm.HostFunction(debugName, 0, (_, rawArgs) =>
            {
                var marshaledArgs = new object?[rawArgs.Length];
                for (var i = 0; i < rawArgs.Length; i++)
                {
                    var argJs = new JsValue(toEngine, rawArgs[i].Clone());
                    marshaledArgs[i] = new JsValue(fromEngine,
                        MarshalAcrossRealms(argJs, toEngine, fromEngine, fromEngine.Realm, "callback"));
                }
                var result = fromEngine.Invoke(fnCopy, marshaledArgs);
                return MarshalAcrossRealms(result, fromEngine, toEngine, toRealm, "result");
            });
        }
        if (value.Native is { } native && fromEngine.UnwrapHost(native) is { } hostObj)
            return toEngine.ConvertToNative(hostObj);
        // Plain objects / arrays / typed values: structured-clone into the destination realm.
        try
        {
            var cloned = StructuredClone.Clone(fromEngine, value, toEngine);
            return toEngine.ConvertToNative(cloned);
        }
        catch
        {
            return toRealm.Undefined();
        }
    }

    /// <summary>The interface-chain test behind a cross-realm <c>instanceof</c>: an element is
    /// also a Node/Element/HTMLElement (its per-tag interface is what the brand records), and
    /// every other host object matches its own interface name.</summary>
    private static bool IsInstanceOf(object value, string name) => name switch
    {
        "EventTarget" or "Node" or "Element" or "HTMLElement" => value is JsElement,
        "Document" or "HTMLDocument" => value is JsDocument,
        "Window" => value is JsWindowProxy,
        "Location" => value is JsLocation,
        "History" => value is JsHistory,
        "Navigator" => value is JsNavigator,
        _ => WebIdlInterfaces.For(value) == name,
    };
}
