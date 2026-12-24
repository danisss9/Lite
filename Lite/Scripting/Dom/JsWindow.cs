using System.Diagnostics;
using Lite.Scripting.Runtime;
using Lite.Models;

namespace Lite.Scripting.Dom;

internal class JsWindow
{
    private readonly JsEngine _engine;
    private int _nextTimerId = 1;

    // Rulings-batch-15: how this engine's parse-time load/pageshow dispatch behaves.
    // Armed in the constructor from the pending-init record (auxiliary creation and
    // navigation parses only); Inline everywhere else. Resets to Inline once a Defer has
    // queued both events or a Suppress has dropped them, so the mode is one-shot per parse.
    private LoadDispatchMode _loadMode = LoadDispatchMode.Inline;

    // Timers share ONE OS timer armed at the earliest deadline. Per-timer timers fired from
    // independent pool threads, so a 20 ms timer could enqueue its callback before a 10 ms one
    // that was merely delayed by load: the WPT window.onerror cases assert the 10 ms error ran
    // before the 20 ms check and failed intermittently on busy shards. Deadlines are drained in
    // (due, id) order on the UI thread instead.
    private sealed class TimerEntry
    {
        public required int Id { get; init; }
        public required long Due { get; set; }
        public required int Period { get; init; }
        public JsValue? Fn { get; init; }
        public string? SourceCode { get; init; }
        public bool OneShot => Period <= 0;
    }
    private readonly Dictionary<int, TimerEntry> _timers = [];
    private readonly object _timerLock = new();
    private System.Threading.Timer? _timer;

    // Viewport dimensions
    public int innerWidth { get; set; }
    public int innerHeight { get; set; }

    // Navigation objects (same instances as the globals location/history/navigator).
    public JsLocation location => _engine.Location;
    public JsHistory history => _engine.History;
    public JsNavigator navigator { get; } = new();

    // requestAnimationFrame
    private int _nextRafId = 1;
    private readonly List<(int Id, JsValue Fn)> _rafCallbacks = [];
    internal bool HasPendingRAF => _rafCallbacks.Count > 0;

    // Window-level event listeners (load, hashchange, popstate, message, error, ...). The
    // capture flag participates in the dispatch path: the window is the first object of every
    // node-targeted event path (DOM §2.9), firing capture listeners in capture and bubble
    // listeners (plus the on{type} property) in bubble.
    private readonly List<EventListenerEntry> _listeners = [];

    static JsWindow()
    {
        // Rulings-batch-16 (P1 architectural fix, S3 bisect of the dialog regression):
        // `closed` is a Window interface attribute, so it belongs on Window.prototype —
        // NOT as an own globalThis accessor. An own getter-only accessor cannot be
        // shadowed by a top-level `var closed` declaration (the sloppy-mode assignment
        // silently no-ops and reads keep returning the getter — the DomTests dialog P1);
        // a prototype accessor is shadowed by global var/function declarations exactly as
        // in real browsers. OnCreated fires after the engine bootstrap has created
        // Window.prototype and before any page script runs; every engine is created
        // through JsEngine.Create, which fires it exactly once. The getter closes over
        // its own engine (explicit carry, no ambient reads).
        JsEngine.OnCreated += engine =>
        {
            try
            {
                engine.RawEngine.SetValue("__closedGetter", new Func<bool>(() =>
                    AuxiliaryBrowsingContexts.RecordFor(engine)?.Closed ?? false));
                engine.RawEngine.Execute("""
                    Object.defineProperty(Window.prototype, 'closed', { configurable: true, get: __closedGetter });
                    delete globalThis.__closedGetter;
                    """, "lite/window-closed.js");
            }
            catch { /* a globals failure must not break engine creation */ }
        };
    }

    public JsWindow(JsEngine engine, int viewportWidth = 800, int viewportHeight = 600)
    {
        _engine = engine;
        innerWidth = viewportWidth;
        innerHeight = viewportHeight;
        // window.opener defaults to null on every context (HTML §6.1); window.open
        // overrides it on the auxiliary contexts it creates. window.close exists on
        // every context but only script-closable ones (auxiliary contexts, this batch)
        // actually close — a no-op elsewhere, per the script-closable rule. closed is a
        // live getter: it must flip when the context closes, so it cannot be a static
        // global value.
        _engine.RawEngine.SetValue("opener", JsValue.Null);
        _engine.RawEngine.SetValue("close", new Action(CloseSelf));
        // REC §11.3.1 obsolete no-ops (PR-S2-2a, rulings-batch-14): window.captureEvents/
        // releaseEvents exist on every context and return undefined; the event argument,
        // when given, is ignored. Registered here like close above — the window surface is
        // globalThis (window === globalThis), not the CLR object, so JsWindow methods are
        // only reachable as window.* through an explicit global registration.
        _engine.RawEngine.SetValue("captureEvents", new Action<JsValue?>(e => captureEvents(e)));
        _engine.RawEngine.SetValue("releaseEvents", new Action<JsValue?>(e => releaseEvents(e)));

        // Rulings-batch-15 (S3 co-sign): how THIS engine's parse-time load/pageshow
        // dispatch behaves. Armed from the pending-init record, which only exists around
        // an auxiliary creation/navigation parse — every other engine reads Inline and
        // keeps the historical in-line dispatch.
        _loadMode = AuxiliaryBrowsingContexts.PendingLoadMode;
    }

