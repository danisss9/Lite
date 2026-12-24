using System.Collections.Concurrent;
using AngleSharp;
using AngleSharp.Css;
using AngleSharp.Dom;
using AngleSharp.Css.Dom;
using Lite.QuickJs;
using Lite.Scripting.Runtime;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using Lite.Network;
using Lite.Scripting.Dom;

namespace Lite.Scripting;

internal class JsEngine : IDisposable
{
    public static JsEngine? Instance { get; internal set; }

    // Maps a raw QuickJS-backed Engine to its owning JsEngine. DOM proxies hold
    // the raw Engine they were created with, so they can reach their page's JsEngine via For(...)
    // instead of the global Instance singleton — essential once multiple pages (iframes) coexist,
    // each with its own engine. Keys are weak so a disposed page's mapping is collected.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Engine, JsEngine> _byRaw = new();

    /// <summary>The JsEngine that owns a given raw JavaScript engine, or null if unknown.</summary>
    public static JsEngine? For(Engine raw) => _byRaw.TryGetValue(raw, out var e) ? e : null;

    private readonly Engine _engine;
    private readonly HttpModuleLoader _moduleLoader;
    private readonly List<JsWorker> _workers = [];
    private bool _disposed;
    private readonly List<(ModuleImportOperation Operation, Action Completed)> _imports = [];
    private readonly Dictionary<JsValue, JsValue> _unhandledRejections = [];
    private readonly HashSet<JsValue> _reportedRejections = [];
    internal event Action<JsValue>? ScriptFailed;
    private readonly JsWindow _jsWindow;

    /// <summary>The window's slice of a node dispatch path (DOM §2.9's first path entry).</summary>
    internal bool WindowPathListeners(string type, Dom.JsEvent evt, bool capture) =>
        _jsWindow.InvokePathListeners(type, evt, capture, this);

    /// <summary>The per-window navigator instance (tests check per-window identity).</summary>
    internal Dom.JsNavigator Navigator => _jsWindow.navigator;
    private readonly Dictionary<JsEngine, Dom.JsWindowProxy> _windowProxies = new();
    private Dom.JsMessagePortContext? _messagePortContext;
    internal Dom.JsMessagePortContext MessagePortContext => _messagePortContext ??= new(this);
    private LayoutNode _root;
    private Viewport? _viewport;

    // ---- navigation state (Phase 2) ----
    /// <summary>The document's current URL. Mutated by location/history without reload for
    /// same-document changes, and tracked across cross-document navigations.</summary>
    public string CurrentUrl { get => DocumentState.Url; private set => DocumentState.Url = value; }
    public Dom.JsHistory History { get; }
    public Dom.JsLocation Location { get; }
    internal JsDocument DocumentFacade { get; private set; }

    /// <summary>The frame open()/write/close() identity: a persisted facade rebinding to the
    /// re-parsed stream becomes this engine's one document facade.</summary>
    internal void SetDocumentFacade(JsDocument facade) => DocumentFacade = facade;
    internal DocumentState DocumentState { get; private set; }
    internal AngleSharp.Dom.IDocument? SourceDocument => DocumentState.Document;
    internal string DocumentBaseUrl => DocumentState.BaseUrl;

    // One JsDocument facade per created IDocument (implementation.createDocument/createHTMLDocument,
    // new Document()): repeated reads and adopted nodes resolve to the SAME facade, so
    // doc.doctype === doctype and element.ownerDocument === doc hold across the engine.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<AngleSharp.Dom.IDocument, JsDocument> _facades = new();

    /// <summary>Registers <paramref name="facade"/> as the one facade over <paramref name="document"/>
    /// and returns it; repeated registrations return the existing facade instead (identity wins).</summary>
    internal JsDocument RegisterFacade(AngleSharp.Dom.IDocument document, JsDocument facade)
        => _facades.GetValue(document, _ => facade);

    /// <summary>The registered facade over a document the engine created, if any.</summary>
    internal JsDocument? FacadeFor(AngleSharp.Dom.IDocument document)
        => _facades.TryGetValue(document, out var facade) ? facade : null;

    /// <summary>Set by the host to update the window title bar when document.title changes.</summary>
    internal Action<string>? OnTitleChange { get; set; }

    /// <summary>Diagnostic boundary log filled by page-injected probes (e.g. the reCAPTCHA live
    /// smoke). Thread-safe because module loads and timers can record from other threads.</summary>
    public List<string> BoundaryLog { get; } = [];
    public void RecordBoundary(string line) { lock (BoundaryLog) BoundaryLog.Add(line); }

    // ---- event loop ----
    // Macrotasks queued by timers/fetch/etc. They are drained on the UI thread so that
    // QuickJS is only ever touched from its owning thread.
    private readonly ConcurrentQueue<Action> _macrotasks = new();

    /// <summary>Raised (possibly from a background thread) when a task is enqueued, so the
    /// host message loop can wake up and drain it.</summary>
    internal event Action? TaskEnqueued;

    /// <summary>Queues a callback to run on the next event-loop turn (UI thread).</summary>
    internal void EnqueueMacrotask(Action task)
    {
        if (_disposed) return;
        _macrotasks.Enqueue(task);
        TaskEnqueued?.Invoke();
    }

    // Work on a pool thread that will queue a macrotask when it finishes (fetch, XHR, worker and
    // script loads). Raised before the work starts and lowered after its task is queued, so a
    // reader that sees zero here also sees that task in the queue.
    private int _backgroundWork;

    /// <summary>Runs <paramref name="work"/> on a pool thread and counts it as pending until it
    /// ends. Work that reports back to the page must queue its macrotask before returning.</summary>
    internal void RunInBackground(Func<Task> work)
    {
        Interlocked.Increment(ref _backgroundWork);
        _ = Task.Run(async () =>
        {
            try { await work().ConfigureAwait(false); }
            finally { Interlocked.Decrement(ref _backgroundWork); }
        });
    }

    private readonly List<WeakReference<Media.IMediaBackend>> _media = [];

    /// <summary>Remembers a media element's backend: a playing one dispatches events on its own.</summary>
    internal void TrackMedia(Media.IMediaBackend backend) => _media.Add(new(backend));

    private bool HasActiveMedia => _media.Any(reference =>
        reference.TryGetTarget(out var backend) && (!backend.Paused || backend.ReadyState == 0));

    internal bool HasPendingTasks => !_macrotasks.IsEmpty || _imports.Count > 0 || _moduleLoader.HasPendingLoads;

    /// <summary>
    /// Runs all currently-queued macrotasks on the calling (UI) thread. Each invocation
    /// drains the QuickJS microtask (Promise) queue automatically. Returns true if any ran.
    /// </summary>
    internal bool DrainTasks()
    {
        FlushMicrotasks();
        bool ran = false;
        // Snapshot the count so tasks enqueued by these tasks run on the next turn, not this one.
        int budget = _macrotasks.Count;
        while (budget-- > 0 && _macrotasks.TryDequeue(out var task))
        {
            try
            {
                task();
                // Per the HTML spec, a microtask checkpoint runs after each task — this is what
                // lets Promise .then() continuations (e.g. from fetch) actually execute.
                FlushMicrotasks();
            }
            catch (Exception ex) { ReportDrainError(ex); }
            ran = true;
        }
        // Deliver any queued observer notifications even when no macrotask ran this turn (e.g. a
        // synchronous DOM mutation followed by an explicit drain).
        Dom.MutationObserverRegistry.DeliverAll(_engine);
        Dom.ResizeObserverRegistry.DeliverAll(_engine);
        Dom.IntersectionObserverRegistry.DeliverAll(_engine);
        return ran;
    }

    /// <summary>Runs one timer callback on the UI thread with a microtask checkpoint after it.
    /// The timer scheduler invokes due callbacks directly (in deadline order) rather than queuing
    /// each as a separate macrotask, so the error containment is shared with <see cref="DrainTasks"/>.</summary>
    internal void InvokeTimerCallback(JsValue fn)
    {
        try
        {
            RawEngine.Invoke(fn);
            FlushMicrotasks();
        }
        catch (Exception ex) { ReportDrainError(ex); }
    }

    private void ReportDrainError(Exception ex)
    {
        // The report itself is cancelable (ReportScriptError); no extra default report here.
        var error = ex is QuickJsException js && js.ErrorValue is { } value
            ? new JsValue(_engine, value.Clone()) : (JsValue)ex.Message;
        ReportScriptError(error);
        if (ex is QuickJsException quickJsError) quickJsError.Dispose();
    }

    /// <summary>The current viewport (layout) size in CSS pixels.</summary>
    internal (int W, int H) ViewportSize => (_jsWindow.innerWidth, _jsWindow.innerHeight);

    /// <summary>Runs any pending Promise continuations (microtask checkpoint). Call after
    /// invoking DOM event handlers so their .then() callbacks run promptly.</summary>
    internal void FlushMicrotasks()
    {
        try
        {
            _engine.ProcessTasks();
            foreach (var item in _imports.ToArray())
            {
                if (!item.Operation.IsCompleted) continue;
                _imports.Remove(item);
                if (item.Operation.IsFaulted) ReportScriptError((JsValue)item.Operation.Error!.Message);
                item.Completed();
            }
            Dom.MutationObserverRegistry.DeliverAll(_engine);
        }
        catch (Exception ex) { Console.WriteLine($"[JS microtask] {ex.Message}"); }
    }

    /// <summary>Set by the host window to perform a page navigation (e.g. form submission).</summary>
    internal Action<NavigationRequest>? OnNavigate { get; set; }

    private Dom.SessionHistory? _sessionHistory;
    /// <summary>Whether the engine's native runtime is torn down (its session-history entry
    /// reads as ownerless once disposed).</summary>
    internal bool IsDisposed { get; private set; }

    /// <summary>Binds the History facade onto the shared session history (the parse calls this
    /// before any script runs; the session seeds/positions the current document's entry next).</summary>
    internal void AdoptSessionHistoryRaw(Dom.SessionHistory shared)
    {
        _sessionHistory = shared;
        History.Adopt(shared);
        _sessionHistory = shared;
    }

    /// <summary>Requests a navigation, deferred onto the event loop so it runs after the
    /// current JS call stack unwinds (and on the UI thread).</summary>
    internal void RequestNavigation(string url) => RequestNavigation(new NavigationRequest(url));

    internal void RequestNavigation(NavigationRequest request)
    {
        // Resolve the handler at run time, not enqueue time: a headless traverse can wire
        // OnNavigate after the parse (scripts already ran) and still receive navigations its
        // scripts requested, matching a host whose message loop starts slightly later.
        EnqueueMacrotask(() => OnNavigate?.Invoke(request));
    }

    /// <summary>Resolves a (possibly relative) URL against the current document URL.
    /// Returns null when <paramref name="url"/> is null.</summary>
    internal string? ResolveAgainstCurrent(string? url)
    {
        if (url is null) return null;
        if (Lite.Network.UrlUtils.IsAbsolute(url) && Uri.TryCreate(url, UriKind.Absolute, out var abs))
            return abs.AbsoluteUri;
        if (Uri.TryCreate(CurrentUrl, UriKind.Absolute, out var baseUri) &&
            Uri.TryCreate(baseUri, url, out var resolved))
            return resolved.AbsoluteUri;
        return url;
    }

    /// <summary>True once history.pushState or replaceState mutated CurrentUrl during this document's
    /// lifetime, so post-parse navigation completion does not clobber it with the initial URL.</summary>
    internal bool UrlMutatedByScript { get; private set; }

    /// <summary>Updates the current URL without firing events or reloading (used by
    /// history.pushState/replaceState).</summary>
    internal void SetCurrentUrl(string url)
    {
        CurrentUrl = url;
        UrlMutatedByScript = true;
    }

    /// <summary>Core navigation entry point used by location setters and assign/replace.
    /// Same-document (fragment-only) changes scroll + fire hashchange and push a history
    /// entry; cross-document changes push a history entry and ask the host to load.</summary>
    internal void Navigate(string url, bool replace)
    {
        var resolved = ResolveAgainstCurrent(url) ?? url;
        var oldUrl = CurrentUrl;

        if (DiffersOnlyByFragment(oldUrl, resolved))
        {
            if (replace) History.replaceState(JsValue.Null, null, resolved);
            else History.pushState(JsValue.Null, null, resolved);
            CurrentUrl = resolved;
            if (!string.Equals(oldUrl, resolved, StringComparison.Ordinal))
            {
                FireHashChange(oldUrl, resolved);
                ScrollToFragment(FragmentOf(resolved));
            }
            return;
        }

        // Cross-document: record the entry as reloadable (the session reloads it on
        // traversal), then ask the host to load.
        if (replace)
            _sessionHistory?.ReplaceCrossDocument(resolved);
        else
        {
            History.pushState(JsValue.Null, null, resolved);
            _sessionHistory?.MarkCurrentCrossDocument();
        }
        RequestNavigation(resolved);
    }

    /// <summary>Dispatches a popstate event with the given state to window listeners.</summary>
    internal void FirePopState(JsValue state)
    {
        try
        {
            var evt = new Dom.JsEvent { state = state };
            evt.Init("popstate");
            _jsWindow.DispatchEvent("popstate", JsValue.FromObject(_engine, evt));
        }
        catch (Exception ex) { Console.WriteLine($"[popstate] {ex.Message}"); }
    }

    /// <summary>Dispatches a hashchange event to window listeners.</summary>
    internal void FireHashChange(string oldUrl, string newUrl)
    {
        try
        {
            var evt = new Dom.JsEvent { oldURL = oldUrl, newURL = newUrl };
            evt.Init("hashchange");
            _jsWindow.DispatchEvent("hashchange", JsValue.FromObject(_engine, evt));
        }
        catch (Exception ex) { Console.WriteLine($"[hashchange] {ex.Message}"); }
    }

    /// <summary>Scrolls the viewport to the element whose id (or name) matches the fragment.</summary>
    internal void ScrollToFragment(string fragment)
    {
        if (string.IsNullOrEmpty(fragment) || _viewport is null) return;
        var target = FindByIdOrName(_root, fragment);
        if (target is not null)
            _viewport.ScrollTo(target.Box.BorderBox.Top);
    }

    private static LayoutNode? FindByIdOrName(LayoutNode node, string id)
    {
        if (node.Id == id || node.Attributes.GetValueOrDefault("name") == id) return node;
        foreach (var child in node.Children)
            if (FindByIdOrName(child, id) is { } found) return found;
        return null;
    }

    internal static bool DiffersOnlyByFragment(string a, string b)
    {
        static string StripFragment(string u)
        {
            var i = u.IndexOf('#');
            return i < 0 ? u : u[..i];
        }
        return StripFragment(a) == StripFragment(b);
    }

    private static string FragmentOf(string url)
    {
        var i = url.IndexOf('#');
        return i < 0 ? "" : url[(i + 1)..];
    }

    /// <summary>Updates the current URL on a host-driven (real) navigation so location/history
    /// reflect the loaded document.</summary>
    internal void NotifyNavigated(string url) => CurrentUrl = url;

