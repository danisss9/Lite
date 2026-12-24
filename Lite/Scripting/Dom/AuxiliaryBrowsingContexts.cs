using System.Runtime.CompilerServices;
using Lite.Scripting.Runtime;

namespace Lite.Scripting.Dom;

/// <summary>How a freshly parsed auxiliary document's load/pageshow dispatch behaves
/// (rulings-batch-15, S3 co-sign conditions on the win.onload deferral). <see cref="Inline"/>
/// fires during the parse — the behavior of every non-auxiliary parse, unchanged.
/// <see cref="Defer"/> re-queues the dispatch as an engine macrotask (open(''): the load
/// must fire after the opener's current script finishes). <see cref="Suppress"/> drops it
/// (open(url): the initial about:blank is replaced by the queued navigation before its
/// load would run, so it must not dispatch at all — the navigation dispatches the single
/// load itself).</summary>
internal enum LoadDispatchMode { Inline, Defer, Suppress }

/// <summary>
/// One auxiliary browsing context (HTML §5.2): a top-level context created by
/// <c>window.open</c>. The record belongs to the opener's unit of related browsing
/// contexts and outlives document navigations inside the context — <see cref="Engine"/>
/// swaps when the context navigates. WindowProxies captured before a navigation keep
/// pointing at the old engine; that identity residual is tracked in the lane doc as the
/// frame-document-identity item, not silently absorbed here.
/// </summary>
internal sealed class AuxiliaryBrowsingContext
{
    internal required AuxiliaryGroup Group { get; init; }
    internal JsEngine Engine { get; set; } = null!;
    internal Models.Page? Page { get; set; }

    /// <summary>The context that opened this one, null when the opener relationship was
    /// severed at creation (noopener/noreferrer) — such contexts are also excluded from
    /// named lookup (a noopener popup is not familiar to its opener's group).</summary>
    internal JsEngine? Opener { get; set; }
    internal bool Severed => Opener is null;
    internal string Name { get; set; } = "";
    internal bool Closed { get; set; }

    /// <summary>HTML §6.1: a context created by script is script-closable. Auxiliary
    /// contexts only exist through window.open, so this is always true here; iframe and
    /// top-level contexts are not script-closable and never carry a record.</summary>
    internal bool ScriptClosable => true;

    /// <summary>Event-handler global names (onload, …) set through a WindowProxy since the
    /// context's creation. NavigateAux re-applies them to the next document's engine at
    /// creation time (through the pending-init seam, before any script and before the
    /// parse's load dispatch) so a handler set after window.open(url) but before the
    /// navigation task runs still fires for the navigated document's load —
    /// creating_browsing_context_test_01 subtest 1. Rulings-batch-15, S4 custody.</summary>
    internal List<string> HandlerNames { get; } = [];
}

/// <summary>
/// The unit of related browsing contexts rooted at one top-level engine: the tree of
/// nested (iframe) contexts plus the auxiliary contexts any member opened. Named lookup
/// (window.open's target resolution) is scoped to this group — a context opened by an
/// unrelated page in the same worker process must never be found.
/// </summary>
internal sealed class AuxiliaryGroup
{
    internal required JsEngine Top { get; init; }
    internal List<AuxiliaryBrowsingContext> Contexts { get; } = [];
}

/// <summary>
/// The registry of auxiliary browsing contexts, keyed by member engine so a group dies
/// with its engines (ConditionalWeakTable — no process-static name leakage between
/// unrelated pages sharing a worker). Also the enumeration point for the S3 pumping
/// patch request (P-S4-1): JsEngine.NestedEngines() should yield these engines so
/// DrainTree reaches an auxiliary context's task queue.
/// </summary>
internal static class AuxiliaryBrowsingContexts
{
    private static readonly ConditionalWeakTable<JsEngine, AuxiliaryGroup> _groups = new();
    private static readonly ConditionalWeakTable<JsEngine, AuxiliaryBrowsingContext> _records = new();
    private static readonly object _gate = new();