    /// <summary>window.close() called from inside the context itself.</summary>
    private void CloseSelf()
    {
        if (AuxiliaryBrowsingContexts.RecordFor(_engine) is { ScriptClosable: true } record)
            AuxiliaryBrowsingContexts.MarkClosed(record);
    }

    public void alert(object? message) => Lite.Platform.PlatformDialogs.Alert(message?.ToString() ?? "");

    /// <summary>
    /// window.open (HTML §5.2 "APIs for creating and navigating browsing contexts by
    /// name", §6.1 Window object): validates the URL (SyntaxError on failure), tokenizes
    /// the features string (noopener/noreferrer sever the opener relationship and return
    /// null), resolves the target keyword or name against the incumbent's unit of related
    /// browsing contexts, creates an auxiliary context when nothing matches, navigates the
    /// chosen context when a URL was given, and answers its WindowProxy.
    ///
    /// Recorded limits of this batch (lane doc): the auxiliary window's load fires inside
    /// the open() call for simple pages where a browser fires it as a task, so handlers
    /// assigned to the returned proxy afterwards (win.onload = …) cannot fire until the
    /// pumping (P-S4-1) and proxy-set (P-S4-2) patch requests land; javascript: URL
    /// execution and popup geometry have no headless surface; proxies captured before a
    /// navigation go stale (the frame-document-identity residual).
    /// </summary>
    public JsWindowProxy? open(string? url = null, string? target = null, string? features = null)
    {
        // HTML §6.5.4: a sandboxed browsing context without allow-popups cannot open
        // auxiliary contexts — the sandbox evaluation is the enforcement.
        if (_engine.SandboxFlags is { } flags && !flags.Contains("allow-popups"))
            return null;

        var tokens = TokenizeWindowFeatures(features);
        var noopener = tokens.Any(t => t.Name == "noopener" && FeatureFlagOn(t.Value));
        var noreferrer = tokens.Any(t => t.Name == "noreferrer" && FeatureFlagOn(t.Value));
        var severOpener = noopener || noreferrer;

        // URL validation precedes any context work: an invalid URL throws SyntaxError.
        string? resolved = null;
        if (!string.IsNullOrEmpty(url))
            resolved = ResolveOpenUrl(url);

        var targetName = target ?? "";
        JsEngine? chosen = null;
        AuxiliaryBrowsingContext? chosenRecord = null;
        var createNew = false;
        var newName = "";

        if (targetName.Equals("_self", StringComparison.OrdinalIgnoreCase))
            chosen = _engine;
        else if (targetName.Equals("_parent", StringComparison.OrdinalIgnoreCase))
            chosen = _engine.ParentContextEngine ?? _engine; // the top context's parent is itself
        else if (targetName.Equals("_top", StringComparison.OrdinalIgnoreCase))
            chosen = TopOf(_engine);
        else if (targetName.Length == 0 || targetName.Equals("_blank", StringComparison.OrdinalIgnoreCase))
            createNew = true; // empty target means _blank; the new context gets no name
        else
        {
            chosen = AuxiliaryBrowsingContexts.FindByName(_engine, targetName);
            if (chosen is null) { createNew = true; newName = targetName; }
            else chosenRecord = AuxiliaryBrowsingContexts.RecordFor(chosen);
        }

        if (createNew)
        {
            var record = CreateAuxiliary(resolved, newName, severOpener);
            return severOpener ? null : _engine.GetWindowProxy(record.Engine);
        }

        // An existing context is navigated when a URL was given; an empty URL leaves it
        // untouched (window-open-defaults asserts the named iframe is not re-navigated).
        if (resolved is not null)
        {
            if (chosenRecord is not null)
                // Rulings-batch-15: navigating an existing auxiliary context is a task,
                // not an in-line re-parse. Enqueued on the context's own engine queue
                // (co-sign condition 3) with the record and URL carried explicitly
                // (condition 1); NavigateAux re-reads record.Engine at run time.
                chosenRecord.Engine.EnqueueMacrotask(() => NavigateAux(chosenRecord, resolved));
            else if (chosen!.ParentContextEngine is not null)
                NavigateFrame(chosen, resolved, severOpener ? null : _engine);
            else
                chosen!.RequestNavigation(resolved); // top-level: the host pipeline
        }

        // noopener on a REUSED context returns null but leaves its opener relationship
        // untouched (window-open-noopener asserts w1.opener survives the second open).
        if (severOpener) return null;
        return _engine.GetWindowProxy(chosen!);
    }