    private JsEngine(LayoutNode root, int viewportWidth, int viewportHeight, DocumentState? documentState)
    {
        var baseUrl = documentState?.Address ?? Parser.BaseUrl ?? "about://lite/";
        DocumentState = documentState ?? new DocumentState(Parser.Document, baseUrl, baseUrl, Parser.CssRules.ToArray())
        { Session = new BrowserSession() };
        DocumentState.Bind(root);
        _moduleLoader = new HttpModuleLoader(DocumentBaseUrl, DocumentState.Address, EnqueueMacrotask,
            DocumentState.Session);
        _engine = new Engine();
        _moduleLoader.Bind(_engine);
        _engine.PromiseRejection += (promise, reason, handled) =>
        {
            if (!handled)
            {
                _unhandledRejections[promise] = reason;
                EnqueueMacrotask(() =>
                {
                    if (_unhandledRejections.TryGetValue(promise, out var pending) && _reportedRejections.Add(promise))
                    {
                        // Canceling unhandledrejection treats the promise as handled: no default
                        // report and no later rejectionhandled event.
                        if (DispatchPromiseEvent("unhandledrejection", promise, pending))
                        {
                            _unhandledRejections.Remove(promise);
                            _reportedRejections.Remove(promise);
                        }
                    }
                });
            }
            else if (_unhandledRejections.Remove(promise, out var previous) && _reportedRejections.Remove(promise))
                EnqueueMacrotask(() => DispatchPromiseEvent("rejectionhandled", promise, previous));
        };

        _root = root;
        _byRaw.AddOrUpdate(_engine, this);
        DocumentState.Engine = this;
        CurrentUrl = baseUrl;
        History = new Dom.JsHistory(this, baseUrl);
        Location = new Dom.JsLocation(this);
        _sessionHistory = History.Shared;

        _jsWindow = new JsWindow(this, viewportWidth, viewportHeight);
        var jsDocument = DocumentFacade = new JsDocument(_engine, root);

        _engine.SetValue("console", new JsConsole());
        // The CLR window object is exposed under an internal name; the host shim makes the
        // real `window` an alias for globalThis so `window.foo = x` works (CLR objects reject
        // arbitrary expando assignment, which real pages and test harnesses rely on).
        _engine.SetValue("__jsWindow", _jsWindow);
        _engine.SetValue("document", jsDocument);
        _engine.SetValue("location", Location);
        _engine.SetValue("history", History);
        _engine.SetValue("name", "");
        _engine.SetValue("alert", new Action<object?>(msg => _jsWindow.alert(msg)));

        // frames + window dimensions/scroll are installed as Window.prototype accessors by
        // the static constructor's OnCreated subscription (near the OnCreated event) — NOT as
        // own globalThis accessors, which a top-level `var <name>` declaration cannot shadow
        // (sloppy-mode assignment silently no-ops; the P1 collision class, rulings-batch-s3-7.md,
        // same class as S4's window.closed fix 69b7c5fc).
        _engine.SetValue("scrollTo", new Action<int, int>((x, y) => _jsWindow.scrollTo(x, y)));
        _engine.SetValue("scrollBy", new Action<int, int>((x, y) => _jsWindow.scrollBy(x, y)));
        // window.postMessage is also reachable as a bare global (window === globalThis).
        _engine.SetValue("postMessage", new Action<JsValue, JsValue, JsValue>(
            (message, targetOrigin, transfer) => _jsWindow.postMessage(message, targetOrigin, transfer)));
        _engine.SetValue("__createMessageChannel", new Func<JsMessageChannel>(() => new JsMessageChannel(MessagePortContext)));

        // Timers — delay/id come in as JsValue so a missing/undefined arg (e.g. setTimeout(fn))
        // coerces to 0 instead of throwing a CLR conversion error.
        _engine.SetValue("setTimeout", new Func<JsValue, JsValue, int>((fn, delay) => _jsWindow.setTimeout(fn, ToInt(delay))));
        _engine.SetValue("setInterval", new Func<JsValue, JsValue, int>((fn, delay) => _jsWindow.setInterval(fn, ToInt(delay))));
        _engine.SetValue("clearTimeout", new Action<JsValue>(id => _jsWindow.clearTimeout(ToInt(id))));
        _engine.SetValue("clearInterval", new Action<JsValue>(id => _jsWindow.clearInterval(ToInt(id))));

        // requestAnimationFrame / cancelAnimationFrame
        _engine.SetValue("requestAnimationFrame", new Func<JsValue, int>(fn => _jsWindow.requestAnimationFrame(fn)));
        _engine.SetValue("cancelAnimationFrame", new Action<int>(id => _jsWindow.cancelAnimationFrame(id)));

        // getComputedStyle
        _engine.SetValue("getComputedStyle", new Func<JsElement, string?, JsComputedStyle>(
            (el, pseudo) => _jsWindow.getComputedStyle(el, pseudo)));

        // XMLHttpRequest constructor
        _engine.SetValue("__createXMLHttpRequest", new Func<JsXmlHttpRequest>(() => new JsXmlHttpRequest(this)));

        // URL / URLSearchParams constructors
        _engine.SetValue("URL", typeof(JsUrl));
        _engine.SetValue("URLSearchParams", typeof(JsUrlSearchParams));
        _engine.SetValue("FormData", typeof(JsFormData));
        // The Fetch dependency's constructible interfaces (2014 snapshot). Registration only: the
        // classes live in JsFetch.cs, and the WebIdlInterfaces rows land in the same commit so
        // instanceof and __lite_brand answer for them too.
        _engine.SetValue("Headers", typeof(JsHeaders));
        _engine.SetValue("Response", typeof(JsResponse));
        _engine.SetValue("Request", typeof(JsRequest));

        // Blob and blob: URL registry (File API dependency). Blob URLs resolve during
        // iframe navigation through Parser.ParseChildPage.
        _engine.SetValue("Blob", typeof(JsBlob));
        // File (File API §5.3): new File(fileBits, fileName, options). The class lives in
        // JsFileList.cs; the WebIdlInterfaces row and the File: 'Blob' parents entry
        // already exist so instanceof and the prototype chain answer.
        _engine.SetValue("File", typeof(JsFile));
        // FileReader (File API §6, the 2014 snapshot REC §2.6.2 pins). The class lives in
        // JsFileReader.cs; the WebIdlInterfaces row and the InterfaceBootstrap entries
        // land in the same commit so instanceof and the EMPTY/LOADING/DONE statics answer.
        _engine.SetValue("FileReader", typeof(JsFileReader));
        _engine.SetValue("__createObjectURL", new Func<object, string>(blob =>
            BlobUrlRegistry.Create(blob switch
            {
                JsBlob b => b,
                JsFile f => new JsBlob(f.Bytes, f.BlobType),
                _ => new JsBlob(),
            }, Origin)));
        _engine.SetValue("__revokeObjectURL", new Action<string>(url => BlobUrlRegistry.Revoke(url)));
        _engine.Execute("""
            URL.createObjectURL = __createObjectURL;
            URL.revokeObjectURL = __revokeObjectURL;
            delete globalThis.__createObjectURL;
            delete globalThis.__revokeObjectURL;
            """, "lite/blob-urls.js");

        // navigator
        _engine.SetValue("navigator", new JsNavigator(DocumentState.Session, () => CurrentUrl, _engine));

        // Base64 utilities (HTML5 §6.2)
        _engine.SetValue("atob", new Func<string, string>(Dom.JsBase64.Decode));
        _engine.SetValue("btoa", new Func<string, string>(Dom.JsBase64.Encode));

        var startedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        _engine.SetValue("performance", new Dictionary<string, object?>
        {
            ["timeOrigin"] = (double)startedAt,
            ["now"] = new Func<double>(() => _elapsed.Elapsed.TotalMilliseconds),
            ["timing"] = new Dictionary<string, object?>
            {
                ["navigationStart"] = startedAt,
                ["fetchStart"] = startedAt,
                ["responseStart"] = startedAt,
                ["domLoading"] = startedAt
            },
            ["getEntriesByType"] = new Func<string, object[]>(_ => []),
            ["mark"] = new Action<string>(_ => { }),
            ["measure"] = new Action<string>(_ => { }),
        });

        // Observer registrations belong to the callback's realm. Loading a frame must
        // not clear existing documents' observers or redirect their callbacks.
        _engine.SetValue("MutationObserver", typeof(Dom.JsMutationObserver));

        // ResizeObserver / IntersectionObserver constructors.
        _engine.SetValue("ResizeObserver", typeof(Dom.JsResizeObserver));
        _engine.SetValue("IntersectionObserver", typeof(Dom.JsIntersectionObserver));

        // Canvas script global (S8, patch s8-b4-path2d-global): Path2D constructible host
        // type — ruled 2014-target (Canvas 2D Context CR Aug 2014, REC §4.11.4 reference).
        // The ImageData global constructor is ruled POST-TARGET (integrator §6 ruling
        // 2026-12-22: the 2014 creation path is createImageData()) and is deliberately NOT
        // registered — rulings-batch-s3-6.md R3 amendment. Branding (instanceof) awaits
        // S2's s8-b2-webidl-typemap companion.
        _engine.SetValue("Path2D", typeof(Media.JsPath2D));

        // Event constructors. Each global binds its own JsEvent subclass so the wrapper
        // brands into the right interface prototype (instanceof, toStringTag) and the
        // interface's IDL defaults apply (UIEvent.detail is 0, not null; UIEvent.view is
        // Window?-checked). JsEvent remains the superset all subclasses derive from.
        _engine.SetValue("Event", typeof(JsEvent));
        _engine.SetValue("CustomEvent", typeof(JsCustomEvent));
        _engine.SetValue("UIEvent", typeof(JsUiEvent));
        _engine.SetValue("MouseEvent", typeof(JsMouseEvent));
        _engine.SetValue("KeyboardEvent", typeof(JsKeyboardEvent));
        _engine.SetValue("WheelEvent", typeof(JsWheelEvent));
        _engine.SetValue("PointerEvent", typeof(JsPointerEvent));
        // The remaining UIEvent subinterfaces the reviewed clusters construct directly
        // (uievents/inputevent-constructor, Event-subclasses-init).
        _engine.SetValue("InputEvent", typeof(JsInputEvent));
        _engine.SetValue("FocusEvent", typeof(JsFocusEvent));
        _engine.SetValue("CompositionEvent", typeof(JsCompositionEvent));
        _engine.SetValue("TextEvent", typeof(JsTextEvent));

        // Text track constructors (S8 batch 1, patch s8-b1-jsEngine-constructors): the REC's
        // TextTrackCue(startTime, endTime, text) (§4.7.10.12.5) and TrackEvent(type, {track}).
        // Wrapper branding awaits S2's s8-b1-webidl-typemap companion; TrackEvent
        // script-constructibility carries S8's recorded uncertainty (rulings-batch-s3-6.md R2).
        _engine.SetValue("TextTrackCue", typeof(Media.JsTextTrackCue));
        _engine.SetValue("TrackEvent", typeof(Media.JsTrackEvent));

        // EventTarget base interface — constructible (new EventTarget()) with its own listener list.
        _engine.SetValue("EventTarget", typeof(Dom.JsEventTarget));

        // NodeFilter constants
        _engine.SetValue("NodeFilter", new Dictionary<string, object?>
        {
            ["FILTER_ACCEPT"] = 1,
            ["FILTER_REJECT"] = 2,
            ["FILTER_SKIP"] = 3,
            ["SHOW_ALL"] = unchecked((int)0xFFFFFFFF),
            ["SHOW_ELEMENT"] = 0x1,
            ["SHOW_TEXT"] = 0x4,
            ["SHOW_DOCUMENT"] = 0x100,
            ["SHOW_DOCUMENT_FRAGMENT"] = 0x400,
        });

        // Node type constants
        _engine.SetValue("Node", new Dictionary<string, object?>
        {
            ["ELEMENT_NODE"] = 1,
            ["TEXT_NODE"] = 3,
            ["DOCUMENT_NODE"] = 9,
            ["DOCUMENT_FRAGMENT_NODE"] = 11,
        });

        InstallHostApis();
    }

    /// <summary>Installs Web Storage, fetch, and microtask APIs onto the global object.</summary>
    private void InstallHostApis()
    {
        // ---- Web Storage ----
        var siteKey = "default";
        try
        {
            if (Uri.TryCreate(DocumentState.Address, UriKind.Absolute, out var u))
                siteKey = $"{u.Host}_{u.Port}";
        }
        catch { /* fall back to default site key */ }

        _engine.SetValue("localStorage", JsStorage.CreateLocal(siteKey));
        _engine.SetValue("sessionStorage", new JsStorage());

        // ---- fetch backing function ----
        // S6-P4 (File API §6.6): the fetch shim reads a Request object's captured blob
        // through __getBlobRef (JsRequest.BlobRef — captured at construction, carried by
        // clone; internal, so the shim cannot see it without this registration). The 4th
        // __nativeFetch argument carries that blob back: the native entry takes a URL
        // string, so the blob is re-registered under a fresh unguessable URL and fetched
        // through the existing native path — observable behavior identical to passing the
        // reference directly (the fresh URL never reaches script; the fetch succeeds
        // because the engine holds the blob, not because the revoked URL resolves).
        // BRIDGE, temporary: drop it when S6's JsFetch.Native blob overload lands
        // (patch request docs/html5-phase/patches/s3-b8-s6-native-blob-overload.md).
        _engine.SetValue("__getBlobRef", new Func<JsValue, JsBlob?>(v =>
            v.ToObject() is JsRequest req ? req.BlobRef : null));
        _engine.SetValue("__nativeFetch", new Action<string, JsValue, JsValue, JsValue>(
            (url, opts, cb, blobRef) =>
            {
                if (blobRef.ToObject() is JsBlob blob)
                    url = BlobUrlRegistry.Create(blob);
                JsFetch.Native(this, url, opts, cb);
            }));
        _engine.SetValue("__createWorker", new Func<string, JsWorker>(url =>
        {
            var worker = new JsWorker(this, url);
            _workers.Add(worker);
            return worker;
        }));

        // ---- Encoding API backing functions (TextEncoder/TextDecoder shim below) ----
        _engine.SetValue("__textEncodeUtf8", new Func<string, double[]>(
            s => System.Text.Encoding.UTF8.GetBytes(s).Select(b => (double)b).ToArray()));
        _engine.SetValue("__textResolveEncoding", new Func<string, string?>(
            label => EncodingLabels.CanonicalName(label)));
        _engine.SetValue("__textDecode", new Func<string, double[], string>((canonicalName, bytes) =>
        {
            var raw = new byte[bytes.Length];
            for (var i = 0; i < bytes.Length; i++) raw[i] = (byte)((int)bytes[i] & 0xFF);
            return EncodingLabels.Decode(canonicalName, raw);
        }));

        // ---- The constructible Document/Range/DOMParser interface objects ----
        // The interface bootstrap adopts existing functions, so defining them as plain JS
        // functions BEFORE InstallInterfaceObjects wires Document.prototype/Range.prototype
        // onto the real interface prototypes (instanceof, getPrototypeOf, constructor).
        _engine.SetValue("__lite_newDocument", new Func<object>(() => Dom.JsDomImplementation.NewStandaloneDocument(_engine)));
        _engine.SetValue("__lite_domParseFromString", new Func<string?, string?, object>((s, t) => Dom.JsDomParser.ParseFromString(_engine, s, t)));

        // ---- JS-side shims: fetch() Promise wrapper + queueMicrotask polyfill ----
        _engine.Execute(HostShim);
        _engine.Execute("globalThis.MessageChannel = function MessageChannel() { return __createMessageChannel(); };");

        InstallInterfaceObjects();
    }