    // ---- parse-time context globals (name / opener) ----
    // A new context's scripts run DURING its parse, so window.name and window.opener must
    // exist on the engine before the first script executes — the same timing the engine
    // itself uses for iframe parent wiring (SetParentContext runs before the script loop
    // in ParseOpenedDocument). Setting them after ParseChildPage returns is too late:
    // opener.html's popup script reads window.opener during its parse and would see null.
    // The pending record is consumed by the first engine created on this thread after
    // BeginInit (JsEngine.OnCreated fires at the end of JsEngine.Create, before any
    // script runs); EndInit clears it if the parse created no engine.
    private sealed class PendingInit
    {
        internal string Name = "";
        internal JsEngine? Opener;
        internal LoadDispatchMode LoadMode = LoadDispatchMode.Inline;
        internal List<string>? HandlerNames;
        internal JsEngine? HandlerSource;
        internal AuxiliaryBrowsingContext? Record;
    }
    [ThreadStatic] private static PendingInit? _pending;

    static AuxiliaryBrowsingContexts()
    {
        JsEngine.OnCreated += engine =>
        {
            var pending = _pending;
            if (pending is null) return;
            _pending = null; // first engine created on this thread consumes the record
            try
            {
                if (pending.Name.Length > 0)
                    engine.RawEngine.SetValue("name", pending.Name);
                // opener null means severed (noopener/noreferrer) or none — the global
                // reads null either way, which is the ctor default; set it explicitly so
                // the record's intent is unambiguous.
                engine.RawEngine.SetValue("opener", pending.Opener is { } opener
                    ? engine.GetWindowProxy(opener)
                    : JsValue.Null);
                // Rulings-batch-15: re-apply stashed event-handler globals onto the new
                // document's engine BEFORE any script runs and before the parse's load
                // dispatch, so a handler set after window.open(url) fires for the
                // navigated document's load.
                if (pending.HandlerNames is { Count: > 0 } names && pending.HandlerSource is { } source)
                    foreach (var handlerName in names)
                        ReapplyHandler(source, engine, handlerName);
                // Rulings-batch-15: re-point the record at the new engine NOW, at creation
                // time — the parse's load dispatch fires at parse end, before NavigateAux's
                // post-parse Rebind, and proxies resolving through the record must already
                // read the navigated document inside that load handler. The post-parse
                // Rebind stays (Page update; the key adds are guarded and idempotent).
                if (pending.Record is { } record)
                {
                    record.Engine = engine;
                    lock (_gate)
                    {
                        if (!_records.TryGetValue(engine, out _)) _records.Add(engine, record);
                        if (!_groups.TryGetValue(engine, out _)) _groups.Add(engine, record.Group);
                    }
                }
            }
            catch { /* an init failure must not break engine creation */ }
        };
    }

    /// <summary>Re-applies one stashed event-handler global from the previous document's
    /// engine onto the new document's engine (rulings-batch-15). The old engine's global
    /// holds a cross-realm wrapper around the originating realm's function; marshalling it
    /// into the new realm re-wraps that wrapper, so the call chain still reaches the
    /// original function. Cleared (null/undefined) and non-callable values are skipped.</summary>
    private static void ReapplyHandler(JsEngine source, JsEngine target, string name)
    {
        JsValue value;
        try { value = source.RawEngine.GetValue(name); }
        catch { return; }
        if (value.IsNull() || value.IsUndefined() || !value.IsCallable()) return;
        var marshaled = JsWindowProxy.MarshalAcrossRealms(value, source.RawEngine,
            target.RawEngine, target.RawEngine.Realm, name);
        try { target.RawEngine.SetValue(name, new JsValue(target.RawEngine, marshaled)); }
        finally { marshaled.Dispose(); }
    }

    /// <summary>Arms the parse-time globals for the context about to be parsed on this
    /// thread: the browsing context name (empty leaves the default), the opener (null
    /// severs the relationship — noopener/noreferrer), the load-dispatch mode for the
    /// parse's load/pageshow (rulings-batch-15), and the event-handler globals to
    /// re-apply onto the new engine (navigation carry).</summary>
    internal static void BeginInit(string name, JsEngine? opener,
        LoadDispatchMode loadMode = LoadDispatchMode.Inline,
        List<string>? handlerNames = null, JsEngine? handlerSource = null,
        AuxiliaryBrowsingContext? record = null)
    {
        _pending = new PendingInit
        {
            Name = name, Opener = opener, LoadMode = loadMode,
            HandlerNames = handlerNames, HandlerSource = handlerSource, Record = record,
        };
    }