    /// <summary>The top-level context of <paramref name="engine"/>'s tree (an auxiliary
    /// context is its own top — it has no parent context).</summary>
    private static JsEngine TopOf(JsEngine engine)
    {
        var top = engine;
        while (top.ParentContextEngine is { } parent) top = parent;
        return top;
    }

    /// <summary>Resolves and validates the url argument. Whatwg URL parsing fails on a
    /// forbidden host code point or a C0 control in the authority; System.Uri is more
    /// lenient, so the host and the raw authority are checked explicitly and a failure
    /// raises the SyntaxError DOMException WebIDL requires.</summary>
    private string ResolveOpenUrl(string url)
    {
        // blob: URLs resolve through the in-process registry at parse time (the same
        // special case the iframe navigation path makes); System.Uri cannot be trusted
        // with the nested scheme, so they pass through untouched.
        if (url.StartsWith("blob:", StringComparison.Ordinal))
            return url;
        var resolved = _engine.ResolveAgainstCurrent(url) ?? url;
        var invalid = !Uri.TryCreate(resolved, UriKind.Absolute, out var uri);
        if (!invalid)
        {
            var host = uri!.Host;
            if (host.Any(c => c <= 0x20 || "#/:<>?@[\\]^|".Contains(c))) invalid = true;
            var authority = AuthorityOf(resolved);
            if (authority.Any(c => c < 0x20 || c == 0x7F)) invalid = true;
        }
        if (invalid)
            throw JsErrors.Dom(_engine.RawEngine, "SyntaxError",
                $"Failed to execute 'open' on 'Window': Invalid URL '{url}'.");
        return resolved;
    }

    private static string AuthorityOf(string url)
    {
        var scheme = url.IndexOf("://", StringComparison.Ordinal);
        if (scheme < 0) return "";
        var start = scheme + 3;
        var end = url.IndexOfAny(['/', '?', '#'], start);
        return end < 0 ? url[start..] : url[start..end];
    }

    // ---- window features tokenization (whatwg "tokenizing the features string") ----

    private static bool IsFeatureSeparator(char c) => c is ' ' or '\t' or '\n' or '\f' or '\r' or '=' or ',';
    private static bool IsFeatureWhitespace(char c) => c is ' ' or '\t' or '\n' or '\f' or '\r';

    /// <summary>Splits the features string into lowercased (name, value) tokens:
    /// leading separators are skipped, the name runs to the first separator, whitespace
    /// after the name is skipped before an optional '=', and the value runs to the next
    /// separator (separators other than ',' are skipped before it). Matches every vector
    /// in open-features-tokenization-noopener/noreferrer.html.</summary>
    internal static List<(string Name, string Value)> TokenizeWindowFeatures(string? features)
    {
        var tokens = new List<(string, string)>();
        if (string.IsNullOrEmpty(features)) return tokens;
        var i = 0;
        while (i < features.Length)
        {
            while (i < features.Length && IsFeatureSeparator(features[i])) i++;
            if (i >= features.Length) break;
            var start = i;
            while (i < features.Length && !IsFeatureSeparator(features[i])) i++;
            var name = features[start..i].ToLowerInvariant();
            while (i < features.Length && IsFeatureWhitespace(features[i])) i++;
            var value = "";
            if (i < features.Length && features[i] == '=')
            {
                i++;
                while (i < features.Length && IsFeatureSeparator(features[i]) && features[i] != ',') i++;
                start = i;
                while (i < features.Length && !IsFeatureSeparator(features[i])) i++;
                value = features[start..i].ToLowerInvariant();
            }
            tokens.Add((name, value));
        }
        return tokens;
    }

    /// <summary>A boolean window feature (noopener/noreferrer) is on when its value is
    /// empty, is "yes"/"true", or parses as a non-zero integer (leading digits; trailing
    /// garbage ignored — "1.5" is 1, "0.5" is 0, "error" is an error and stays off).</summary>
    private static bool FeatureFlagOn(string value)
    {
        if (value.Length == 0) return true;
        if (value is "yes" or "true") return true;
        var i = 0;
        if (i < value.Length && value[i] is '-' or '+') i++;
        long result = 0;
        var digits = 0;
        while (i < value.Length && value[i] is >= '0' and <= '9')
        {
            result = result * 10 + (value[i] - '0');
            i++;
            digits++;
        }
        return digits > 0 && result != 0;
    }