    /// <summary>
    /// Installs the Web IDL interface objects (Node, Element, HTMLElement, …) with their
    /// prototype hierarchy, Symbol.toStringTag tags and class constants, and defines
    /// <c>__lite_brand</c>, which host wrappers are routed through at exposure time so
    /// instanceof / constructor.name / Object.prototype.toString behave per spec.
    /// </summary>
    private void InstallInterfaceObjects()
    {
        _engine.Execute(InterfaceBootstrap, "lite/interfaces.js");
        // Re-brand the globals that were exposed before the bootstrap existed.
        _engine.Execute("""
            for (const [g, name] of [['document', 'HTMLDocument'], ['location', 'Location'],
                                     ['history', 'History'], ['navigator', 'Navigator']]) {
              const v = globalThis[g];
              if (v && typeof v === 'object') __lite_brand(v, name);
            }
            """, "lite/brand-globals.js");

        // HTML §4.10.3: the form attributes a submission reads, on the form's own prototype so
        // that other elements keep these names free for page expandos. An empty action is the
        // document's address; method is limited to its known values.
        _engine.SetValue("__lite_formAction", new Func<Dom.JsElement, string>(form =>
            form.Node.Attributes.GetValueOrDefault("action", "") is { Length: > 0 } action
                ? Lite.Network.UrlUtils.Resolve(action, form.Node.DocumentState?.BaseUrl ?? DocumentBaseUrl) ?? action
                : CurrentUrl));
        _engine.Execute("""
            (() => {
              const formAction = globalThis.__lite_formAction;
              delete globalThis.__lite_formAction;
              const reflect = (proto, name, attribute, read) => Object.defineProperty(proto, name, {
                get: read || function () { return this.getAttribute(attribute) || ''; },
                set(value) { this.setAttribute(attribute, String(value)); },
                enumerable: true, configurable: true,
              });
              const form = HTMLFormElement.prototype;
              reflect(form, 'action', 'action', function () { return formAction(this); });
              reflect(form, 'method', 'method', function () {
                return (this.getAttribute('method') || '').toLowerCase() === 'post' ? 'post' : 'get';
              });
              reflect(form, 'target', 'target');
              reflect(form, 'acceptCharset', 'accept-charset');
              reflect(HTMLInputElement.prototype, 'formTarget', 'formtarget');
              reflect(HTMLButtonElement.prototype, 'formTarget', 'formtarget');
            })();
            """, "lite/form-attributes.js");

        // HTML §4.8.1: the Image named constructor. new Image(width?, height?) returns a
        // DETACHED img element with the width/height content attributes set; Image.prototype
        // IS HTMLImageElement.prototype, exposed as a non-writable, non-enumerable,
        // non-configurable own property (html/semantics/embedded-content/the-img-element/
        // Image-constructor.html asserts that exact descriptor). Defined after the bootstrap
        // because it reads HTMLImageElement.prototype; the created element brands itself
        // through the ordinary tag-based projection (img → HTMLImageElement), so
        // Object.getPrototypeOf(new Image()) === HTMLImageElement.prototype holds without
        // any extra wiring. The element binding itself is S2's custody; this is the global
        // registration only.
        _engine.SetValue("__lite_createImage", new Func<object?>(() => DocumentFacade?.createElement("img")));
        _engine.Execute("""
            globalThis.Image = (function (create) {
              return function Image(width, height) {
                const img = create();
                if (width !== undefined) img.setAttribute('width', String(width));
                if (height !== undefined) img.setAttribute('height', String(height));
                return img;
              };
            })(globalThis.__lite_createImage);
            delete globalThis.__lite_createImage;
            Object.defineProperty(Image, 'prototype', {
              value: HTMLImageElement.prototype,
              writable: false, enumerable: false, configurable: false,
            });
            """, "lite/image-constructor.js");

        // HTML §4.10.10 (the option element): the Option named constructor —
        // new Option(text?, value?, defaultSelected?, selected?). PR-S5-1 (S5 batch 1):
        // the constraints harness builds fixtures with new Option('test1', ''). Text
        // appends a Text node when non-empty after String() conversion; value sets the
        // content attribute whenever it is not undefined (an empty string still sets
        // it); defaultSelected sets the selected content attribute (JS truthiness is
        // WebIDL's ToBoolean). The created element brands through the tag projection
        // (option → HTMLOptionElement), so instanceof and getPrototypeOf hold without
        // extra wiring. Selectedness itself — the `selected` IDL attribute with its
        // selectedness/dirtiness flags, which option-element-constructor.html asserts —
        // is element state in JsElement.cs (S2 custody); patch request filed with this
        // batch, those subtests stay red until it lands.
        _engine.SetValue("__lite_createOption", new Func<object?>(() => DocumentFacade?.createElement("option")));
        _engine.SetValue("__lite_createTextNode", new Func<string, object?>(text => DocumentFacade?.createTextNode(text)));
        _engine.Execute("""
            globalThis.Option = (function (create, createText) {
              return function Option(text, value, defaultSelected, selected) {
                const opt = create();
                if (text !== undefined && String(text).length > 0)
                  opt.appendChild(createText(String(text)));
                if (value !== undefined) opt.setAttribute('value', String(value));
                if (defaultSelected) opt.setAttribute('selected', '');
                return opt;
              };
            })(globalThis.__lite_createOption, globalThis.__lite_createTextNode);
            delete globalThis.__lite_createOption;
            delete globalThis.__lite_createTextNode;
            Object.defineProperty(Option, 'prototype', {
              value: HTMLOptionElement.prototype,
              writable: false, enumerable: false, configurable: false,
            });
            """, "lite/option-constructor.js");

        // HTML5 §7.3.3 named access on the Window object:
        // globalThis -> Window.prototype -> WindowProperties -> Object.prototype.
        // WindowProperties is an ordinary object (not a Proxy, because QuickJS's global
        // variable lookup skips ReferenceError when a Proxy sits in globalThis's prototype
        // chain) whose configurable accessors are synced from the document's named elements.
        // Own properties on globalThis and Window.prototype are checked first, so named DOM
        // elements never shadow globals, var/function declarations, or user-assigned properties.
        _engine.SetValue("__lite_namedWindowProperty", new Func<string, object?>(ResolveNamedWindowProperty));
        _engine.Execute("""
            (() => {
              const namedGetter = globalThis.__lite_namedWindowProperty;
              delete globalThis.__lite_namedWindowProperty;
              const baseProto = Object.getPrototypeOf(globalThis);
              const windowProperties = Object.create(baseProto);
              Object.defineProperty(windowProperties, Symbol.toStringTag, {
                value: 'WindowProperties', configurable: true
              });
              globalThis.__lite_addWindowName = (name) => {
                if (name in baseProto || Object.prototype.hasOwnProperty.call(Window.prototype, name)) return;
                Object.defineProperty(windowProperties, name, {
                  configurable: true,
                  enumerable: false,
                  get() { return namedGetter(name); },
                  set(v) {
                    Object.defineProperty(this, name, {
                      value: v, writable: true, enumerable: true, configurable: true
                    });
                  },
                });
              };
              globalThis.__lite_removeWindowName = (name) => {
                delete windowProperties[name];
              };
              Object.setPrototypeOf(Window.prototype, windowProperties);
              Object.setPrototypeOf(globalThis, Window.prototype);
            })();
            """, "lite/window-properties.js");
        _addWindowName = _engine.GetValue("__lite_addWindowName");
        _removeWindowName = _engine.GetValue("__lite_removeWindowName");
        _engine.Execute("delete globalThis.__lite_addWindowName; delete globalThis.__lite_removeWindowName;", "lite/window-properties-cleanup.js");
        SyncWindowNamedProperties();
    }

    private const string InterfaceBootstrap = """
        (() => {
          const __run = (phase, fn) => { try { return fn(); } catch (e) { throw new TypeError('[' + phase + '] ' + e.message); } };
          const hostProto = __run('probe', () => Object.getPrototypeOf(document));
          const parents = {
            EventTarget: null, Node: 'EventTarget', Document: 'Node', HTMLDocument: 'Document',
            // Event is a root interface (DOM §2.2): an event is not itself an EventTarget. It
            // carries the eventPhase constants on both the interface object and the prototype.
            Event: null, CustomEvent: 'Event', UIEvent: 'Event',
            MouseEvent: 'UIEvent', WheelEvent: 'MouseEvent', PointerEvent: 'MouseEvent',
            KeyboardEvent: 'UIEvent',
            DocumentFragment: 'Node', DocumentType: 'Node', CharacterData: 'Node',
            Text: 'CharacterData', Comment: 'CharacterData', ProcessingInstruction: 'CharacterData',
            CDATASection: 'Text',
            Attr: 'Node', Element: 'Node', HTMLElement: 'Element', SVGElement: 'Element',
            // §4.2's fallback for an HTML-namespace name the specification does not define.
            HTMLUnknownElement: 'HTMLElement',
            HTMLHtmlElement: 'HTMLElement', HTMLHeadElement: 'HTMLElement', HTMLBodyElement: 'HTMLElement',
            HTMLFrameSetElement: 'HTMLElement', HTMLTitleElement: 'HTMLElement',
            HTMLBaseElement: 'HTMLElement', HTMLLinkElement: 'HTMLElement', HTMLMetaElement: 'HTMLElement',
            HTMLStyleElement: 'HTMLElement', HTMLScriptElement: 'HTMLElement',
            HTMLIFrameElement: 'HTMLElement', HTMLFrameElement: 'HTMLElement',
            HTMLDivElement: 'HTMLElement', HTMLParagraphElement: 'HTMLElement',
            HTMLSpanElement: 'HTMLElement',
            HTMLImageElement: 'HTMLElement', HTMLInputElement: 'HTMLElement',
            HTMLButtonElement: 'HTMLElement', HTMLFormElement: 'HTMLElement',
            HTMLLabelElement: 'HTMLElement', HTMLFieldSetElement: 'HTMLElement',
            HTMLLegendElement: 'HTMLElement', HTMLSelectElement: 'HTMLElement',
            HTMLDataListElement: 'HTMLElement', HTMLOptGroupElement: 'HTMLElement',
            HTMLOptionElement: 'HTMLElement', HTMLTextAreaElement: 'HTMLElement',
            HTMLOutputElement: 'HTMLElement', HTMLProgressElement: 'HTMLElement',
            HTMLMeterElement: 'HTMLElement', HTMLAnchorElement: 'HTMLElement',
            HTMLAreaElement: 'HTMLElement', HTMLMapElement: 'HTMLElement',
            HTMLTableElement: 'HTMLElement', HTMLTableCaptionElement: 'HTMLElement',
            HTMLTableColElement: 'HTMLElement', HTMLTableSectionElement: 'HTMLElement',
            HTMLTableRowElement: 'HTMLElement', HTMLTableCellElement: 'HTMLElement',
            HTMLUListElement: 'HTMLElement', HTMLOListElement: 'HTMLElement',
            HTMLDListElement: 'HTMLElement', HTMLLIElement: 'HTMLElement',
            HTMLBRElement: 'HTMLElement', HTMLHRElement: 'HTMLElement', HTMLPreElement: 'HTMLElement',
            HTMLQuoteElement: 'HTMLElement', HTMLCanvasElement: 'HTMLElement',
            HTMLMediaElement: 'HTMLElement', HTMLAudioElement: 'HTMLMediaElement',
            HTMLVideoElement: 'HTMLMediaElement', HTMLSourceElement: 'HTMLElement',
            HTMLTrackElement: 'HTMLElement',
            // Text track interfaces (S8 batch 1, patch s8-b1-jsEngine-constructors): the script
            // objects chain under EventTarget, TrackEvent under Event; TextTrackCueList is a
            // plain interface (no EventTarget parent).
            TextTrack: 'EventTarget', TextTrackList: 'EventTarget', TextTrackCue: 'EventTarget',
            TextTrackCueList: null, TrackEvent: 'Event',
            HTMLParamElement: 'HTMLElement',
            HTMLObjectElement: 'HTMLElement', HTMLEmbedElement: 'HTMLElement',
            HTMLAppletElement: 'HTMLElement', HTMLMarqueeElement: 'HTMLElement',
            HTMLDirElement: 'HTMLElement',
            HTMLTemplateElement: 'HTMLElement', HTMLTimeElement: 'HTMLElement',
            HTMLDataElement: 'HTMLElement', HTMLModElement: 'HTMLElement',
            HTMLMenuElement: 'HTMLElement', HTMLDetailsElement: 'HTMLElement',
            HTMLDialogElement: 'HTMLElement', HTMLKeygenElement: 'HTMLElement',
            HTMLFontElement: 'HTMLElement', HTMLHeadingElement: 'HTMLElement',
            HTMLDirectoryElement: 'HTMLElement',
            CustomEvent: 'Event', UIEvent: 'Event', MouseEvent: 'UIEvent',
            WheelEvent: 'MouseEvent', FocusEvent: 'UIEvent', InputEvent: 'UIEvent',
            KeyboardEvent: 'UIEvent', CompositionEvent: 'UIEvent', ProgressEvent: 'Event',
            MessageEvent: 'Event', ErrorEvent: 'Event', HashChangeEvent: 'Event',
            PopStateEvent: 'Event', PageTransitionEvent: 'Event', BeforeUnloadEvent: 'Event',
            StorageEvent: 'Event', CloseEvent: 'Event', AnimationEvent: 'Event',
            TransitionEvent: 'Event',
            DragEvent: 'MouseEvent', TextEvent: 'UIEvent',
            DeviceMotionEvent: 'Event', DeviceOrientationEvent: 'Event',
            TouchEvent: 'UIEvent',
            XMLDocument: 'Document',
            NodeList: null, HTMLCollection: null, HTMLAllCollection: 'HTMLCollection',
            NamedNodeMap: null, DOMTokenList: null, DOMStringMap: null,
            TreeWalker: null, NodeIterator: null, NodeFilter: null, Range: null,
            // PR-S5-4 (S5 batch 2): the Selection interface object. WebIDL gives Selection
            // no [Constructor], so the bootstrap's illegal-constructor global is the
            // spec-correct shape; the TypeMap row for JsSelection already exists, so this
            // line is what activates wrapper branding (getSelection() instanceof Selection).
            // Prototype-level member projection (Selection.prototype.deleteFromDocument
            // etc.) is a program-wide mechanism absent for every host-backed interface —
            // deferred, see rulings-batch-s3-5.md.
            Selection: null,
            Window: null, Location: null, History: null, Storage: null, Navigator: null,
            Screen: null, DOMException: null, CSSStyleDeclaration: null, MediaError: null,
            ValidityState: null, FormData: null, Blob: null, File: 'Blob', FileList: null,
            FileReader: 'EventTarget',
            URL: null, URLSearchParams: null, Headers: null, Response: null, Request: null,
            XMLHttpRequest: null, XMLHttpRequestUpload: null, MessageChannel: null,
            MessagePort: 'EventTarget', TextMetrics: null, DOMRect: null, DOMRectReadOnly: null,
            CanvasRenderingContext2D: null, MutationObserver: null, MutationRecord: null,
            ResizeObserver: null,
            // Canvas script interfaces (S8 patches s8-b4-path2d-global + amended
            // s8-b2-canvas-globals): Path2D's host-bound constructor is registered above and
            // the ctors loop adopts it onto this prototype. ImageData keeps an interface row
            // (prototype + illegal-constructor global): the INTERFACE is 2014-target
            // (§4.11.4.2 — createImageData()/getImageData() return ImageData objects needing
            // branding) while only the constructor global is post-target and stays
            // unregistered (integrator §6 ruling 2026-12-22, refined per S2's
            // rulings-batch-s2-3.md item 5; rulings-batch-s3-6.md R3 amendment).
            ImageData: null, Path2D: null,
          };
          const statics = {
            Event: {
              NONE: 0, CAPTURING_PHASE: 1, AT_TARGET: 2, BUBBLING_PHASE: 3,
            },
            Node: {
              ELEMENT_NODE: 1, ATTRIBUTE_NODE: 2, TEXT_NODE: 3, CDATA_SECTION_NODE: 4,
              ENTITY_REFERENCE_NODE: 5, ENTITY_NODE: 6, PROCESSING_INSTRUCTION_NODE: 7,
              COMMENT_NODE: 8, DOCUMENT_NODE: 9, DOCUMENT_TYPE_NODE: 10,
              DOCUMENT_FRAGMENT_NODE: 11, NOTATION_NODE: 12,
              DOCUMENT_POSITION_DISCONNECTED: 1, DOCUMENT_POSITION_PRECEDING: 2,
              DOCUMENT_POSITION_FOLLOWING: 4, DOCUMENT_POSITION_CONTAINS: 8,
              DOCUMENT_POSITION_CONTAINED_BY: 16, DOCUMENT_POSITION_IMPLEMENTATION_SPECIFIC: 32,
            },
            NodeFilter: {
              FILTER_ACCEPT: 1, FILTER_REJECT: 2, FILTER_SKIP: 3,
              SHOW_ALL: 4294967295, SHOW_ELEMENT: 1, SHOW_ATTRIBUTE: 2, SHOW_TEXT: 4,
              SHOW_CDATA_SECTION: 8, SHOW_ENTITY_REFERENCE: 16, SHOW_ENTITY: 32,
              SHOW_PROCESSING_INSTRUCTION: 64, SHOW_COMMENT: 128, SHOW_DOCUMENT: 256,
              SHOW_DOCUMENT_TYPE: 512, SHOW_DOCUMENT_FRAGMENT: 1024, SHOW_NOTATION: 2048,
            },
            XMLHttpRequest: { UNSENT: 0, OPENED: 1, HEADERS_RECEIVED: 2, LOADING: 3, DONE: 4 },
            FileReader: { EMPTY: 0, LOADING: 1, DONE: 2 },
            MediaError: {
              MEDIA_ERR_ABORTED: 1, MEDIA_ERR_NETWORK: 2, MEDIA_ERR_DECODE: 3,
              MEDIA_ERR_SRC_NOT_SUPPORTED: 4,
            },
            // HTMLTrackElement readyState constants (S8 batch 1, §4.7.9).
            HTMLTrackElement: { NONE: 0, LOADING: 1, LOADED: 2, ERROR: 3 },
          };
          const protos = Object.create(null);
          __run('protos', () => {
            for (const name of Object.keys(parents)) {
              const parent = parents[name];
              const proto = Object.create(parent ? protos[parent] : hostProto);
              Object.defineProperty(proto, Symbol.toStringTag, { value: name, configurable: true });
              protos[name] = proto;
            }
          });
          __run('ctors', () => {
            for (const name of Object.keys(parents)) {
              const proto = protos[name];
              const existing = globalThis[name];
              let ctor;
              if (typeof existing === 'function') {
                // Host-bound constructor (Event, Blob, URL, ...): instances are branded to
                // `proto` at exposure time, so point the visible prototype at it for instanceof.
                ctor = existing;
                let desc = null;
                try { desc = Object.getOwnPropertyDescriptor(ctor, 'prototype'); } catch (e) { }
                if (desc && !desc.writable) {
                  // Class-defined constructor (the Text/Comment shims): its prototype is fixed
                  // and instances chain to it, so adopt it — but wire the interface parent
                  // underneath it. Without the link a branded Text/Comment inherited straight
                  // from Object.prototype and lost every CharacterData/Node member (nodeType,
                  // data, after, …). The toStringTag the interface prototype would have carried
                  // moves onto the adopted object.
                  var adopted = desc.value;
                  protos[name] = adopted;
                  const ifaceParent = parents[name];
                  if (ifaceParent && protos[ifaceParent] && Object.getPrototypeOf(adopted) !== protos[ifaceParent])
                    Object.setPrototypeOf(adopted, protos[ifaceParent]);
                  if (!Object.prototype.hasOwnProperty.call(adopted, Symbol.toStringTag))
                    Object.defineProperty(adopted, Symbol.toStringTag, { value: name, configurable: true });
                  continue;
                }
              } else {
                ctor = function () { throw new TypeError('Illegal constructor: ' + name); };
                Object.defineProperty(ctor, 'name', { value: name, configurable: true });
                globalThis[name] = ctor;
              }
              try {
                ctor.prototype = proto;
              } catch (e) {
                try { Object.defineProperty(ctor, 'prototype', { value: proto, writable: true, enumerable: false, configurable: true }); }
                catch (e2) { /* keep the existing prototype; branding still fixes instances */ }
              }
              Object.defineProperty(proto, 'constructor', { value: ctor, writable: true, enumerable: false, configurable: true });
              const constants = statics[name];
              if (constants) {
                for (const k of Object.keys(constants)) {
                  Object.defineProperty(ctor, k, { value: constants[k], writable: false, enumerable: true, configurable: true });
                  // WebIDL puts interface constants on the prototype object as well as the
                  // interface object (Event.NONE and Event.prototype.NONE both resolve).
                  Object.defineProperty(proto, k, { value: constants[k], writable: false, enumerable: true, configurable: true });
                }
              }
            }
          });
          // Obsolete-element reflection (HTML §15.3.1): the reflected IDL attributes of the
          // marquee/frameset/frame/dir/font elements live on their per-interface prototypes,
          // forwarding to the tag-gated host properties on the element wrapper.
          (function () {
            var obsoleteProps = {
              // HTMLCanvasElement width/height (S8 batch 2, patch s8-b2-canvas-globals
              // amended 2026-12-22): the §4.11.4 numeric content-attribute reflection shares
              // this forwarding mechanism (canvas is not an obsolete interface). The distinct
              // host names are deliberate — a C# `width` member on the element wrapper would
              // shadow the marquee/frameset width shims in this same map on those tags.
              // Answers undefined until S2's s8-b2-canvas-element companion adds the
              // canvasWidth/canvasHeight host properties.
              HTMLCanvasElement: { width: 'canvasWidth', height: 'canvasHeight' },
              HTMLMarqueeElement: {
                behavior: 'marqueeBehavior', bgColor: 'marqueeBgColor',
                direction: 'marqueeDirection', height: 'marqueeHeight',
                hspace: 'marqueeHspace', loop: 'marqueeLoop', scrollAmount: 'marqueeScrollAmount',
                scrollDelay: 'marqueeScrollDelay', trueSpeed: 'marqueeTrueSpeed',
                vspace: 'marqueeVspace', width: 'marqueeWidth',
              },
              HTMLFrameSetElement: {
                cols: 'framesetCols', rows: 'framesetRows',
                bgColor: 'bodyBgColor', link: 'bodyLink', vLink: 'bodyVLink', aLink: 'bodyALink',
              },
              HTMLFrameElement: {
                name: 'frameName', scrolling: 'frameScrolling', src: 'frameSrc',
                frameBorder: 'frameBorder', longDesc: 'frameLongDesc',
                noResize: 'frameNoResize', marginHeight: 'frameMarginHeight',
                marginWidth: 'frameMarginWidth',
              },
              HTMLDirElement: { compact: 'dirCompact' },
              HTMLFontElement: { color: 'fontColor', face: 'fontFace', size: 'fontSize' },
              HTMLScriptElement: { event: 'scriptEvent' },
              HTMLBodyElement: {
                bgColor: 'bodyBgColor', link: 'bodyLink', vLink: 'bodyVLink', aLink: 'bodyALink',
              },
              HTMLTableElement: {
                rows: 'tableRows', tBodies: 'tableBodies', tHead: 'tableHead', tFoot: 'tableFoot', caption: 'tableCaption',
              },
              HTMLTableSectionElement: {
                rows: 'tableSectionRows',
              },
              HTMLTableRowElement: {
                cells: 'tableRowCells',
              },
            };
            var _loop = function (pn) {
              var proto = protos[pn];
              if (!proto) return 'continue';
              var map = obsoleteProps[pn];
              var ks = Object.keys(map);
              for (var k = 0; k < ks.length; k++) {
                (function (key, hostProp) {
                  Object.defineProperty(proto, key, {
                    configurable: true, enumerable: true,
                    get: function () { return this[hostProp]; },
                    set: function (v) { this[hostProp] = v; },
                  });
                })(ks[k], map[ks[k]]);
              }
            };
            for (var pn in obsoleteProps) _loop(pn);
          })();
          globalThis.__lite_brand = (obj, name) => {
            const proto = protos[name];
            if (proto && (typeof obj === 'object' || typeof obj === 'function')) {
              try { Object.setPrototypeOf(obj, proto); } catch (e) { /* frozen or non-extensible */ }
            }
          };
        })();
        """;