    /// <summary>The load-dispatch mode armed for the engine currently being created on
    /// this thread. Read by the JsWindow constructor, which runs inside engine creation —
    /// before OnCreated consumes the pending record.</summary>
    internal static LoadDispatchMode PendingLoadMode => _pending?.LoadMode ?? LoadDispatchMode.Inline;

    /// <summary>Clears an unconsumed pending record (the parse created no engine).</summary>
    internal static void EndInit() => _pending = null;

    /// <summary>The auxiliary record whose current document is <paramref name="engine"/>,
    /// or null for iframe/top-level engines.</summary>
    internal static AuxiliaryBrowsingContext? RecordFor(JsEngine engine)
    {
        lock (_gate) return _records.TryGetValue(engine, out var r) ? r : null;
    }

    /// <summary>The group <paramref name="engine"/> belongs to, creating it on first use.
    /// An auxiliary engine is registered at creation, so reaching the walk means a genuine
    /// tree engine: up the parent chain to the top-level context.</summary>
    internal static AuxiliaryGroup GroupOf(JsEngine engine)
    {
        lock (_gate)
        {
            if (_groups.TryGetValue(engine, out var existing)) return existing;
            var top = engine;
            var chain = new List<JsEngine> { engine };
            while (top.ParentContextEngine is { } parent)
            {
                top = parent;
                chain.Add(parent);
            }
            var group = new AuxiliaryGroup { Top = top };
            foreach (var member in chain)
                if (!_groups.TryGetValue(member, out _))
                    _groups.Add(member, group);
            return group;
        }
    }

    /// <summary>Registers a freshly created auxiliary context in the opener's group.</summary>
    internal static AuxiliaryBrowsingContext Register(JsEngine opener, JsEngine auxEngine, Models.Page page, string name, JsEngine? openerRef)
    {
        lock (_gate)
        {
            var group = GroupOf(opener);
            var record = new AuxiliaryBrowsingContext
            {
                Group = group,
                Engine = auxEngine,
                Page = page,
                Opener = openerRef,
                Name = name,
            };
            group.Contexts.Add(record);
            _records.Add(auxEngine, record);
            if (!_groups.TryGetValue(auxEngine, out _))
                _groups.Add(auxEngine, group);
            return record;
        }
    }

    /// <summary>Re-points a record at the engine of a document the context navigated to.
    /// The old engine stays mapped to the record: proxies captured before the navigation
    /// keep answering record-backed members (opener, closed) through it, while their
    /// document/location reads go stale — the documented frame-document-identity
    /// residual, not silently absorbed here.</summary>
    internal static void Rebind(AuxiliaryBrowsingContext record, JsEngine oldEngine, JsEngine newEngine, Models.Page newPage)
    {
        lock (_gate)
        {
            record.Engine = newEngine;
            record.Page = newPage;
            if (!_records.TryGetValue(newEngine, out _))
                _records.Add(newEngine, record);
            if (!_groups.TryGetValue(newEngine, out _))
                _groups.Add(newEngine, record.Group);
        }
    }

    /// <summary>HTML §6.1 close(): the context leaves named lookup and reads closed, but
    /// the engine stays alive — property reads through a captured proxy (win.name after
    /// close) must keep working. Disposal belongs to the group's teardown.</summary>
    internal static void MarkClosed(AuxiliaryBrowsingContext record)
    {
        lock (_gate) record.Closed = true;
    }

    /// <summary>The window name a context currently carries (the live global, so a
    /// script-set window.name is honored).</summary>
    private static string NameOf(JsEngine engine)
    {
        try { return engine.RawEngine.GetValue("name").ToString() ?? ""; }
        catch { return ""; }
    }

    /// <summary>Depth-first enumeration of a context tree: the engine itself, then its
    /// nested iframe contexts recursively.</summary>
    private static IEnumerable<JsEngine> SelfAndNested(JsEngine engine)
    {
        yield return engine;
        IEnumerable<JsEngine> children;
        try { children = engine.NestedEngines().ToList(); }
        catch { yield break; }
        foreach (var child in children)
            foreach (var desc in SelfAndNested(child))
                yield return desc;
    }