    // ---- auxiliary context creation and navigation ----

    private const string BlankDocument = "<!doctype html><html><head></head><body></body></html>";

    /// <summary>Creates the auxiliary browsing context: parses the target URL (or an
    /// about:blank that inherits the opener's origin through the parse address, the same
    /// shape iframe about:blank pages use), sets the browsing context name, wires the
    /// opener relationship unless it was severed, and registers the context in the
    /// opener's group.</summary>
    private AuxiliaryBrowsingContext CreateAuxiliary(string? resolvedUrl, string name, bool severOpener)
    {
        var (w, h) = _engine.ViewportSize;
        var session = _engine.DocumentState?.Session;
        var baseUrl = _engine.DocumentBaseUrl;
        // Rulings-batch-15 (S3 co-sign): the initial about:blank is ALWAYS created
        // synchronously — the context and its engine must exist when open() returns — but
        // its load never dispatches in-line. For open('') the load is DEFERRED to an engine
        // macrotask (fires after the opener's current script); for open(url) it is
        // SUPPRESSED, because the queued navigation replaces the document first and
        // dispatches the single load itself. The URL fetch now happens inside that
        // navigation task; a failed fetch keeps the initial about:blank (NavigateAux's
        // honest-failure path), replacing the old in-line fallback parse.
        var isRealUrl = resolvedUrl is not null && resolvedUrl != "about:blank";
        // The context's name and opener must exist before its first script runs (scripts
        // execute during the parse), so they are armed through the registry's parse-time
        // init rather than set after the parse returns.
        AuxiliaryBrowsingContexts.BeginInit(name, severOpener ? null : _engine,
            isRealUrl ? LoadDispatchMode.Suppress : LoadDispatchMode.Defer);
        Page page;
        try
        {
            page = Parser.ParseChildPage(BlankDocument, true, baseUrl, w, h, session);
            page.IsInitialAboutBlank = true;
            page.Engine.SetCurrentUrl("about:blank");
        }
        finally { AuxiliaryBrowsingContexts.EndInit(); }
        var auxEngine = page.Engine;
        var record = AuxiliaryBrowsingContexts.Register(_engine, auxEngine, page, name, severOpener ? null : _engine);
        auxEngine.OnNavigate = req => NavigateAux(record, req.Url);
        if (isRealUrl)
            // The URL navigation is a macrotask on the auxiliary engine's own queue
            // (co-sign condition 3), drained by the tree pump through P-S4-1. Explicit
            // carry (condition 1): the closure captures the record and URL; NavigateAux
            // re-reads record.Engine at run time — no ambient JsEngine.Instance reads.
            auxEngine.EnqueueMacrotask(() => NavigateAux(record, resolvedUrl!));
        return record;
    }

    /// <summary>Navigates an auxiliary context to a new document: re-parses through the
    /// child-page pipeline, re-points the record, and carries the browsing context name,
    /// opener relationship, and stashed event-handler globals across (HTML §5.2: window.name
    /// persists across navigations). Runs inside a macrotask on the context's engine —
    /// either the queue CreateAuxiliary/open() enqueues (rulings-batch-15) or the engine's
    /// own RequestNavigation deferral — so the parse's in-line load dispatch fires after
    /// the requesting script. WindowProxies follow the record to the new engine
    /// (JsWindowProxy.Target), which retires the old frame-document-identity residual for
    /// auxiliary contexts.</summary>
    private void NavigateAux(AuxiliaryBrowsingContext record, string url)
    {
        var old = record.Engine;
        var (w, h) = old.ViewportSize;
        var session = old.DocumentState?.Session;
        string carriedName;
        try { carriedName = old.RawEngine.GetValue("name").ToString() ?? ""; }
        catch { carriedName = record.Name; }
        // Name and opener are armed before the parse so the new document's scripts see
        // them (window.name persists across navigations; the opener relationship is
        // preserved across a self-navigation — recorded approximation). Handler globals
        // set through a WindowProxy are re-applied to the new engine at creation time
        // (rulings-batch-15), before the parse's load dispatch. The load mode stays
        // Inline: this re-parse already runs inside a macrotask.
        AuxiliaryBrowsingContexts.BeginInit(carriedName, record.Opener,
            handlerNames: record.HandlerNames, handlerSource: old, record: record);
        Page page;
        try
        {
            if (url == "about:blank")
            {
                page = Parser.ParseChildPage(BlankDocument, true, old.DocumentBaseUrl, w, h, session);
                page.IsInitialAboutBlank = true;
                page.Engine.SetCurrentUrl("about:blank");
            }
            else
            {
                try { page = Parser.ParseChildPage(url, false, url, w, h, session); }
                catch { return; } // fetch failed: keep the current document (honest failure)
            }
        }
        finally { AuxiliaryBrowsingContexts.EndInit(); }
        AuxiliaryBrowsingContexts.Rebind(record, old, page.Engine, page);
        page.Engine.OnNavigate = req => NavigateAux(record, req.Url);
    }