    private const string HostShim = """
        (function () {
          globalThis.XMLHttpRequest = function XMLHttpRequest() { return __createXMLHttpRequest(); };
          globalThis.Worker = class Worker {
            constructor(url) { return __createWorker(String(url)); }
          };
          // Constructible Document/Range (DOM §3.5, §5): the bootstrap's ctors loop adopts
          // these plain functions and wires the real interface prototypes. `new Document()`
          // builds an XML document through __lite_newDocument; `new Range()` returns the
          // document's range (start/end at the document, offset 0 per §5's Range constructor).
          if (typeof globalThis.Document !== 'function') {
            globalThis.Document = function Document() { return __lite_newDocument(); };
          }
          if (typeof globalThis.Range !== 'function') {
            globalThis.Range = function Range() { return document.createRange(); };
          }
          if (typeof globalThis.queueMicrotask !== 'function') {
            globalThis.queueMicrotask = function (cb) { Promise.resolve().then(cb); };
          }
          // window === self === globalThis so that `window.foo = x` defines a real global
          // (a CLR window object can't take arbitrary expando properties).
          globalThis.window = globalThis;
          globalThis.self = globalThis;
          // Top-level browsing context: parent/top reference this context, so frame-detection
          // (self !== self.parent) resolves to "not framed". (Real nested contexts: iframe phase.)
          if (!('parent' in globalThis)) globalThis.parent = globalThis;
          if (!('top' in globalThis)) globalThis.top = globalThis;
          // 'frames' is intentionally NOT defaulted here: JsEngine's OnCreated subscription
          // installs it on Window.prototype, and an own data property here would shadow that
          // accessor. Nothing reads frames during the bootstrap.
          if (!('length' in globalThis)) globalThis.length = 0;
          if (!('name' in globalThis)) globalThis.name = '';
          // Window event surface forwards to the CLR window (which owns listener state).
          globalThis.addEventListener = function (t, fn, o) { return __jsWindow.addEventListener(t, fn, o); };
          globalThis.open = function (u, t, f) { return __jsWindow.open(u, t, f); };
          globalThis.getSelection = function () { return document.getSelection(); };
          globalThis.removeEventListener = function (t, fn, o) { return __jsWindow.removeEventListener(t, fn, o); };
          globalThis.dispatchEvent = function (e) { return __jsWindow.dispatchEvent(e); };
          // REC ch. 11 §11.3.1 obsolete no-ops (PR-S2-2a, S2 batch 2): window.captureEvents
          // / releaseEvents must be callable and return undefined (nothing.html asserts
          // exactly that). The host methods are S4's JsWindow half (their batch 14); until
          // it integrates, the forwarder degrades to the spec'd no-op rather than a
          // missing function, and once it lands the call delegates to the host method.
          globalThis.captureEvents = function () {
            return typeof __jsWindow.captureEvents === 'function' ? __jsWindow.captureEvents() : undefined;
          };
          globalThis.releaseEvents = function () {
            return typeof __jsWindow.releaseEvents === 'function' ? __jsWindow.releaseEvents() : undefined;
          };
          // DOMException: name + spec error code, so assert_throws_dom (and page code) can
          // inspect e.name / e.code. Host DOM methods raise these via __lite_domException.
          if (typeof globalThis.DOMException !== 'function') {
            var __domCodes = {
              IndexSizeError: 1, HierarchyRequestError: 3, WrongDocumentError: 4,
              InvalidCharacterError: 5, NoModificationAllowedError: 7, NotFoundError: 8,
              NotSupportedError: 9, InUseAttributeError: 10, InvalidStateError: 11,
              SyntaxError: 12, InvalidModificationError: 13, NamespaceError: 14,
              InvalidAccessError: 15, TypeMismatchError: 17, SecurityError: 18,
              NetworkError: 19, AbortError: 20, URLMismatchError: 21, TimeoutError: 23,
              InvalidNodeTypeError: 24, DataCloneError: 25
            };
            var DOMException = function (message, name) {
              this.message = message === undefined ? '' : String(message);
              this.name = name === undefined ? 'Error' : String(name);
              this.code = __domCodes[this.name] || 0;
            };
            DOMException.prototype = Object.create(Error.prototype);
            DOMException.prototype.constructor = DOMException;
            Object.defineProperty(DOMException.prototype, 'toString',
              { value: function () { return this.name + ': ' + this.message; }, configurable: true, writable: true });
            globalThis.DOMException = DOMException;
          }
          globalThis.__lite_domException = function (name, message) {
            return new globalThis.DOMException(message, name);
          };
          // Channel Messaging API: new MessageChannel() → {port1, port2}. postMessage delivers a
          // 'message' event on the peer port asynchronously (a microtask; the spec allows a task).
          if (typeof globalThis.MessageChannel !== 'function') {
            globalThis.MessageChannel = function MessageChannel() {
              function makePort(peerOwners) {
                var listeners = [];
                var closed = false;
                function fire(event) {
                  var hs = [port.onmessage].concat(listeners);
                  for (var i = 0; i < hs.length; i++)
                    if (typeof hs[i] === 'function')
                      hs[i].call(port, event);
                }
                var port = {
                  onmessage: null,
                  postMessage: function (message) {
                    if (closed) return;
                    var data = message;
                    Promise.resolve().then(function () {
                      if (closed) return;
                      fire({ data: data, type: 'message', target: port, currentTarget: port });
                    });
                  },
                  start: function () { },
                  close: function () { closed = true; },
                  addEventListener: function (type, handler) { if (type === 'message') listeners.push(handler); },
                  removeEventListener: function (type, handler) {
                    if (type !== 'message') return;
                    var i = listeners.indexOf(handler); if (i >= 0) listeners.splice(i, 1);
                  },
                  dispatchEvent: function (event) { fire(event); return true; }
                };
                return port;
              }
              var p1 = makePort();
              var p2 = makePort();
              // Wire cross-delivery: posting on one port fires on the other.
              var orig1 = p1.postMessage.bind(p1), orig2 = p2.postMessage.bind(p2);
              p1.postMessage = function (m) { orig2(m); };
              p2.postMessage = function (m) { orig1(m); };
              this.port1 = p1;
              this.port2 = p2;
            };
          }
          // Encoding API: TextEncoder/TextDecoder (UTF-8, the only required encoding).
          // encode() returns a real Uint8Array; decode() accepts anything array-like.
          if (typeof globalThis.TextEncoder !== 'function') {
            globalThis.TextEncoder = function TextEncoder() { this.encoding = 'utf-8'; };
            TextEncoder.prototype.encoding = 'utf-8';
            TextEncoder.prototype.encode = function (input) {
              return new Uint8Array(__textEncodeUtf8(input === undefined ? '' : String(input)));
            };
            TextEncoder.prototype.encodeInto = function (source, destination) {
              var bytes = this.encode(source);
              var n = Math.min(bytes.length, destination.length);
              for (var i = 0; i < n; i++) destination[i] = bytes[i];
              return { read: source === undefined ? 0 : String(source).length, written: n };
            };
          }
          if (typeof globalThis.TextDecoder !== 'function') {
            globalThis.TextDecoder = function TextDecoder(label, options) {
              var resolved = label === undefined ? 'UTF-8' : __textResolveEncoding(String(label));
              if (!resolved || resolved === 'replacement') {
                throw new RangeError("The encoding label provided ('" + label + "') is invalid.");
              }
              this._canonical = resolved;
              this.encoding = resolved.toLowerCase();
              this.fatal = !!(options && options.fatal);
              this.ignoreBOM = !!(options && options.ignoreBOM);
            };
            TextDecoder.prototype.decode = function (buffer, options) {
              if (buffer == null) return '';
              var b = buffer.buffer ? new Uint8Array(buffer.buffer, buffer.byteOffset || 0, buffer.byteLength) : buffer;
              var n = b.length, parts = new Array(n);
              for (var i = 0; i < n; i++) parts[i] = b[i];
              return __textDecode(this._canonical || 'UTF-8', parts);
            };
          }
          if (typeof globalThis.DOMParser !== 'function') {
            globalThis.DOMParser = class DOMParser {
              parseFromString(str, type) {
                if (arguments.length < 2) throw new TypeError("Failed to execute 'parseFromString' on 'DOMParser': 2 arguments required.");
                var mime = String(type);
                if (mime !== 'text/html' && mime !== 'text/xml' && mime !== 'application/xml' && mime !== 'application/xhtml+xml' && mime !== 'image/svg+xml') {
                  throw new TypeError("Failed to execute 'parseFromString' on 'DOMParser': The provided value '" + mime + "' is not a valid enum value of type SupportedType.");
                }
                return __lite_domParseFromString(String(str), mime);
              }
            };
          }
          // Constructible CharacterData globals (new Comment(data) / new Text(data)) — delegate
          // to the document factories so the result is a normal wrapped node. Class syntax makes
          // a call without `new` throw TypeError, as the spec requires.
          if (typeof globalThis.Comment !== 'function') {
            globalThis.Comment = class Comment {
              constructor(data) { return document.createComment(data === undefined ? '' : String(data)); }
            };
          }
          if (typeof globalThis.Text !== 'function') {
            globalThis.Text = class Text {
              constructor(data) { return document.createTextNode(data === undefined ? '' : String(data)); }
            };
          }
          // Host DOM methods call this to raise a DOMException: throwing in JS (rather than
          // marshalling a CLR exception out) preserves the object so catch(e) sees e.name/e.code.
          globalThis.__lite_throwDom = function (name, message) {
            throw new globalThis.DOMException(message, name);
          };
          // Live window dimensions / scroll offsets / frames are installed on
          // Window.prototype by JsEngine's OnCreated subscription (which runs after this
          // bootstrap), so a top-level `var innerWidth` declaration shadows them exactly as
          // in real browsers instead of silently no-oping against an own globalThis accessor.
          globalThis.fetch = function (url, options) {
            return new Promise(function (resolve, reject) {
              function settle(r) {
                // Fetch §4.5: a network error rejects the fetch promise with a TypeError,
                // not a plain Error (S6-P3; promise_rejects_js compares constructor+name).
                if (r.error) { reject(new TypeError(r.error)); return; }
                // S6-P6 (rulings-batch-s3-9.md): consume the enriched FetchResult
                // DEFENSIVELY — every field is read when present and degrades when
                // absent, so this shim is correct both before and after S6's batch-5
                // native half merges (Window 3).
                function makeResponse() {
                  var hdrs;
                  try { hdrs = new Headers(r.headers || []); }
                  catch (e) {
                    // Defensive fallback: the pre-S6-P6 plain shape.
                    hdrs = {
                      get: function (name) {
                        return String(name).toLowerCase() === 'content-type' ? (r.contentType || null) : null;
                      },
                      has: function (name) {
                        return String(name).toLowerCase() === 'content-type' && !!r.contentType;
                      }
                    };
                  }
                  // The native contentType (blob:/data: URLs) must survive even when the
                  // headers array does not carry it (pre-merge native, or native paths
                  // that only set contentType). The plain-shape fallback has no append;
                  // its get/has already answer contentType.
                  if (r.contentType && hdrs.append && !(hdrs.has && hdrs.has('content-type'))) {
                    try { hdrs.append('content-type', r.contentType); } catch (e) { }
                  }
                  var resp = {
                    ok: r.ok, status: r.status, statusText: r.statusText,
                    // response.url: the final URL, fragment stripped (Fetch §5.4) —
                    // r.responseUrl post-merge, the extracted request URL pre-merge.
                    url: String(r.responseUrl || urlStr).split('#')[0],
                    type: r.responseType || 'basic',
                    redirected: !!r.redirected,
                    bodyUsed: false,
                    headers: hdrs,
                    text: function () { return readBody(function () { return r.body; }); },
                    json: function () { return readBody(function () { return JSON.parse(r.body); }); },
                    arrayBuffer: function () {
                      return readBody(function () { return new TextEncoder().encode(r.body).buffer; });
                    },
                    blob: function () {
                      return readBody(function () { return new Blob([r.body], { type: r.contentType || '' }); });
                    },
                    clone: function () {
                      // Fetch §5.2: cloning a disturbed body throws.
                      if (resp.bodyUsed) throw new TypeError('Cannot clone a disturbed response');
                      return makeResponse();
                    }
                  };
                  function readBody(fn) {
                    if (resp.bodyUsed) return Promise.reject(new TypeError('Body has already been consumed'));
                    resp.bodyUsed = true;
                    try { return Promise.resolve(fn()); } catch (e) { return Promise.reject(e); }
                  }
                  return resp;
                }
                resolve(makeResponse());
              }
              // S6-P4 (File API §6.6, completed in batch 8): a Request object carries its
              // own blob reference; String(request) loses it, so a fetch(Request) after
              // revokeObjectURL routes the reference to the native side through the
              // __getBlobRef registration and the 4th __nativeFetch argument (the binding
              // bridges it; see the registration comment). __nativeFetchWithBlob is
              // supported as an alternative entry point if S6 ever provides one.
              var blobRef = null, urlStr = String(url), fetchOpts = options;
              if (url && typeof url === 'object') {
                if (typeof __getBlobRef === 'function') blobRef = __getBlobRef(url);
                else if (typeof url.__blobRef !== 'undefined') blobRef = url.__blobRef;
                // A wrapped Request stringifies as "[object Request]" (its toStringTag),
                // not "[object Object]" — any "[object ...]" read has lost the URL, so
                // recover it from the projected `url` member (rulings-batch-s3-8.md R1b:
                // the old '[object Object]'-only gate never fired for Requests).
                if (urlStr.charAt(0) === '[') {
                  if (typeof url.url === 'string') urlStr = url.url;
                  else if (typeof url.Url === 'string') urlStr = url.Url;
                }
                // S6-P7 (rulings-batch-s3-10.md R1/R2): a Request object carries
                // mode/credentials/method that the native side reads from options.
                // Merge them in — explicit init options win (Fetch §4.3:
                // fetch(request, init) overrides the request); the Request fills only
                // the gaps. Default Requests carry the native defaults
                // (cors/same-origin/GET), so plain fetch(request) is unchanged.
                var reqMode = url.mode, reqCred = url.credentials, reqMethod = url.method;
                if (typeof reqMode === 'string' || typeof reqCred === 'string' || typeof reqMethod === 'string') {
                  var merged = {};
                  if (fetchOpts && typeof fetchOpts === 'object') {
                    for (var k in fetchOpts) merged[k] = fetchOpts[k];
                  }
                  if (merged.mode === undefined && typeof reqMode === 'string') merged.mode = reqMode;
                  if (merged.credentials === undefined && typeof reqCred === 'string') merged.credentials = reqCred;
                  if (merged.method === undefined && typeof reqMethod === 'string') merged.method = reqMethod;
                  fetchOpts = merged;
                }
              }
              if (blobRef && typeof __nativeFetchWithBlob === 'function') {
                __nativeFetchWithBlob(urlStr, fetchOpts || null, settle, blobRef);
              } else {
                __nativeFetch(urlStr, fetchOpts || null, settle, blobRef || undefined);
              }
            });
          };
          // Structured clone (HTML §8.3): the flat-descriptor serializer runs in the source
          // realm, the materializer in the target realm; the table crosses as a JSON string.
          // Anything outside the clonable set — functions, symbols, DOM wrappers, instances of
          // page classes — throws the clone sentinel, which StructuredClone.Clone turns into
          // DataCloneError (the JSON route dropped functions and leaked source-realm handles).
          // StructuredClone.CopyToPage passes 'shared' and 'isShared': functions and page objects
          // then travel beside the table in that array, and nothing is refused.
          globalThis.__liteCloneSerialize = function (value, shared, isShared) {
            var table = [];
            var seen = new Map();
            function ser(v) {
              if (v === null) return { t: 'null' };
              var tv = typeof v;
              if (tv === 'number') return { t: tv, v: isFinite(v) ? v : String(v) }; // JSON has no NaN
              if (tv === 'string' || tv === 'boolean') return { t: tv, v: v };
              if (tv === 'undefined' || (shared && tv === 'symbol')) return { t: 'undefined' };
              if (shared && (tv === 'function' || (tv === 'object' && isShared(v)))) {
                var at = shared.indexOf(v);
                return { t: 'shared', i: at < 0 ? shared.push(v) - 1 : at };
              }
              if (tv === 'function' || tv === 'symbol') throw { __liteClone: true };
              if (typeof BigInt !== 'undefined' && tv === 'bigint') return { t: 'bigint', v: String(v) };
              if (seen.has(v)) return { t: 'ref', i: seen.get(v) };
              var index = table.length;
              seen.set(v, index);
              if (v instanceof Date) { table.push({ t: 'date', v: v.getTime() }); return { t: 'node', i: index }; }
              if (v instanceof RegExp) { table.push({ t: 'regexp', v: v.source, f: v.flags }); return { t: 'node', i: index }; }
              if (v instanceof Error) { table.push({ t: 'error', n: v.name, m: v.message }); return { t: 'node', i: index }; }
              if (v instanceof Map) {
                table.push({ t: 'map', e: [] });
                var node = table[index];
                v.forEach(function (val, k) { node.e.push([ser(k), ser(val)]); });
                return { t: 'node', i: index };
              }
              if (v instanceof Set) {
                table.push({ t: 'set', e: [] });
                var node = table[index];
                v.forEach(function (val) { node.e.push(ser(val)); });
                return { t: 'node', i: index };
              }
              if (typeof ArrayBuffer !== 'undefined' && v instanceof ArrayBuffer) {
                table.push({ t: 'ab', v: Array.prototype.slice.call(new Uint8Array(v)) });
                return { t: 'node', i: index };
              }
              if (typeof ArrayBuffer !== 'undefined' && ArrayBuffer.isView(v)) {
                table.push({ t: 'typed', c: v.constructor.name, v: Array.prototype.slice.call(v) });
                return { t: 'node', i: index };
              }
              if (Array.isArray(v)) {
                table.push({ t: 'arr', p: {} });
                var node = table[index];
                for (var i = 0; i < v.length; i++) node.p[String(i)] = ser(v[i]);
                return { t: 'node', i: index };
              }
              if (shared || v.constructor === Object || v.constructor === undefined) {
                table.push({ t: 'obj', p: {} });
                var node = table[index];
                var keys = Object.keys(v);
                for (var i = 0; i < keys.length; i++) node.p[keys[i]] = ser(v[keys[i]]);
                return { t: 'node', i: index };
              }
              throw { __liteClone: true };
            }
            var root = ser(value);
            return JSON.stringify({ root: root, table: table });
          };
          globalThis.__liteCloneMaterialize = function (json, shared) {
            var data = JSON.parse(json);
            var table = data.table, root = data.root;
            var made = new Array(table.length);
            function res(d) {
              if (d.t === 'ref') return made[d.i];
              if (d.t === 'node') return build(d.i);
              if (d.t === 'null') return null;
              if (d.t === 'undefined') return undefined;
              if (d.t === 'bigint') return BigInt(d.v);
              if (d.t === 'number') return +d.v;
              if (d.t === 'shared') return shared[d.i];
              return d.v;
            }
            function build(i) {
              if (made[i] !== undefined) return made[i];
              var n = table[i];
              var v;
              if (n.t === 'date') v = new Date(n.v);
              else if (n.t === 'regexp') v = new RegExp(n.v, n.f);
              else if (n.t === 'error') { var E = globalThis[n.n] || Error; v = new E(n.m); }
              else if (n.t === 'map') {
                v = new Map(); made[i] = v;
                for (var j = 0; j < n.e.length; j++) v.set(res(n.e[j][0]), res(n.e[j][1]));
              }
              else if (n.t === 'set') {
                v = new Set(); made[i] = v;
                for (var j = 0; j < n.e.length; j++) v.add(res(n.e[j]));
              }
              else if (n.t === 'ab') v = new Uint8Array(n.v).buffer;
              else if (n.t === 'typed') v = new (globalThis[n.c])(n.v);
              else if (n.t === 'arr') {
                v = []; made[i] = v;
                var ks = Object.keys(n.p);
                for (var j = 0; j < ks.length; j++) v[+ks[j]] = res(n.p[ks[j]]);
              }
              else {
                v = {}; made[i] = v;
                var ks = Object.keys(n.p);
                for (var j = 0; j < ks.length; j++) v[ks[j]] = res(n.p[ks[j]]);
              }
              made[i] = v;
              return v;
            }
            return res(root);
          };
        })();
        """;

