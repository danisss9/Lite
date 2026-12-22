using System.Runtime.CompilerServices;
using Lite.Scripting.Runtime;

namespace Lite.Scripting.Dom;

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
            }
            catch { /* an init failure must not break engine creation */ }
        };
    }

    /// <summary>Arms the parse-time globals for the context about to be parsed on this
    /// thread: the browsing context name (empty leaves the default) and the opener
    /// (null severs the relationship — noopener/noreferrer).</summary>
    internal static void BeginInit(string name, JsEngine? opener)
    {
        _pending = new PendingInit { Name = name, Opener = opener };
    }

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