    /// <summary>Navigates an iframe context chosen by window.open's target resolution:
    /// re-parses through the same child-page pipeline a script-inserted iframe uses
    /// (parent engine + frame node, so ChildPage, the parent wiring and the sandbox flags
    /// all follow), carries a script-set window.name across, sets the opener the
    /// navigation brings (embedded-opener.html: a context navigated by window.open
    /// reports that opener), and queues the frame element's load event on the parent —
    /// the event the embedder observes.</summary>
    private void NavigateFrame(JsEngine frameEngine, string url, JsEngine? opener)
    {
        var parent = frameEngine.ParentContextEngine;
        if (parent is null || frameEngine.FrameElementWrapper is not JsElement frameElement)
        {
            frameEngine.RequestNavigation(url);
            return;
        }
        var node = frameElement.Node;
        var (w, h) = frameEngine.ViewportSize;
        var session = parent.DocumentState?.Session;
        string carriedName;
        try { carriedName = frameEngine.RawEngine.GetValue("name").ToString() ?? ""; }
        catch { carriedName = ""; }
        node.FrameNavigationVersion++;
        // SetParentContext (which runs inside the parse, before the script loop) reads the
        // browsing context name from the frame element's name attribute — so a script-set
        // window.name is carried by transiently swapping the attribute for the parse and
        // restoring it after. The opener needs no swap: SetParentContext never touches it,
        // so the registry's parse-time init applies it directly.
        var hadNameAttribute = node.Attributes.TryGetValue("name", out var originalName);
        if (carriedName.Length > 0)
            node.Attributes["name"] = carriedName;
        AuxiliaryBrowsingContexts.BeginInit("", opener);
        Page page;
        try
        {
            if (url == "about:blank")
            {
                page = Parser.ParseChildPage(BlankDocument, true, parent.DocumentBaseUrl, w, h, session,
                    parent, node, frameEngine.SandboxFlags);
                page.IsInitialAboutBlank = true;
                page.Engine.SetCurrentUrl("about:blank");
            }
            else
            {
                try
                {
                    page = Parser.ParseChildPage(url, false, url, w, h, session,
                        parent, node, frameEngine.SandboxFlags);
                }
                catch
                {
                    frameEngine.RequestNavigation(url);
                    return;
                }
            }
        }
        finally
        {
            AuxiliaryBrowsingContexts.EndInit();
            if (carriedName.Length > 0)
            {
                if (hadNameAttribute) node.Attributes["name"] = originalName!;
                else node.Attributes.Remove("name");
            }
        }
        var captured = node;
        parent.EnqueueMacrotask(() => EventDispatcher.DispatchToNode(captured, "load", parent, bubbles: false, trusted: true));
    }

    // ---- window-level events ----
    private static bool CaptureOf(JsValue? options) => options switch
    {
        null => false,
        _ when options.IsBoolean() => options.AsBoolean(),
        _ when options.IsObject() => options.AsObject().Get("capture") is { } c && c.IsBoolean() && c.AsBoolean(),
        _ => false,
    };

    public void addEventListener(string type, JsValue? fn, JsValue? options = null)
    {
        var (capture, once) = EventDispatcher.ParseListenerOptions(options, readOnce: true);
        if (fn is null || fn.IsUndefined() || fn.IsNull()) return;
        if (_listeners.Any(l => l.EventType == type && Equals(l.Handler, fn) && l.Capture == capture)) return;
        _listeners.Add(new EventListenerEntry(type, fn, null, capture, once));
    }

    public void removeEventListener(string type, JsValue? fn, JsValue? options = null)
    {
        var (capture, _) = EventDispatcher.ParseListenerOptions(options, readOnce: false);
        if (fn is null || fn.IsUndefined() || fn.IsNull()) return;
        _listeners.RemoveAll(l => l.EventType == type && Equals(l.Handler, fn) && l.Capture == capture);
    }