    static JsEngine()
    {
        // P1 (rulings-batch-s3-7; same collision class as S4's window.closed fix 69b7c5fc,
        // which their audit flagged for these seven): frames, innerWidth, innerHeight,
        // scrollX, scrollY, pageXOffset, pageYOffset were own getter-only accessors on
        // globalThis. A top-level `var <name>` declaration cannot shadow an OWN accessor —
        // the sloppy-mode assignment silently no-ops and reads keep returning the getter
        // (the DomTests dialog P1 class). WebIDL places these attributes on the Window
        // interface; with Object.setPrototypeOf(globalThis, Window.prototype)
        // (lite/window-properties.js) a PROTOTYPE accessor is shadowed by global
        // var/function declarations exactly as in real browsers. OnCreated fires after the
        // bootstrap has created Window.prototype and wired the chain, before any page
        // script; every engine is created through JsEngine.Create, which fires it exactly
        // once. The getters close over their own engine (explicit carry, no ambient reads).
        OnCreated += engine =>
        {
            try
            {
                engine.RawEngine.SetValue("__getFrames", new Func<Dictionary<string, object>>(() => engine.GetFrameProxies(engine)));
                engine.RawEngine.SetValue("__innerWidth", new Func<int>(() => engine._jsWindow.innerWidth));
                engine.RawEngine.SetValue("__innerHeight", new Func<int>(() => engine._jsWindow.innerHeight));
                engine.RawEngine.SetValue("__scrollX", new Func<double>(() => engine._jsWindow.scrollX));
                engine.RawEngine.SetValue("__scrollY", new Func<double>(() => engine._jsWindow.scrollY));
                engine.RawEngine.Execute("""
                    Object.defineProperty(Window.prototype, 'frames', { configurable: true, get: __getFrames });
                    Object.defineProperty(Window.prototype, 'innerWidth', { get: __innerWidth, configurable: true });
                    Object.defineProperty(Window.prototype, 'innerHeight', { get: __innerHeight, configurable: true });
                    Object.defineProperty(Window.prototype, 'scrollX', { get: __scrollX, configurable: true });
                    Object.defineProperty(Window.prototype, 'scrollY', { get: __scrollY, configurable: true });
                    Object.defineProperty(Window.prototype, 'pageXOffset', { get: __scrollX, configurable: true });
                    Object.defineProperty(Window.prototype, 'pageYOffset', { get: __scrollY, configurable: true });
                    delete globalThis.__getFrames;
                    delete globalThis.__innerWidth;
                    delete globalThis.__innerHeight;
                    delete globalThis.__scrollX;
                    delete globalThis.__scrollY;
                    """, "lite/window-prototype-accessors.js");
            }
            catch { /* a globals failure must not break engine creation */ }
        };
    }

    /// <summary>Raised after an engine is created but before any page scripts execute.
    /// Lets a host (e.g. the conformance harness) install globals like result reporters.</summary>
    internal static event Action<JsEngine>? OnCreated;