    /// <summary>Points every WindowProxy the contexts related to <paramref name="member"/> hold
    /// for a frame's <paramref name="replaced"/> document at the <paramref name="current"/> one.</summary>
    internal static void RetargetProxies(JsEngine member, JsEngine replaced, JsEngine current)
    {
        foreach (var holder in SelfAndNested(GroupOf(member).Top))
            holder.RetargetWindowProxy(replaced, current);
    }

    /// <summary>
    /// Named lookup for window.open's target resolution, scoped to the incumbent's group.
    /// Order follows the "familiar to" rule the duplicate-name-order test asserts:
    /// the incumbent's own subtree first, then the rest of the group tree, then the
    /// auxiliary contexts in creation order. Closed and opener-severed (noopener)
    /// contexts are not familiar and are skipped.
    /// </summary>
    /// <summary>HTML §5.2's "familiar to" gate for named lookup: an auxiliary context
    /// that was closed or opener-severed (noopener/noreferrer) is not familiar and must
    /// not be found by name. P-S4-1 makes NestedEngines() yield the group's auxiliary
    /// engines, so the subtree walks in <see cref="FindByName"/> can reach an auxiliary
    /// record without passing through the explicit auxiliary loop — the gate applies on
    /// every candidate path, not only the record loop.</summary>
    private static bool IsFamiliar(JsEngine candidate)
    {
        var record = RecordFor(candidate);
        return record is null || (!record.Closed && !record.Severed);
    }

    internal static JsEngine? FindByName(JsEngine incumbent, string name)
    {
        if (name.Length == 0) return null;
        var group = GroupOf(incumbent);
        var visited = new HashSet<JsEngine>(ReferenceEqualityComparer.Instance);

        foreach (var candidate in SelfAndNested(incumbent))
        {
            if (!visited.Add(candidate)) continue;
            if (!IsFamiliar(candidate)) continue;
            if (string.Equals(NameOf(candidate), name, StringComparison.Ordinal))
                return candidate;
        }
        foreach (var candidate in SelfAndNested(group.Top))
        {
            if (!visited.Add(candidate)) continue;
            if (!IsFamiliar(candidate)) continue;
            if (string.Equals(NameOf(candidate), name, StringComparison.Ordinal))
                return candidate;
        }
        List<AuxiliaryBrowsingContext> aux;
        lock (_gate) aux = group.Contexts.ToList();
        foreach (var record in aux)
        {
            if (record.Closed || record.Severed) continue;
            var engine = record.Engine;
            if (!visited.Add(engine)) continue;
            if (string.Equals(NameOf(engine), name, StringComparison.Ordinal))
                return engine;
            foreach (var candidate in SelfAndNested(engine))
            {
                if (!visited.Add(candidate)) continue;
                if (!IsFamiliar(candidate)) continue;
                if (string.Equals(NameOf(candidate), name, StringComparison.Ordinal))
                    return candidate;
            }
        }
        return null;
    }

    /// <summary>The auxiliary engines of <paramref name="anyMember"/>'s group, for the
    /// S3 pumping patch (P-S4-1) to yield from JsEngine.NestedEngines().</summary>
    internal static IEnumerable<JsEngine> OpenEnginesOf(JsEngine anyMember)
    {
        var group = GroupOf(anyMember);
        List<AuxiliaryBrowsingContext> aux;
        lock (_gate) aux = group.Contexts.ToList();
        foreach (var record in aux)
            if (!record.Closed)
                yield return record.Engine;
    }

    /// <summary>The P-S4-1 shape: auxiliary engines, yielded ONLY by the group's top-level
    /// engine — NestedEngines() is called on every engine during a tree drain, and yielding
    /// the group's auxiliaries from each member would drain them once per member.</summary>
    internal static IEnumerable<JsEngine> OpenEnginesOfTopLevel(JsEngine engine)
    {
        var group = GroupOf(engine);
        if (!ReferenceEquals(group.Top, engine))
            yield break;
        foreach (var aux in OpenEnginesOf(engine))
            yield return aux;
    }
}