    /// <summary>The window's slice of a node-targeted dispatch path (DOM §2.9): capture
    /// listeners during capture, bubble listeners plus the on{type} property during bubble.</summary>
    internal bool InvokePathListeners(string type, JsEvent evt, bool capturePhase, JsEngine engine)
    {
        var handled = false;
        var evtVal = JsValue.FromObject(engine.RawEngine, evt);
        foreach (var listener in _listeners.ToList())
        {
            if (listener.EventType != type) continue;
            if (listener.Capture != capturePhase) continue;
            if (evt.ImmediatePropagationStopped) break;
            if (listener.Handler is null || !_listeners.Contains(listener)) continue;
            if (listener.Once) _listeners.Remove(listener);
            try { EventDispatcher.InvokeListener(engine, engine.RawEngine, listener.Handler, evt.currentTarget, evtVal); }
            catch (Exception ex) { engine.ReportListenerError(ex); }
            handled = true;
        }
        if (!capturePhase && !evt.ImmediatePropagationStopped)
            handled |= InvokeWindowOnProperty(type, evtVal);
        return handled;
    }

    /// <summary>Invokes the window's on{type} property handler, if one is set and callable.
    /// <paramref name="evt"/> is whatever the dispatch carries (a JsEvent for path dispatches,
    /// an anonymous event object for the window's own named dispatches).</summary>
    private bool InvokeWindowOnProperty(string type, JsValue evt)
    {
        var property = _engine.RawEngine.GetValue("on" + type);
        if (property.IsUndefined() || property.IsNull() || !property.IsCallable()) return false;
        try
        {
            _engine.RawEngine.Invoke(property, evt);
            return true;
        }
        catch (Exception ex) { _engine.ReportListenerError(ex); return true; }
    }

    /// <summary>Dispatches a window-level event to registered listeners and to the
    /// matching <c>on{type}</c> property if set. <paramref name="evt"/> is the event object
    /// passed to handlers (a JsEvent or plain object).</summary>
    public bool dispatchEvent(JsValue evt)
    {
        var type = evt.IsObject() && evt.AsObject().Get("type") is { } t && !t.IsUndefined()
            ? t.AsString() : "";
        DispatchInternal(type, evt);
        return true;
    }

    /// <summary>Fires a window event by name, building a minimal event object for handlers.</summary>
    internal void DispatchEvent(string type)
    {
        var evt = JsValue.FromObject(_engine.RawEngine, new Dictionary<string, object?>
        {
            ["type"] = type,
            ["target"] = null,
        });
        DispatchInternal(type, evt);
    }

    /// <summary>Fires a window event by name with a pre-built event object (e.g. a JsEvent).</summary>
    /// <summary>Fires a window event by name with a pre-built event object (e.g. a JsEvent).
    /// Rulings-batch-15 (S3 co-sign): the parser's load/pageshow dispatch — the only
    /// callers of this overload with those type names are JsEngine.DispatchLoad — honors
    /// the armed <see cref="LoadDispatchMode"/>: Defer re-queues the dispatch as an engine
    /// macrotask (fires after the opener's current script), Suppress drops it (the initial
    /// about:blank of an open(url) is replaced by the queued navigation, which dispatches
    /// the single load itself). Script dispatchEvent, InvokePathListeners and all other
    /// event types are unaffected.</summary>
    internal void DispatchEvent(string type, JsValue evt)
    {
        if ((type == "load" || type == "pageshow") && _loadMode != LoadDispatchMode.Inline)
        {
            if (_loadMode == LoadDispatchMode.Suppress)
            {
                if (type == "pageshow") _loadMode = LoadDispatchMode.Inline;
                return;
            }
            // Defer: queue in dispatch order (DispatchLoad sends load then pageshow, so
            // the macrotask queue preserves it). The mode resets once pageshow is queued.
            _engine.EnqueueMacrotask(() => DispatchInternal(type, evt));
            if (type == "pageshow") _loadMode = LoadDispatchMode.Inline;
            return;
        }
        DispatchInternal(type, evt);
    }

    /// <summary>HTML postMessage on a window: a same-window post schedules a <c>message</c> event
    /// task on this window (browsers deliver it asynchronously — scripts use it for scheduling).
    /// Cross-context posts go through the iframe WindowProxies, which carry both origins.</summary>
    public void postMessage(JsValue message, JsValue? targetOrigin = null,
        JsValue? transfer = null)
    {
        _engine.CheckPostMessageTargetOrigin(targetOrigin);
        var ports = JsMessagePort.TransferPorts(transfer, _engine.MessagePortContext);
        var cloned = StructuredClone.Clone(_engine.RawEngine, message, _engine.RawEngine);
        _engine.EnqueueMacrotask(() => _engine.DeliverMessage(cloned, _engine.Origin,
            _engine.GetWindowProxy(_engine), ports));
    }