    public static JsEngine Create(LayoutNode root, int viewportWidth = 800, int viewportHeight = 600,
        DocumentState? documentState = null)
    {
        Instance = new JsEngine(root, viewportWidth, viewportHeight, documentState);
        OnCreated?.Invoke(Instance);
        return Instance;
    }

    /// <summary>K1 slice 2a: a parse-phase engine (created mid-parse for a live parser-inserted
    /// script) BECOMES the page's engine: the runtime, its globals, registered event handlers,
    /// timers and module loader carry over, and only the projection root and document state are
    /// swapped for the render tree the post-parse Traverse built. Without adoption a second
    /// engine would replace this one and everything a mid-parse script registered (an onload
    /// handler, a global, a microtask) would silently vanish. Identity note: wrappers a script
    /// captured mid-parse (ForDomNode projections over the parse-phase DocumentState) stay valid
    /// views of the same DOM nodes but keep their empty-children projection; comparing them
    /// against the post-parse wrappers by identity reads unequal. The parse-phase engine is
    /// already the static Instance (child-frame parses save/restore it), so no OnCreated re-run.
    /// Returns the engine for the pipeline's existing `var jsEngine = ...` shape.</summary>
    internal JsEngine Adopt(LayoutNode newRoot, DocumentState newState)
    {
        LiveParserMode = false;
        var previousState = DocumentState;
        newState.Bind(newRoot);
        newState.Engine = this;
        if (previousState.ActiveElement is { } prevActive)
            newState.ActiveElement = prevActive.DomNode is { } activeDom
                ? newState.FindBound(activeDom) ?? prevActive
                : prevActive;
        if (UrlMutatedByScript)
            newState.Url = CurrentUrl;
        DocumentState = newState;
        _root = newRoot;
        DocumentFacade.Adopt(newRoot, newState.Document);
        return this;
    }

    /// <summary>Raised after every classic script run, whichever path ran it: the post-parse
    /// <see cref="Execute(string, string, string?)"/> pump and the K1 live parser-inserted and
    /// written-script paths alike. A host that waits for a script-defined global (the WPT
    /// harness attaches its reporter once testharness.js has defined add_completion_callback)
    /// would otherwise never hear about a page whose scripts all ran live.</summary>
    internal event Action<JsEngine>? ScriptExecuted;

    public void Execute(string script) => Execute(script, DocumentBaseUrl);    /// <summary>The script element currently being executed (HTML §4.11.1): exposed as
    /// <c>document.currentScript</c>. Cleared for timers, microtasks, and module code.</summary>
    internal LayoutNode? CurrentScriptNode { get; private set; }
    /// <summary>The raw source after the currently executing parser-inserted script (up to the
    /// next script start): document.write appends it so a write that leaves a tag, entity or
    /// rawtext run open is completed by the words that followed the script in the source.</summary>
    internal string? CurrentScriptContinuation { get; set; }
    /// <summary>K1 slice 1: true on a parse-phase engine while an inline parser-inserted script
    /// executes in position (the fork's parse loop is paused inside HandleScript). JsDocument's
    /// write routes to the fork's Document.Write in this mode, splicing the LIVE token stream at
    /// the insertion point instead of driving the post-parse write-region emulation.</summary>
    internal bool LiveParserMode { get; set; }
    /// <summary>K1 slice 1: runs an inline parser-inserted classic script in position, while the
    /// fork's parse loop waits on this engine inside HandleScript. The script element's
    /// projection supplies document.currentScript; the error reporting mirrors Execute.</summary>
    internal void ExecuteLiveParserScript(IElement scriptEl, string code, string sourceUrl)
    {
        if (string.IsNullOrWhiteSpace(code)) return;
        var previousScript = CurrentScriptNode;
        var previousLive = LiveParserMode;
        LiveParserMode = true;
        try
        {
            SyncWindowNamedProperties();
            CurrentScriptNode = DocumentState.ForDomNode(scriptEl);
            _engine.Execute(code, sourceUrl);
        }
        catch (JavaScriptException ex) { ReportScriptError(ex.Error); }
        catch (QuickJsException ex)
        {
            ReportScriptError(ex.ErrorValue is { } value ?
            new JsValue(_engine, value.Clone()) : (JsValue)ex.Message); ex.Dispose();
        }
        catch (Exception ex) { ReportScriptError((JsValue)ex.Message); }
        finally
        {
            CurrentScriptNode = previousScript;
            LiveParserMode = previousLive;
            FlushMicrotasks(); ScriptExecuted?.Invoke(this);
        }
    }
    /// <summary>K1: runs a written script's code during the live write's sync flush (WPT
    /// document-write/script_002). The tokenizer-built element does not exist yet, so
    /// document.currentScript is null for the sync pass (recorded residual); LiveParserMode is
    /// armed so a write inside the written script takes the live route, and the error reporting
    /// mirrors Execute.</summary>
    internal void ExecuteWrittenScriptCode(string code, string sourceUrl)
    {
        if (string.IsNullOrWhiteSpace(code)) return;
        var previousScript = CurrentScriptNode;
        var previousLive = LiveParserMode;
        LiveParserMode = true;
        try
        {
            _engine.Execute(code, sourceUrl);
        }
        catch (JavaScriptException ex) { ReportScriptError(ex.Error); }
        catch (QuickJsException ex)
        {
            ReportScriptError(ex.ErrorValue is { } value ?
            new JsValue(_engine, value.Clone()) : (JsValue)ex.Message); ex.Dispose();
        }
        catch (Exception ex) { ReportScriptError((JsValue)ex.Message); }
        finally
        {
            CurrentScriptNode = previousScript;
            LiveParserMode = previousLive;
            FlushMicrotasks(); ScriptExecuted?.Invoke(this);
        }
    }
    private LayoutNode? FindScriptNode(string script, string sourceUrl, string? alsoMatchUrl)
    {
        var stack = new Stack<LayoutNode>();
        stack.Push(_root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (n.TagName == "SCRIPT")
            {
                if (n.Attributes.GetValueOrDefault("src") is { Length: > 0 } src)
                {
                    var resolved = ResolveAgainstCurrent(src);
                    if (resolved == sourceUrl || resolved == alsoMatchUrl) return n;
                }
                else if (ScriptTextOf(n) == script) return n;
            }
            foreach (var c in n.Children) stack.Push(c);
        }
        return null;
    }

    /// <summary>A script element's source text: its own raw text (script is a raw-text element;
    /// the parser stores inline code unnormalized) or, after dynamic edits, its #text children.</summary>
    private static string ScriptTextOf(Lite.Models.LayoutNode n) =>
        n.Children.Count == 0 ? n.Text
            : string.Concat(n.Children.Where(c => c.TagName == "#text").Select(c => c.Text));

    internal void Execute(string script, string sourceUrl, string? requestedUrl = null)
    {
        if (Environment.GetEnvironmentVariable("LITE_TRACE_MSG") == "1" && script.TrimStart().StartsWith("globalThis.unexpected"))
        {
            Console.WriteLine($"[host-exec] engine={GetHashCode():X}\n  stack: {Environment.StackTrace}");
        }
        if (string.IsNullOrWhiteSpace(script)) return;
        SyncWindowNamedProperties();
        var previousScript = CurrentScriptNode;
        CurrentScriptNode = FindScriptNode(script, sourceUrl, requestedUrl);
        var previousFollowing = _parserFollowing;
        _parserFollowing = ParserFollowing(CurrentScriptNode?.DomNode as IElement);
        try { _engine.Execute(script, sourceUrl); }
        catch (JavaScriptException ex) { ReportScriptError(ex.Error); }
        catch (QuickJsException ex)
        {
            ReportScriptError(ex.ErrorValue is { } value ?
            new JsValue(_engine, value.Clone()) : (JsValue)ex.Message); ex.Dispose();
        }
        catch (Exception ex) { ReportScriptError((JsValue)ex.Message); }
        finally
        {
            // Restore (and clear for microtasks) before the checkpoint, matching the spec where
            // promise continuations queued by the script no longer see a current script.
            CurrentScriptNode = previousScript;
            _parserFollowing = previousFollowing;
            FlushMicrotasks(); ScriptExecuted?.Invoke(this);
        }
    }

    /// <summary>The scripts of an XML document run when all of it has been parsed, but each belongs at
    /// its own place: what it appends to an element still open there comes before what the parser adds
    /// next (cascade-import-dynamic-001: a style sheet appended by a script in the head stands before the
    /// head's next one, §6.4.1). Per open element, the first node the parser added after the script.</summary>
    private Dictionary<INode, INode>? _parserFollowing;

    private Dictionary<INode, INode>? ParserFollowing(IElement? script)
    {
        if (script is null || DocumentState.ParserContext is not { IsXmlDocument: true } ||
            script.HasAttribute("src") && (script.HasAttribute("defer") || script.HasAttribute("async"))) return null;
        var following = new Dictionary<INode, INode>();
        for (INode node = script; node.Parent is { } parent; node = parent)
            if (node.NextSibling is { } next) following[parent] = next;
        return following;
    }

    /// <summary>Where a node appended to <paramref name="parent"/> goes: before this node, or last when null.</summary>
    internal INode? AppendBefore(INode parent, INode child) =>
        _parserFollowing?.GetValueOrDefault(parent) is { } next && ReferenceEquals(next.Parent, parent) &&
        !ReferenceEquals(next, child) ? next : null;

    private readonly Dictionary<string, JsValue> _eventHandlerAttributes = new(StringComparer.Ordinal);

    /// <summary>
    /// Runs an event handler content attribute (HTML §8.1.5.1): the attribute value is the body of
    /// a function whose single formal parameter is named <c>event</c> and whose <c>this</c> is the
    /// element the attribute sits on. Executing the value as a bare script instead — as Lite used to —
    /// left <c>event</c> undeclared, so every <c>onclick="event.preventDefault()"</c> style handler
    /// threw a ReferenceError that surfaced on window.onerror.
    /// </summary>
    internal void ExecuteEventHandler(string code, JsValue thisValue, JsValue eventArg)
    {
        if (string.IsNullOrWhiteSpace(code)) return;
        try
        {
            if (!_eventHandlerAttributes.TryGetValue(code, out var handler))
            {
                // The trailing newline keeps a body ending in a line comment from swallowing the brace.
                handler = _engine.Evaluate("(function (event) {" + code + "\n})");
                // A page that writes a fresh handler string on every event would otherwise grow the
                // cache without bound; documents reuse a handful of attribute values in practice.
                if (_eventHandlerAttributes.Count >= 256) _eventHandlerAttributes.Clear();
                _eventHandlerAttributes[code] = handler;
            }
            _engine.Call(handler, thisValue, eventArg);
        }
        catch (JavaScriptException ex) { ReportScriptError(ex.Error); }
        catch (QuickJsException ex)
        {
            ReportScriptError(ex.ErrorValue is { } value ?
            new JsValue(_engine, value.Clone()) : (JsValue)ex.Message); ex.Dispose();
        }
        catch (Exception ex) { ReportScriptError((JsValue)ex.Message); }
        finally { FlushMicrotasks(); }
    }

    /// <summary>Registers an inline module's source under a specifier so it can be imported.</summary>
    internal void AddModule(string specifier, string code, string? sourceUrl = null)
    {
        _moduleLoader.Add(specifier, code);
        if (sourceUrl is not null) _moduleLoader.RegisterSourceUrl(specifier, sourceUrl);
    }

    /// <summary>Imports (evaluates) a module by specifier. The loader fetches src modules.</summary>
    internal void ImportModule(string specifier)
    {
        var operation = _moduleLoader.StartImport(specifier);
        _imports.Add((operation, () => { }));
        FlushMicrotasks();
    }

    internal void RunDeferredScripts(IReadOnlyList<Parser.ScriptRecord> scripts, Action completed)
    {
        var index = 0;
        foreach (var script in scripts.Where(s => s.IsModule && s.Code is not null))
            AddModule(script.Url, script.Code!, script.Inline ? DocumentBaseUrl : null);
        Continue();
        void Continue()
        {
            while (index < scripts.Count)
            {
                var script = scripts[index++];
                if (!script.IsModule) { Execute(script.Code!, script.Url, script.RequestedUrl); continue; }
                // The root module fetch carries the script element's credentials mode and the
                // document URL as its referrer; its descendant graph inherits the credentials.
                var options = new ModuleFetchOptions(DocumentState.Address,
                    ModuleFetchOptions.CredentialsFor(script.CrossOrigin));
                var operation = _moduleLoader.StartImport(script.Url, options);
                _engine.ProcessTasks();
                if (!operation.IsCompleted) { _imports.Add((operation, Continue)); return; }
                if (operation.IsFaulted) ReportScriptError((JsValue)operation.Error!.Message);
            }
            completed();
        }
    }

    private void ReportScriptError(JsValue error)
    {
        // The window error event is cancelable: a listener (or a returning-true onerror)
        // prevents the default report to the diagnostics log and console.
        var evt = new Dom.JsEvent();
        evt.Init("error", false, true);
        evt.isTrusted = true;
        evt.message = error.ToString();
        evt.error = error;
        var (filename, line, column) = LocateError(error);
        evt.filename = filename ?? CurrentUrl;
        evt.lineno = line;
        evt.colno = column;
        _jsWindow.DispatchEvent("error", JsValue.FromObject(_engine, evt));
        if (!evt.DefaultPrevented)
        {
            DocumentState.Session?.Diagnostics.Enqueue($"javascript {CurrentUrl}: {error}");
            ScriptFailed?.Invoke(error);
            Console.WriteLine($"[JS Error] {error}");
        }
    }

    /// <summary>Pulls a source location out of an error's stack trace (QuickJS frames look like
    /// "at fn (filename:line:column)"). Falls back to the current document URL at 1:1.</summary>
    private (string? Filename, long Line, long Column) LocateError(JsValue error)
    {
        try
        {
            if (error.IsObject())
            {
                var stack = error.Get("stack");
                if (stack.IsString())
                {
                    var match = System.Text.RegularExpressions.Regex.Match(
                        stack.AsString(), @"\(([^()]+?):(\d+):(\d+)\)");
                    if (match.Success)
                {
                    // Unnamed eval sources report against the document, like browsers do.
                    var frame = match.Groups[1].Value;
                    return (frame is "<eval>" or "" ? null : frame,
                        long.Parse(match.Groups[2].Value), long.Parse(match.Groups[3].Value));
                }
                }
            }
        }
        catch { /* location is best-effort */ }
        return (null, 1, 1);
    }

    /// <summary>Reports an exception thrown by an event callback (listener or handler property)
    /// through the standard script error path, as HTML's "report the exception" requires.</summary>
    internal void ReportListenerError(Exception exception)
    {
        if (exception is QuickJsException quickJs && quickJs.ErrorValue is { } value)
        {
            ReportScriptError(new JsValue(_engine, value.Clone()));
            quickJs.Dispose();
        }
        else ReportScriptError((JsValue)exception.Message);
    }

    private bool DispatchPromiseEvent(string type, JsValue promise, JsValue reason)
    {
        var evt = new Dom.JsEvent();
        evt.Init(type, false, type == "unhandledrejection");
        evt.isTrusted = true;
        evt.promise = promise;
        evt.reason = reason;
        _jsWindow.DispatchEvent(type, JsValue.FromObject(_engine, evt));
        return evt.DefaultPrevented;
    }

    internal void CancelModuleLoads()
    {
        _moduleLoader.Dispose();
        foreach (var child in NestedEngines()) child.CancelModuleLoads();
    }