    private void DispatchInternal(string type, JsValue evt)
    {
        // The window AS TARGET (load, hashchange, popstate, direct dispatchEvent): every
        // listener fires in registration order regardless of its capture flag (DOM §2.9
        // at-target), then the on{type} property. "error" listener exceptions are not
        // re-reported (the dispatch itself is the report), so an always-throwing error
        // handler cannot recurse forever.
        foreach (var listener in _listeners.ToList())
        {
            if (listener.EventType != type) continue;
            try { _engine.RawEngine.Invoke(listener.Handler, evt); }
            catch (Exception ex)
            {
                if (type != "error") _engine.ReportListenerError(ex);
                else Console.WriteLine($"[JS window {type}] {ex.Message}");
            }
        }
        if (type == "error" && evt.ToObject() is Dom.JsEvent errorEvent)
        {
            // The legacy error handler may cancel the default report by returning true,
            // exactly like preventDefault() on the event.
            var property = _engine.RawEngine.GetValue("on" + type);
            if (property.IsCallable())
            {
                try
                {
                    var result = _engine.RawEngine.Invoke(property, evt.Get("message"), evt.Get("filename"),
                        evt.Get("lineno"), evt.Get("colno"), evt.Get("error"));
                    if (result.IsBoolean() && result.AsBoolean()) errorEvent.preventDefault();
                }
                catch (Exception ex) { Console.WriteLine($"[JS window {type}] {ex.Message}"); }
            }
            return;
        }
        InvokeWindowOnProperty(type, evt);
    }

    internal bool HasListener(string type) => _listeners.Any(l => l.EventType == type);

    /// <summary>HTML 5.0 REC §11.3.1 obsolete no-op APIs (PR-S2-2a, rulings-batch-14):
    /// <c>window.captureEvents()</c>/<c>window.releaseEvents()</c> exist on the Window
    /// interface and return undefined; the event argument, when given, is ignored. The
    /// document-level twins are S2's custody (JsDocument.cs).</summary>
    public void captureEvents(JsValue? eventArg = null) { }

    /// <summary>Same obsolete no-op as <see cref="captureEvents"/> (REC §11.3.1).</summary>
    public void releaseEvents(JsValue? eventArg = null) { }

    public int setTimeout(JsValue fn, int delay = 0) => AddTimer(fn, Math.Max(0, delay), period: 0);

    public int setInterval(JsValue fn, int delay = 0) => AddTimer(fn, Math.Max(1, delay), period: Math.Max(1, delay));

    private int AddTimer(JsValue fn, int delayMs, int period)
    {
        var id = _nextTimerId++;
        // HTML §8.6 timers: the handler is a Function or a string. A string is compiled and
        // evaluated when the timer fires (so compile errors report to window.onerror asynchronously
        // instead of throwing synchronously inside setTimeout/setInterval).
        var isString = fn.IsString();
        lock (_timerLock)
        {
            _timers[id] = new TimerEntry
            {
                Id = id,
                Due = Stopwatch.GetTimestamp() + MsToTicks(delayMs),
                Period = period,
                Fn = isString ? null : fn,
                SourceCode = isString ? fn.AsString() : null,
            };
            ArmTimerLocked();
        }
        return id;
    }

    private static long MsToTicks(int ms) => (long)(ms * (double)Stopwatch.Frequency / 1000.0);

    private static int TicksToCeilingMs(long ticks) =>
        ticks <= 0 ? 0 : (int)Math.Ceiling(ticks * 1000.0 / Stopwatch.Frequency);

    /// <summary>Arms the one OS timer at the earliest pending deadline (caller holds the lock).</summary>
    private void ArmTimerLocked()
    {
        if (_timers.Count == 0)
        {
            _timer?.Dispose();
            _timer = null;
            return;
        }
        var next = _timers.Values.Min(t => t.Due);
        var due = TicksToCeilingMs(next - Stopwatch.GetTimestamp());
        if (_timer is null)
            _timer = new System.Threading.Timer(_ => OnTimerWake(), null, due, Timeout.Infinite);
        else
            _timer.Change(due, Timeout.Infinite);
    }

    /// <summary>The shared OS timer woke. System.Threading.Timer quantizes due times to whole
    /// milliseconds, so a wake armed for a sub-millisecond remainder (e.g. setTimeout(fn, 1)) can
    /// land just before the high-resolution deadline. Enqueuing the pump then would find nothing
    /// due and leave the callback for a later drain; re-arm instead, so only a genuinely due
    /// deadline reaches the queue.</summary>
    private void OnTimerWake()
    {
        bool due;
        // Stopwatch, not Environment.TickCount64: the latter's ~15.6 ms Windows resolution let
        // a 1 ms timer's OS callback fire before the deadline compared as due, so the callback
        // ran on a later drain (EventLoopTests.PromiseContinuation_RunsAfterTimerCallback).
        var cutoff = Stopwatch.GetTimestamp();
        lock (_timerLock)
        {
            due = _timers.Count > 0 && _timers.Values.Min(t => t.Due) <= cutoff;
            if (!due) ArmTimerLocked();
        }
        if (due) _engine.EnqueueMacrotask(() => ProcessDueTimers(cutoff));
    }

    /// <summary>Runs, in (due, id) order on the UI thread, every timer that had expired when this
    /// pump was QUEUED (<paramref name="cutoff"/>). HTML §8.6 queues a timer's task when it
    /// expires, so a timer expiring while this pump waited behind other tasks must queue behind
    /// them too, not jump ahead with this batch: a pump queued by an early timer used to run a
    /// 20 ms check before a details toggle task queued earlier (lite/html5/details-toggle.html).
    /// Later expiries re-arm the OS timer, which queues a fresh pump at the back of the queue.
    /// Each callback gets its own error containment and microtask checkpoint, so a throwing
    /// timer cannot skip the rest of the due batch.</summary>
    private void ProcessDueTimers(long cutoff)
    {
        List<(JsValue? Fn, string? SourceCode)> due;
        lock (_timerLock)
        {
            var now = Stopwatch.GetTimestamp();
            due = _timers.Values
                .Where(t => t.Due <= cutoff)
                .OrderBy(t => t.Due).ThenBy(t => t.Id)
                .Select(t => (t.Fn, t.SourceCode))
                .ToList();
            foreach (var timer in _timers.Values.Where(t => t.Due <= cutoff).ToList())
            {
                if (timer.OneShot) _timers.Remove(timer.Id);
                else timer.Due = now + MsToTicks(timer.Period);
            }
            ArmTimerLocked();
        }
        foreach (var (fn, sourceCode) in due)
        {
            if (sourceCode is not null)
                _engine.Execute(sourceCode, _engine.CurrentUrl);
            else if (fn is not null)
                _engine.InvokeTimerCallback(fn);
        }
    }

    public void clearTimeout(int id)
    {
        lock (_timerLock)
        {
            if (_timers.Remove(id)) ArmTimerLocked();
        }
    }

    public void clearInterval(int id) => clearTimeout(id);

    /// <summary>Milliseconds until the earliest pending one-shot timer (0 once it is due), or
    /// null when none is pending. A read-only probe for the conformance harness, which lets a
    /// page's load-time timeouts run before its snapshot; it changes no timer.</summary>
    internal double? NextOneShotTimerMs
    {
        get
        {
            lock (_timerLock)
            {
                long? due = null;
                foreach (var timer in _timers.Values)
                    if (timer.OneShot && (due is null || timer.Due < due)) due = timer.Due;
                return due is { } d ? Math.Max(0, (d - Stopwatch.GetTimestamp()) * 1000.0 / Stopwatch.Frequency) : null;
            }
        }
    }

    internal void StopTimers()
    {
        lock (_timerLock)
        {
            _timer?.Dispose();
            _timer = null;
            _timers.Clear();
        }
        _rafCallbacks.Clear();
    }

    // ---- getComputedStyle (Phase 7) ----
    public JsComputedStyle getComputedStyle(JsElement element, string? pseudoElement = null)
    {
        // getComputedStyle reports used values for layout properties (margins/padding/width/...),
        // so the box must be laid out first.
        if (element.Node.DocumentState?.RenderRoot is { } root)
        {
            Parser.RestyleIfSheetsChanged(root);
            Lite.Layout.SiblingStyles.Refresh(root);
        }
        JsEngine.Instance?.EnsureLayout();
        return new JsComputedStyle(element.Node);
    }

    // ---- requestAnimationFrame / cancelAnimationFrame ----
    public int requestAnimationFrame(JsValue fn)
    {
        var id = _nextRafId++;
        _rafCallbacks.Add((id, fn));
        return id;
    }

    public void cancelAnimationFrame(int id)
    {
        _rafCallbacks.RemoveAll(r => r.Id == id);
    }

    // ---- scroll methods ----
    public void scrollTo(int x, int y)
    {
        _engine.ScrollTo(y);
    }

    public void scrollBy(int x, int y)
    {
        _engine.ScrollBy(y);
    }

    public double scrollX => 0;
    public double scrollY => _engine.GetScrollY();
    public double pageXOffset => 0;
    public double pageYOffset => _engine.GetScrollY();

    /// <summary>Invokes all pending RAF callbacks with the given timestamp and clears the queue.</summary>
    internal void FlushRAF(double timestamp)
    {
        if (_rafCallbacks.Count == 0) return;
        var callbacks = _rafCallbacks.ToList();
        _rafCallbacks.Clear();
        foreach (var (_, fn) in callbacks)
        {
            try { _engine.RawEngine.Invoke(fn, timestamp); }
            catch (Exception ex) { Console.WriteLine($"[JS RAF] {ex.Message}"); }
        }
    }
}