    public void Dispose()
    {
        IsDisposed = true;
        if (_disposed) return;
        _disposed = true;
        foreach (var child in NestedEngines().ToArray()) child.Dispose();
        foreach (var worker in _workers) worker.terminate();
        _workers.Clear();
        _jsWindow.StopTimers();
        _moduleLoader.Dispose();
        while (_macrotasks.TryDequeue(out _)) { }
        _imports.Clear();
        _unhandledRejections.Clear();
        _reportedRejections.Clear();
        _byRaw.Remove(_engine);
        if (ReferenceEquals(Instance, this)) Instance = null;
        _engine.Dispose();
    }

    /// <summary>Brings the projection up to the parser's progress. A script that runs while the
    /// page is still parsing sees the whole DOM so far, but nodes are only projected on demand,
    /// one at a time: an API that walks a projected node's parents or children must call this
    /// first. Once parsing is over it does nothing.</summary>
    internal void EnsureLiveProjection()
    {
        if (LiveParserMode && !_layingOut) Parser.RefreshLiveProjection(this);
    }

    /// <summary>
    /// Runs layout so geometry queries (getBoundingClientRect / offset*/client*) reflect the
    /// current DOM and styles. In a real window the paint loop lays out every frame; in headless
    /// use (tests, the conformance harness) nothing else triggers layout, so script-time geometry
    /// reads would otherwise see zero boxes. Layout is idempotent, so an extra call is safe.
    /// </summary>
    internal void EnsureLayout()
    {
        if (_layingOut) return; // guard against re-entrancy
        _layingOut = true;
        try
        {
            if (LiveParserMode)
                Parser.RefreshLiveProjection(this);
            Lite.Layout.BoxEngine.Layout(_root, _jsWindow.innerWidth, _jsWindow.innerHeight);
            EnsureChildPageLayouts(_root);
        }
        catch (Exception ex) { Console.WriteLine($"[layout-on-demand] {ex.Message}"); }
        finally { _layingOut = false; }
    }
    private bool _layingOut;

    /// <summary>
    /// Lays out nested browsing contexts the way the paint path does (PaintIframe →
    /// DrawToBitmap → BoxEngine.Layout at the frame's content-box size, Drawer.cs). Headless
    /// use (tests, the conformance harness) has no paint, so without this recursion a
    /// script-time geometry/computed-style read — which triggers EnsureLayout through the
    /// static JsEngine.Instance (JsWindow.getComputedStyle) — never lays out child roots and
    /// sees zero boxes (rulings-batch-s7-4.md P2; S1's batch-15 finding). Mirrors PaintIframe
    /// exactly: minimum 1×1, ViewportHeight synced, display:none subtrees skipped (paint never
    /// lays those out either), recursion into nested frames. Deliberately does NOT call the
    /// child engine's own EnsureLayout — that would lay out at the parse-time
    /// innerWidth/innerHeight, not the frame's actual content box. Script-visible
    /// innerWidth/innerHeight sync for child windows is a separate question (flagged to S2).
    /// </summary>
    private static void EnsureChildPageLayouts(LayoutNode node)
    {
        if (node.GetDisplay() == DisplayType.None) return; // mirror PaintNode's early return
        foreach (var child in node.Children)
            EnsureChildPageLayouts(child);
        if (node.ChildPage is not { } page)
            return;
        var content = node.Box.ContentBox;
        int cw = Math.Max(1, (int)Math.Round(content.Width));
        int ch = Math.Max(1, (int)Math.Round(content.Height));
        page.Viewport.ViewportHeight = ch;
        Lite.Layout.BoxEngine.Layout(page.Root, cw, ch);
        EnsureChildPageLayouts(page.Root);
    }

    /// <summary>The document's origin (scheme://host:port), or "null" for non-hierarchical
    /// schemes (about:, data:). Used as the <c>origin</c> on cross-context message events.</summary>
    /// <summary>The sandboxing flag set this page was loaded with (HTML §6.5) — null when
    /// unsandboxed. Enforcement reads these instead of re-parsing the iframe attribute.</summary>
    internal HashSet<string>? SandboxFlags { get; set; }
    internal bool SandboxAllowsScripts => SandboxFlags is null || SandboxFlags.Contains("allow-scripts");
    internal bool SandboxAllowsSameOrigin => SandboxFlags is null || SandboxFlags.Contains("allow-same-origin");
    internal bool SandboxAllowsPopups => SandboxFlags is null || SandboxFlags.Contains("allow-popups");

    internal string Origin
    {
        get
        {
            // A sandboxed page without allow-same-origin carries an opaque origin: every
            // same-origin comparison against it fails (HTML §6.5.2).
            if (!SandboxAllowsSameOrigin) return "null";
            try
            {
                var addr = DocumentState.Address;
                if (addr.StartsWith("blob:", StringComparison.OrdinalIgnoreCase))
                    addr = addr[5..];
                return Uri.TryCreate(addr, UriKind.Absolute, out var u) && u.IsAbsoluteUri && !u.IsFile && u.Host.Length > 0
                    ? u.GetLeftPart(UriPartial.Authority)
                    : "null";
            }
            catch { return "null"; }
        }
    }

    /// <summary>Whether THIS engine and <paramref name="other"/> are same-origin under the
    /// sandboxing rules: two opaque origins are never same-origin, including two pages both
    /// sandboxed without allow-same-origin (HTML §6.5.2).</summary>
    internal bool IsSameOriginAs(JsEngine other)
    {
        if (other is null) return false;
        if (!SandboxAllowsSameOrigin || !other.SandboxAllowsSameOrigin) return false;
        return Origin == other.Origin;
    }

    /// <summary>HTML §9.3 targetOrigin validation for postMessage: the wildcard "*" and "/"
    /// (and the omitted default) skip the check, an unparseable value raises SyntaxError, and a
    /// parsed origin that differs from THIS engine's origin raises SecurityError.</summary>
    internal void CheckPostMessageTargetOrigin(JsValue? targetOrigin)
    {
        var spec = targetOrigin is null || targetOrigin.IsUndefined() || targetOrigin.IsNull()
            ? "/" : targetOrigin.ToString();
        if (spec == "/" || spec == "*") return;
        if (!Uri.TryCreate(spec, UriKind.Absolute, out var u) || u.Host.Length == 0)
            throw JsErrors.Dom(RawEngine, "SyntaxError",
                $"Failed to execute 'postMessage' on 'Window': Invalid target origin '{spec}'.");
        var authority = u.GetLeftPart(UriPartial.Authority);
        if (authority != Origin)
            throw JsErrors.Dom(RawEngine, "SecurityError",
                $"Failed to execute 'postMessage' on 'Window': The target origin provided ('{spec}') does not match the recipient window's origin ('{Origin}').");
    }

    /// <summary>Delivers a postMessage to this window: dispatches a <c>message</c> event carrying
    /// <paramref name="data"/> (already structured-cloned into the CLR graph), the sender's
    /// <paramref name="origin"/>, and a WindowProxy back to the sender as <c>source</c>.</summary>
    internal void DeliverMessage(object? data, string origin, Dom.JsWindowProxy source,
        Dom.JsMessagePort[]? ports = null)
    {
        var evt = JsValue.FromObject(_engine, new Dictionary<string, object?>
        {
            ["type"] = "message",
            ["data"] = data,
            ["origin"] = origin,
            ["source"] = source,
            ["ports"] = ports ?? [],
        });
        _jsWindow.DispatchEvent("message", evt);
    }

    internal Dom.JsWindowProxy GetWindowProxy(JsEngine target)
    {
        if (!_windowProxies.TryGetValue(target, out var proxy))
            _windowProxies[target] = proxy = new Dom.JsWindowProxy(this, target);
        return proxy;
    }

    /// <summary>Keeps this realm's WindowProxy for a frame across a navigation that replaces the
    /// frame's document, so <c>contentWindow</c> stays the same object.</summary>
    internal void RetargetWindowProxy(JsEngine replaced, JsEngine current)
    {
        if (!_windowProxies.Remove(replaced, out var proxy)) return;
        proxy.Retarget(current);
        // The new document's scripts may already have been handed a proxy of their own.
        if (_windowProxies.TryGetValue(current, out var early)) early.Retarget(current);
        _windowProxies[current] = proxy;
    }

    internal Dictionary<string, object> GetFrameProxies(JsEngine source)
    {
        var frames = new Dictionary<string, object>(StringComparer.Ordinal);
        var index = 0;
        var state = DocumentState?.ParserContext;
        void AddFrames(LayoutNode node)
        {
            if (node.TagName == "IFRAME")
            {
                // The frame being parsed RIGHT NOW has no ChildPage yet (the assignment
                // follows ParseChildPage's return) — its parse-phase engine is the proxy.
                var engine = node.LiveChildEngine ?? node.ChildPage?.Engine;
                if (engine is null && LiveParserMode)
                {
                    Dom.JsElement.For(_engine, node).EnsureLiveIframe();
                    engine = node.LiveChildEngine ?? node.ChildPage?.Engine;
                }
                if (engine is not null)
                {
                    var proxy = source.GetWindowProxy(engine);
                    frames[(index++).ToString(System.Globalization.CultureInfo.InvariantCulture)] = proxy;
                    if (node.Attributes.GetValueOrDefault("name") is { Length: > 0 } name)
                        frames[name] = proxy;
                    return;
                }
            }
            // K1: the parse-phase projection has no children yet — descend the authoritative
            // DOM so parent.frames sees the embedder's iframes while the parse is live.
            if (node.Children.Count == 0 && node.DomNode is AngleSharp.Dom.IElement domElement)
                foreach (var child in domElement.Children)
                    AddFrames(DocumentState.ForDomNode(child));
            foreach (var child in node.Children) AddFrames(child);
        }
        AddFrames(_root);
        frames["length"] = index;
        return frames;
    }

    private JsValue? _addWindowName;
    private JsValue? _removeWindowName;
    private readonly HashSet<string> _syncedWindowNames = new(StringComparer.Ordinal);

    /// <summary>The document signature the last mid-parse projection refresh was built from
    /// (see Parser.RefreshLiveProjection); null until the first refresh.</summary>
    internal (int Nodes, long Text, int Attributes)? LiveProjectionFingerprint { get; set; }

    internal void RebindLiveRoot(LayoutNode newRoot)
    {
        _root = newRoot;
        DocumentState.Bind(newRoot);
        DocumentFacade.Adopt(newRoot, DocumentState.Document);
    }

    internal void SyncWindowNamedProperties()
    {
        if (_disposed || _addWindowName is null || _removeWindowName is null) return;
        var current = new HashSet<string>(StringComparer.Ordinal);
        if (LiveParserMode && SourceDocument?.DocumentElement is { } docEl)
        {
            var domStack = new Stack<AngleSharp.Dom.IElement>();
            domStack.Push(docEl);
            while (domStack.Count > 0)
            {
                var el = domStack.Pop();
                if (el.Id is { Length: > 0 } id) current.Add(id);
                var tag = el.TagName.ToUpperInvariant();
                if (tag == "IFRAME" || IsWindowNamedElement(tag))
                {
                    if (el.GetAttribute("name") is { Length: > 0 } elName)
                        current.Add(elName);
                }
                for (var i = el.Children.Length - 1; i >= 0; i--)
                    domStack.Push(el.Children[i]);
            }
        }
        else
        {
            var stack = new Stack<LayoutNode>();
            stack.Push(_root);
            var visited = new HashSet<LayoutNode>(ReferenceEqualityComparer.Instance);
            while (stack.Count > 0)
            {
                var node = stack.Pop();
                if (!visited.Add(node)) continue;
                if (!node.TagName.StartsWith('#'))
                {
                    if (node.Id is { Length: > 0 } id) current.Add(id);
                    if ((node.TagName == "IFRAME" && (node.ChildPage is not null || node.LiveChildEngine is not null)) || IsWindowNamedElement(node.TagName))
                    {
                        if (node.Attributes.GetValueOrDefault("name") is { Length: > 0 } elName)
                            current.Add(elName);
                    }
                }
                for (var i = node.Children.Count - 1; i >= 0; i--)
                    stack.Push(node.Children[i]);
            }
        }

        foreach (var name in current)
        {
            if (_syncedWindowNames.Add(name))
                _engine.Invoke(_addWindowName, name);
        }
        if (_syncedWindowNames.Count > current.Count)
        {
            foreach (var stale in _syncedWindowNames.Where(n => !current.Contains(n)).ToArray())
            {
                _syncedWindowNames.Remove(stale);
                _engine.Invoke(_removeWindowName, stale);
            }
        }
    }

    private static bool IsWindowNamedElement(string tagName) => tagName is
        "A" or "APPLET" or "AREA" or "EMBED" or "FORM" or "FRAMESET" or "IMG" or "OBJECT";

    private static bool MatchesNamedWindowElement(LayoutNode node, string name)
    {
        if (node.TagName.StartsWith('#')) return false;
        if (string.Equals(node.Id, name, StringComparison.Ordinal)) return true;
        return IsWindowNamedElement(node.TagName)
            && string.Equals(node.Attributes.GetValueOrDefault("name"), name, StringComparison.Ordinal);
    }

    /// <summary>
    /// HTML5 §7.3.3 named access on the Window object: returns the first child browsing context
    /// (<c>iframe</c>) whose <c>name</c> matches, else the single matching element (by <c>id</c> or
    /// named-element <c>name</c>), else a live <see cref="JsHtmlCollection"/> of all matching
    /// elements in tree order, or <c>null</c> if nothing matches.
    /// </summary>
    internal object? ResolveNamedWindowProperty(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;

        if (LiveParserMode && SourceDocument?.DocumentElement is { } docEl)
        {
            var matches = new List<LayoutNode>();
            var domStack = new Stack<AngleSharp.Dom.IElement>();
            domStack.Push(docEl);
            while (domStack.Count > 0)
            {
                var el = domStack.Pop();
                var tag = el.TagName.ToUpperInvariant();
                if (tag == "IFRAME" && string.Equals(el.GetAttribute("name"), name, StringComparison.Ordinal))
                {
                    // Its window exists as soon as the parser inserted it, as contentWindow does.
                    var frameNode = DocumentState.ForDomNode(el);
                    if (frameNode.LiveChildEngine is null) Parser.EnsureLiveIframeLoaded(frameNode, this);
                    if ((frameNode.ChildPage?.Engine ?? frameNode.LiveChildEngine) is { } childEng)
                        return GetWindowProxy(childEng);
                }
                if (string.Equals(el.Id, name, StringComparison.Ordinal) ||
                    (IsWindowNamedElement(tag) && string.Equals(el.GetAttribute("name"), name, StringComparison.Ordinal)))
                {
                    matches.Add(DocumentState.ForDomNode(el));
                }
                for (var i = el.Children.Length - 1; i >= 0; i--)
                    domStack.Push(el.Children[i]);
            }
            if (matches.Count == 0) return null;
            if (matches.Count == 1) return Dom.JsElement.For(_engine, matches[0]);
            return new JsHtmlCollection(() => CollectNamedWindowElements(name));
        }

        LayoutNode? firstMatch = null;
        bool multiple = false;

        var stack = new Stack<LayoutNode>();
        stack.Push(_root);
        var visited = new HashSet<LayoutNode>(ReferenceEqualityComparer.Instance);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (!visited.Add(node)) continue;

            if (node.TagName == "IFRAME" && node.ChildPage is { } childPage
                && string.Equals(node.Attributes.GetValueOrDefault("name"), name, StringComparison.Ordinal))
            {
                return GetWindowProxy(childPage.Engine);
            }

            if (MatchesNamedWindowElement(node, name))
            {
                if (firstMatch is null) firstMatch = node;
                else multiple = true;
            }

            for (var i = node.Children.Count - 1; i >= 0; i--)
                stack.Push(node.Children[i]);
        }

        if (firstMatch is null)
        {
            // The rendering tree can DROP an element a script still resolves by name: the
            // block-in-inline hoist (§9.2.1.1) removes an inline whose only child was a block,
            // yet the element keeps its DOM identity and its styles — adjacent-to-relpos-
            // inline-* sets `posMe.style.position` on such a span, and the getter ran but
            // returned null (the walk above only reaches rendering nodes). HTML5 §7.3.3 named
            // access resolves against the DOCUMENT, so fall back to the DOM tree and the
            // first-bound layout node; the wrapper's mutations re-project as usual.
            var state = JsEngine.For(_engine)?.DocumentState;
            if (state?.Document is { } doc)
            {
                LayoutNode? bound = null;
                var pending = new Stack<AngleSharp.Dom.INode>();
                pending.Push(doc);
                var seen = new HashSet<AngleSharp.Dom.INode>();
                while (pending.Count > 0 && bound is null)
                {
                    var node = pending.Pop();
                    if (!seen.Add(node)) continue;
                    if (node is AngleSharp.Dom.IElement { Id: { Length: > 0 } id }
                        && id.Equals(name, StringComparison.Ordinal))
                        bound = state.FindBound(node);
                    foreach (var child in node.ChildNodes) pending.Push(child);
                }
                if (bound is not null) return JsElement.For(_engine, bound);
            }
            return null;
        }
        if (!multiple) return JsElement.For(_engine, firstMatch);
        return new JsHtmlCollection(() => CollectNamedWindowElements(name));
    }

    private IReadOnlyList<JsElement> CollectNamedWindowElements(string name)
    {
        var results = new List<JsElement>();
        if (LiveParserMode && SourceDocument?.DocumentElement is { } docEl)
        {
            var domStack = new Stack<AngleSharp.Dom.IElement>();
            domStack.Push(docEl);
            while (domStack.Count > 0)
            {
                var el = domStack.Pop();
                var tag = el.TagName.ToUpperInvariant();
                if (string.Equals(el.Id, name, StringComparison.Ordinal) ||
                    (IsWindowNamedElement(tag) && string.Equals(el.GetAttribute("name"), name, StringComparison.Ordinal)))
                    results.Add(JsElement.For(_engine, DocumentState.ForDomNode(el)));
                for (var i = el.Children.Length - 1; i >= 0; i--)
                    domStack.Push(el.Children[i]);
            }
            return results;
        }
        var stack = new Stack<LayoutNode>();
        stack.Push(_root);
        var visited = new HashSet<LayoutNode>(ReferenceEqualityComparer.Instance);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (!visited.Add(node)) continue;
            if (MatchesNamedWindowElement(node, name))
                results.Add(JsElement.For(_engine, node));
            for (var i = node.Children.Count - 1; i >= 0; i--)
                stack.Push(node.Children[i]);
        }
        return results;
    }

    /// <summary>Wires this (child) engine into a parent browsing context: sets <c>parent</c>,
    /// <c>top</c>, and <c>frameElement</c> as real cross-context references. Called by the parent
    /// once both engines exist (the child is parsed before its parent's engine is created).</summary>
    /// <summary>The engine of the browsing context that embedded this page (its parent), with
    /// the frame element wrapper that hosts it — set by <see cref="SetParentContext"/>. The
    /// child document's <c>document.close</c> routes the written-markup replacement through
    /// the parent, because frame navigation and the load event belong to the embedder.</summary>
    internal JsEngine? ParentContextEngine { get; private set; }
    internal object? FrameElementWrapper { get; private set; }

    internal void SetParentContext(JsEngine parent, object frameElement)
    {
        // K1: a frame parse wires its parse-phase engine's parent context BEFORE the parse
        // runs; the pipeline's later wiring passes must not chain TaskEnqueued (or reset the
        // parent globals) a second time for the same engine.
        if (ParentContextEngine is not null) return;
        ParentContextEngine = parent;
        FrameElementWrapper = frameElement;
        TaskEnqueued += () => parent.TaskEnqueued?.Invoke();
        var parentProxy = GetWindowProxy(parent);
        _engine.SetValue("parent", parentProxy);
        _engine.SetValue("top", parentProxy);   // single level: top == parent (nested frames approximate)
        _engine.SetValue("frameElement", frameElement);
        if (frameElement is Dom.JsElement element)
            _engine.SetValue("name", element.name);
    }

    // ---- nested browsing contexts (iframes) ----
    // Each child Page has its own engine + task queue; the host event loop must pump the whole
    // tree, not just the top page, so iframe timers/postMessage/observers actually run.

    /// <summary>The engines of this page's direct child &lt;iframe&gt; contexts.</summary>
    internal IEnumerable<JsEngine> NestedEngines()
    {
        var stack = new Stack<LayoutNode>();
        stack.Push(_root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (n.TagName == "IFRAME" && n.ChildPage is { } cp) { yield return cp.Engine; continue; }
            foreach (var c in n.Children) stack.Push(c);
        }
        // P-S4-1 (S4, rulings-batch-12): auxiliary browsing contexts (window.open popups)
        // are top-level contexts, not iframe children, so this tree walk never reaches
        // them and their task queues never drain (timers, queued load, postMessage
        // delivery INTO the popup). The registry is S4 custody (AuxiliaryBrowsingContexts.cs,
        // copied verbatim into this branch to satisfy the compile dependency — S4 remains
        // its owner); the top-level-only enumerator avoids draining the same auxiliary
        // once per group member.
        foreach (var aux in Dom.AuxiliaryBrowsingContexts.OpenEnginesOfTopLevel(this))
            yield return aux;
    }

    /// <summary>
    /// Re-binds this engine and its nested iframe engines to the calling thread. Used when a page
    /// parsed on a background thread is committed to the UI thread, which then owns the event
    /// loop; call only once the loading thread has finished using the engine.
    /// </summary>
    internal void TransferTreeToCurrentThread()
    {
        _engine.TransferToCurrentThread();
        foreach (var child in NestedEngines()) child.TransferTreeToCurrentThread();
    }

    /// <summary>Drains this engine's task queue and those of all nested iframe engines (recursively).</summary>
    internal bool DrainTree()
    {
        bool ran = DrainTasks();
        foreach (var child in NestedEngines()) ran |= child.DrainTree();
        return ran;
    }

    /// <summary>Re-resolves the cascade for every element in the document — the response to a
    /// rule-set change (a style sheet toggled disabled, a host control) rather than a node
    /// change. The AngleSharp style store never invalidates its parse-time computed reports,
    /// so the suspended sheets' own rules are retracted per element (the inline value, if any,
    /// is restored), and the dynamic resolver re-applies the remaining rules' winners on top.
    /// Inherited properties suspended on an ancestor are re-derived on descendants only where
    /// the descendant's own retraction applies — deeper inheritance propagation is a known
    /// limitation recorded with the css21.dynamic-recascade profile requirement.</summary>
    internal void RecascadeAll()
    {
        var state = DocumentState?.ParserContext;
        var snapshots = state?.SuspendedRuleSnapshots;
        var pending = new Stack<LayoutNode>();
        pending.Push(_root);
        while (pending.TryPop(out var node))
        {
            if (snapshots is { Count: > 0 } && node.DomNode is AngleSharp.Dom.IElement element &&
                !node.TagName.StartsWith('#'))
            {
                foreach (var rules in snapshots.Values)
                    foreach (var rule in rules)
                    {
                        bool matched;
                        try { matched = SelectorEngine.Matches(node, rule.Selector); }
                        catch { continue; }
                        if (!matched) continue;
                        // The retraction writes the style attribute's value into the node's
                        // override channel: the store's declaration is a frozen computed report
                        // whose SetProperty is a no-op, while StyleOverrides is the engine's own
                        // mutation channel that TryResolveStyle honours above the declaration.
                        var (inlineProps, _) = Parser.ParseDeclarations(element.GetAttribute("style") ?? "");
                        foreach (var prop in rule.Properties.Keys)
                        {
                            if (inlineProps.TryGetValue(prop, out var inlineValue))
                                node.StyleOverrides[prop] = inlineValue;
                            else node.StyleOverrides.Remove(prop);
                        }
                    }
            }
            if (!node.TagName.StartsWith('#')) StyleResolver.Apply(node);
            foreach (var child in node.Children) pending.Push(child);
        }
        EnsureLayout();
    }

    /// <summary>Runs Promise microtasks for this engine and all nested iframe engines.</summary>
    internal void FlushMicrotasksTree()
    {
        FlushMicrotasks();
        foreach (var child in NestedEngines()) child.FlushMicrotasksTree();
    }

    /// <summary>Flushes rAF callbacks for this engine and all nested iframe engines.</summary>
    internal bool FlushRAFTree(double timestamp)
    {
        bool ran = FlushRAF(timestamp);
        foreach (var child in NestedEngines()) ran |= child.FlushRAFTree(timestamp);
        return ran;
    }

    /// <summary>True if this engine or any nested iframe engine has pending macrotasks.</summary>
    internal bool HasPendingTreeTasks => HasPendingTasks || NestedEngines().Any(e => e.HasPendingTreeTasks);

    /// <summary>What can still change this page without outside input, or null when nothing can: no
    /// queued or background work, animation frame, playing media, worker timer or timer, here or in
    /// a nested context. A conformance-harness probe; it changes nothing. Call it between turns on
    /// the engine's thread. <paramref name="exceptTimer"/> names one of this window's timers to
    /// overlook (the test harness's own timeout).</summary>
    internal string? PendingActivity(int? exceptTimer = null)
    {
        // Read before the task queue: finished work has already queued its task (RunInBackground).
        if (Volatile.Read(ref _backgroundWork) != 0) return "background";
        if (HasPendingTasks) return "task";
        if (HasPendingRAF) return "animation-frame";
        if (HasActiveMedia) return "media";
        if (_workers.Any(worker => worker.HasTimers)) return "worker-timer";
        if (_jsWindow.HasTimersExcept(exceptTimer)) return "timer";
        foreach (var child in NestedEngines())
            if (child.PendingActivity() is { } activity)
                return activity.StartsWith("nested-", StringComparison.Ordinal) ? activity : "nested-" + activity;
        return null;
    }

    /// <summary>This window's only pending timer, when it has exactly one and it is a timeout.</summary>
    internal (int Id, int DelayMs)? SoleTimeout => _jsWindow.SoleTimeout;

    /// <summary>The script text of this window's pending timer, or null.</summary>
    internal string? TimerSource(int id) => _jsWindow.TimerSource(id);

    /// <summary>Whether this window's timer is still waiting for its deadline.</summary>
    internal bool IsTimerWaiting(int id) => _jsWindow.IsTimerWaiting(id);

    /// <summary>Makes a pending timer due now; it then fires through the ordinary timer path.</summary>
    internal void ExpireTimer(int id) => _jsWindow.ExpireTimer(id);

    /// <summary>Milliseconds until this window's earliest pending one-shot timer, or null with
    /// none (a harness probe, <see cref="Dom.JsWindow.NextOneShotTimerMs"/>).</summary>
    internal double? NextOneShotTimerMs => _jsWindow.NextOneShotTimerMs;

    /// <summary>True if this engine or any nested iframe engine has pending rAF callbacks.</summary>
    internal bool HasPendingTreeRAF => HasPendingRAF || NestedEngines().Any(e => e.HasPendingTreeRAF);

    private readonly System.Diagnostics.Stopwatch _elapsed = System.Diagnostics.Stopwatch.StartNew();
    internal double PerformanceNow() => _elapsed.Elapsed.TotalMilliseconds;

    /// <summary>document.readyState: "loading" while parsing/in-position scripts run,
    /// "interactive" once DOMContentLoaded fires, "complete" once the load event fires.</summary>
    internal string DocumentReadyState { get; private set; } = "loading";

    internal void MarkDocumentInteractive()
    {
        if (DocumentReadyState != "loading") return;
        DocumentReadyState = "interactive";
        EventDispatcher.DispatchToDocument("readystatechange", this, bubbles: false, trusted: true);
    }

    /// <summary>Fires <c>DOMContentLoaded</c> at the document (bubbling to window),
    /// after parsing + deferred scripts and before the load event (HTML §"the end").</summary>
    internal void DispatchDomContentLoaded()
    {
        MarkDocumentInteractive();
        EventDispatcher.DispatchToDocument("DOMContentLoaded", this, bubbles: true, trusted: true);
    }

    /// <summary>Dispatches the window <c>load</c> and <c>pageshow</c> events (HTML §8.2.6).</summary>
    internal void DispatchLoad()
    {
        DocumentReadyState = "complete";
        EventDispatcher.DispatchToDocument("readystatechange", this, bubbles: false, trusted: true);
        var loadEvt = new JsEvent();
        loadEvt.Init("load", false, false);
        loadEvt.isTrusted = true;
        loadEvt.target = DocumentFacade;
        _jsWindow.DispatchEvent("load", JsValue.FromObject(RawEngine, loadEvt));

        var pageshowEvt = new JsEvent { InterfaceName = "PageTransitionEvent" };
        pageshowEvt.Init("pageshow", true, true);
        pageshowEvt.isTrusted = true;
        pageshowEvt.persisted = false;
        pageshowEvt.target = DocumentFacade;
        _jsWindow.DispatchEvent("pageshow", JsValue.FromObject(RawEngine, pageshowEvt));
    }

    /// <summary>Dispatches a named window-level event (e.g. hashchange, popstate).</summary>
    internal void DispatchWindowEvent(string type) => _jsWindow.DispatchEvent(type);

    /// <summary>Flushes pending requestAnimationFrame callbacks. Returns true if any were invoked.</summary>
    internal bool FlushRAF(double timestamp)
    {
        if (!_jsWindow.HasPendingRAF) return false;
        _jsWindow.FlushRAF(timestamp);
        return true;
    }

    /// <summary>Returns true if there are pending requestAnimationFrame callbacks.</summary>
    internal bool HasPendingRAF => _jsWindow.HasPendingRAF;

    /// <summary>Updates window.innerWidth/innerHeight.</summary>
    internal void UpdateViewportSize(int width, int height)
    {
        _jsWindow.innerWidth = width;
        _jsWindow.innerHeight = height;
    }

    /// <summary>Binds a viewport for window.scrollTo/scrollBy support.</summary>
    internal void SetViewport(Viewport viewport) => _viewport = viewport;

    /// <summary>The bound viewport, if any (hit-testing and scrollIntoView read it).</summary>
    internal Viewport? Viewport => _viewport;

    internal void ScrollTo(float y) => _viewport?.ScrollTo(y);
    internal void ScrollBy(float delta) => _viewport?.ScrollBy(delta);
    internal float GetScrollY() => _viewport?.ScrollY ?? 0f;

    /// <summary>Scrolls the bound viewport until <paramref name="node"/>'s border box is in
    /// view (scrollIntoView "nearest": only as far as needed; no-op when already visible).</summary>
    internal void ScrollIntoView(Lite.Models.LayoutNode node)
    {
        if (_viewport is null) return;
        var box = node.Box.BorderBox;
        var viewBottom = _viewport.ScrollY + _viewport.ViewportHeight;
        if (box.Bottom > viewBottom)
            _viewport.ScrollTo(box.Bottom - _viewport.ViewportHeight);
        else if (box.Top < _viewport.ScrollY)
            _viewport.ScrollTo(box.Top);
    }

    internal Engine RawEngine => _engine;

    /// <summary>Coerces a JS value to an int, treating null/undefined/NaN as 0 (matches the
    /// way browsers coerce timer delays and ids).</summary>
    private static int ToInt(JsValue v)
    {
        if (v is null || v.IsUndefined() || v.IsNull()) return 0;
        try
        {
            var d = v.IsNumber() ? v.AsNumber() : v.ToObject() is { } o ? Convert.ToDouble(o) : 0;
            return double.IsNaN(d) ? 0 : (int)d;
        }
        catch { return 0; }
    }
}
