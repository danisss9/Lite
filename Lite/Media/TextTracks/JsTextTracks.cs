using System.Runtime.CompilerServices;
using Lite.Scripting;
using Lite.Scripting.Dom;
using Lite.Scripting.Runtime;

namespace Lite.Media;

/// <summary>
/// Base for the text track script objects that are EventTargets (TextTrack, TextTrackList,
/// TextTrackCue — HTML 5.0 §4.7.10.12.5/§4.7.10.12.7). Mirrors <c>JsEventTarget</c>'s
/// listener list and <c>JsElement</c>'s on* property semantics (a function stores as-is;
/// null/undefined/"" removes; a string compiles into a function taking the event), because
/// the track objects are not DOM nodes and have no node-attached listener storage.
/// </summary>
public abstract class JsTextTrackEventTarget
{
    private readonly record struct Listener(string Type, JsValue Handler, bool Capture, bool Once);
    private readonly List<Listener> _listeners = new();
    private readonly Dictionary<string, JsValue> _onHandlers = new(StringComparer.Ordinal);

    private readonly Engine? _engine;

    protected JsTextTrackEventTarget(Engine? engine) => _engine = engine;

    /// <summary>The page's raw engine. Never falls back to the process-wide
    /// <c>JsEngine.Instance</c> singleton: constructor-created objects capture their engine
    /// from their own arguments (the JsImageData pattern), and engine-less objects (unit
    /// tests) must build scalar errors rather than attach to whatever engine an earlier
    /// test left in the singleton — a stale singleton projects error messages as
    /// "[object Object]" (singleton audit item, 2026-12-22).</summary>
    internal Engine? RawEngine => _engine;

    /// <summary>Builds a native error attached to this object's own page engine when one is
    /// held; engine-less objects get the scalar form. Never consults the singleton (see
    /// <see cref="RawEngine"/>); the scalar overloads' own singleton consult is S2's
    /// JsErrors.cs root cause, tracked in docs/html5-phase/rulings-post-window-1.md.</summary>
    protected Exception NativeError(string ctorName, string message) =>
        RawEngine is { } raw ? JsErrors.Native(raw, ctorName, message) : JsErrors.Native(ctorName, message);

    /// <summary>Builds a DOMException attached to this object's own page engine when one is
    /// held; engine-less objects get the scalar form. Never consults the singleton.</summary>
    protected Exception DomError(string name, string message) =>
        RawEngine is { } raw ? JsErrors.Dom(raw, name, message) : JsErrors.Dom(name, message);

    public void addEventListener(string type, JsValue? handler, JsValue? options = null)
    {
        var (capture, once) = EventDispatcher.ParseListenerOptions(options, readOnce: true);
        if (handler is null || handler.IsUndefined() || handler.IsNull()) return;
        if (_listeners.Any(l => l.Type == type && Equals(l.Handler, handler) && l.Capture == capture)) return;
        _listeners.Add(new Listener(type, handler, capture, once));
    }

    public void removeEventListener(string type, JsValue? handler, JsValue? options = null)
    {
        var (capture, _) = EventDispatcher.ParseListenerOptions(options, readOnce: false);
        if (handler is null || handler.IsUndefined() || handler.IsNull()) return;
        _listeners.RemoveAll(l => l.Type == type && Equals(l.Handler, handler) && l.Capture == capture);
    }

    public bool dispatchEvent(JsEvent? evt = null)
    {
        if (evt is null)
            throw NativeError("TypeError",
                "Failed to execute 'dispatchEvent': parameter 1 is not of type 'Event'.");
        if (!evt.Initialized)
            throw DomError("InvalidStateError",
                "Failed to execute 'dispatchEvent': The event provided is uninitialized.");
        if (evt.Dispatching)
            throw DomError("InvalidStateError", "The event is already being dispatched.");
        DispatchLocal(evt, trusted: false);
        return !evt.DefaultPrevented;
    }

    /// <summary>Runs the listener list plus the on* handler at AT_TARGET (these objects have
    /// no tree, so there is no capture/bubble path — the same shape JsEventTarget uses).</summary>
    internal void DispatchLocal(JsEvent evt, bool trusted)
    {
        var raw = RawEngine;
        var eng = raw is not null ? JsEngine.For(raw) : null;
        evt.isTrusted = trusted;
        evt.target = this;
        evt.currentTarget = this;
        evt.Dispatching = true;
        evt.eventPhase = 2; // AT_TARGET
        var evtVal = raw is not null ? JsValue.FromObject(raw, evt) : null;
        try
        {
            foreach (var l in _listeners.ToList())
            {
                if (l.Type != evt.type) continue;
                if (evt.ImmediatePropagationStopped) break;
                if (!_listeners.Contains(l)) continue;
                if (l.Once) _listeners.RemoveAll(x => x.Equals(l));
                try
                {
                    if (raw is not null && evtVal is not null)
                        EventDispatcher.InvokeListener(eng, raw, l.Handler, this, evtVal);
                }
                catch (Exception ex) { eng?.ReportListenerError(ex); }
            }
            if (_onHandlers.TryGetValue(evt.type, out var onHandler) && !evt.ImmediatePropagationStopped)
            {
                try
                {
                    if (raw is not null && evtVal is not null)
                        EventDispatcher.InvokeListener(eng, raw, onHandler, this, evtVal);
                }
                catch (Exception ex) { eng?.ReportListenerError(ex); }
            }
        }
        finally
        {
            evt.eventPhase = 0;
            evt.currentTarget = null;
            evt.Dispatching = false;
            evt.ResetPropagationFlags();
        }
    }

    protected JsValue? GetOn(string eventType) =>
        _onHandlers.TryGetValue(eventType, out var handler) ? handler : null;

    protected void SetOn(string eventType, JsValue? value)
    {
        if (value is null || value.IsUndefined() || value.IsNull()
            || (value.IsString() && value.AsString().Length == 0))
        {
            _onHandlers.Remove(eventType);
            return;
        }
        var handler = value;
        if (value.IsString())
        {
            var raw = RawEngine;
            if (raw is null) return;
            handler = raw.Evaluate("(function (event) {\n" + value.AsString() + "\n})");
        }
        _onHandlers[eventType] = handler;
    }
}

/// <summary>
/// TextTrackCue exposed to JavaScript (HTML 5.0 §4.7.10.12.5). The public constructor is the
/// REC's [Constructor(double startTime, double endTime, DOMString text)] — registered as a
/// global by the S3 patch request (s8-b1-jsEngine-constructors.diff). Time validation follows
/// the WPT vectors: NaN and infinities throw TypeError (endTime excepts +Infinity, the
/// unbounded cue); negative and end&lt;start values are accepted.
/// </summary>
public class JsTextTrackCue : JsTextTrackEventTarget
{
    private static readonly ConditionalWeakTable<Engine, ConditionalWeakTable<TextTrackCueModel, JsTextTrackCue>> _wrappers = new();

    /// <summary>The REC constructor, bound as the TextTrackCue global. The engine is captured
    /// from the constructor's own <see cref="JsValue"/> arguments (the JsImageData pattern,
    /// CanvasScriptTypes.cs) rather than the <c>JsEngine.Instance</c> singleton, which
    /// child-page parses save and restore and which earlier tests can leave stale —
    /// singleton audit item, fixed 2026-12-22. Argument conversions replicate the host
    /// binder exactly (double → AsNumber, string → AsString; QuickJsInterop.cs
    /// ConvertArgument), and the arity is unchanged so the binder's arity-only ctor
    /// selection is unaffected.</summary>
    public JsTextTrackCue(JsValue startTime, JsValue endTime, JsValue text)
        : base(startTime.Engine ?? endTime.Engine ?? text.Engine)
    {
        var start = startTime.AsNumber();
        var end = endTime.AsNumber();
        ValidateTime(start, allowPositiveInfinity: false, "startTime");
        ValidateTime(end, allowPositiveInfinity: true, "endTime");
        Model = new TextTrackCueModel(start, end, text.AsString());
        // Register so cues[0] === the constructed cue (WPT getCueById identity asserts).
        if (RawEngine is { } eng) _wrappers.GetValue(eng, _ => new()).GetValue(Model, _ => this);
    }

    internal JsTextTrackCue(Engine? engine, TextTrackCueModel model) : base(engine) => Model = model;

    internal TextTrackCueModel Model { get; }

    public static JsTextTrackCue For(Engine engine, TextTrackCueModel model)
        => _wrappers.GetValue(engine, _ => new()).GetValue(model, m => new JsTextTrackCue(engine, m));

    private void ValidateTime(double value, bool allowPositiveInfinity, string name)
    {
        if (!double.IsNaN(value) && !double.IsNegativeInfinity(value) &&
            (allowPositiveInfinity || !double.IsPositiveInfinity(value)))
            return;
        var message = $"Failed to construct 'TextTrackCue': The provided {name} is not a valid time.";
        throw NativeError("TypeError", message);
    }

    public string id { get => Model.Id; set => Model.Id = value; }

    public double startTime
    {
        get => Model.StartTime;
        set
        {
            ValidateTime(value, allowPositiveInfinity: false, "startTime");
            Model.StartTime = value;
            Model.Track?.NotifyCueTimesChanged();
        }
    }

    public double endTime
    {
        get => Model.EndTime;
        set
        {
            ValidateTime(value, allowPositiveInfinity: true, "endTime");
            Model.EndTime = value;
            Model.Track?.NotifyCueTimesChanged();
        }
    }

    public bool pauseOnExit { get => Model.PauseOnExit; set => Model.PauseOnExit = value; }

    public string text { get => Model.Text; set => Model.Text = value; }

    /// <summary>The cue's track, or null when standalone (readonly; assignment ignored).</summary>
    public JsTextTrack? track =>
        Model.Track is { } t && RawEngine is { } eng ? JsTextTrack.For(eng, t) : null;

    public JsValue? onenter { get => GetOn("enter"); set => SetOn("enter", value); }
    public JsValue? onexit { get => GetOn("exit"); set => SetOn("exit", value); }

    /// <summary>
    /// getCueAsHTML (HTML 5.0 §4.7.10.12.5): a DocumentFragment built from the cue text per
    /// the WebVTT cue text DOM construction rules — supported tags become elements, timestamp
    /// tags and unsupported markup contribute nothing.
    /// </summary>
    public JsElement? getCueAsHTML()
    {
        var raw = RawEngine;
        var doc = raw is not null ? JsEngine.For(raw)?.DocumentFacade : null;
        if (doc is null) return null;
        var fragment = doc.createDocumentFragment();
        var stack = new Stack<JsElement>();
        stack.Push(fragment);
        foreach (var node in WebVttCueText.BuildDomNodes(Model.Text))
        {
            var parent = stack.Peek();
            switch (node.Kind)
            {
                case CueDomNodeKind.Text:
                    parent.appendChild(doc.createTextNode(node.Text));
                    break;
                case CueDomNodeKind.ElementStart:
                    var el = doc.createElement(node.TagName);
                    if (node.Title.Length > 0) el.setAttribute("title", node.Title);
                    if (node.ClassName.Length > 0) el.setAttribute("class", node.ClassName);
                    if (node.Lang.Length > 0) el.setAttribute("lang", node.Lang);
                    parent.appendChild(el);
                    stack.Push(el);
                    break;
                case CueDomNodeKind.ElementEnd:
                    if (stack.Count > 1) stack.Pop();
                    break;
            }
        }
        return fragment;
    }
}

/// <summary>TextTrackCueList exposed to JavaScript (§4.7.10.12.5). Stable wrapper identity
/// per (engine, list model) — WPT asserts t.cues === t.cues across reads.</summary>
public class JsTextTrackCueList
{
    private static readonly ConditionalWeakTable<Engine, ConditionalWeakTable<TextTrackCueListModel, JsTextTrackCueList>> _wrappers = new();

    private readonly Engine _engine;
    internal TextTrackCueListModel Model { get; }

    internal JsTextTrackCueList(Engine engine, TextTrackCueListModel model)
    {
        _engine = engine;
        Model = model;
    }

    public static JsTextTrackCueList For(Engine engine, TextTrackCueListModel model)
        => _wrappers.GetValue(engine, _ => new()).GetValue(model, m => new JsTextTrackCueList(engine, m));

    public int length => Model.Length;

    public JsTextTrackCue? this[int index] =>
        Model[index] is { } cue ? JsTextTrackCue.For(_engine, cue) : null;

    public JsTextTrackCue? getCueById(string id) =>
        Model.GetCueById(id) is { } cue ? JsTextTrackCue.For(_engine, cue) : null;
}

/// <summary>TextTrack exposed to JavaScript (HTML 5.0 §4.7.10.12.5).</summary>
public class JsTextTrack : JsTextTrackEventTarget
{
    private static readonly ConditionalWeakTable<Engine, ConditionalWeakTable<TextTrackModel, JsTextTrack>> _wrappers = new();

    internal TextTrackModel Model { get; }

    internal JsTextTrack(Engine? engine, TextTrackModel model) : base(engine) => Model = model;

    public static JsTextTrack For(Engine engine, TextTrackModel model)
        => _wrappers.GetValue(engine, _ => new()).GetValue(model, m => new JsTextTrack(engine, m));

    public string kind => TextTrackSurface.KindToString(Model.Kind);
    public string label => Model.Label;
    public string language => Model.Language;
    public string id => Model.Id;
    public string inBandMetadataTrackDispatchType => Model.InBandMetadataTrackDispatchType;

    public string mode
    {
        get => Model.ModeString;
        set => Model.SetModeFromString(value);
    }

    /// <summary>cues: null while the mode is disabled (the REC IDL types it nullable).</summary>
    public JsTextTrackCueList? cues =>
        Model.Cues is { } list && RawEngine is { } eng ? JsTextTrackCueList.For(eng, list) : null;

    public JsTextTrackCueList? activeCues =>
        Model.ActiveCues is { } list && RawEngine is { } eng ? JsTextTrackCueList.For(eng, list) : null;

    public void addCue(JsTextTrackCue cue) => Model.AddCue(cue.Model);

    public void removeCue(JsTextTrackCue cue)
    {
        if (!Model.RemoveCue(cue.Model))
            throw DomError("NotFoundError",
                "Failed to execute 'removeCue' on 'TextTrack': The cue is not in this track's list of cues.");
    }

    public JsValue? oncuechange { get => GetOn("cuechange"); set => SetOn("cuechange", value); }
}

/// <summary>TextTrackList exposed to JavaScript (HTML 5.0 §4.7.10.12.5) — a media element's
/// list of text tracks. addtrack/removetrack/change are dispatched here by the element
/// wiring (the S2 patch request) through <see cref="DispatchTrackEvent"/>.</summary>
public class JsTextTrackList : JsTextTrackEventTarget
{
    private static readonly ConditionalWeakTable<Engine, ConditionalWeakTable<TextTrackListModel, JsTextTrackList>> _wrappers = new();

    internal TextTrackListModel Model { get; }

    internal JsTextTrackList(Engine? engine, TextTrackListModel model) : base(engine) => Model = model;

    public static JsTextTrackList For(Engine engine, TextTrackListModel model)
        => _wrappers.GetValue(engine, _ => new()).GetValue(model, m => new JsTextTrackList(engine, m));

    /// <summary>
    /// Wires the list model's events to asynchronous script dispatch — addtrack/removetrack as
    /// trusted TrackEvent-interface events at the list object (HTML 5.0 §4.7.10.12.3) and the
    /// change event (§4.7.10.12.7) — each queued as a macrotask so listeners registered after
    /// the mutation still observe it (WPT track-add-track registers onaddtrack after appendChild).
    /// Idempotent; called by the element wiring (S2 patch request s8-b1-jsElement-texttracks).
    /// </summary>
    public static void WireEvents(Engine engine, TextTrackListModel list)
    {
        if (list.TrackAdded is not null) return; // already wired
        var js = JsEngine.For(engine);
        if (js is null) return;
        list.TrackAdded = t => js.EnqueueMacrotask(() => For(engine, list).DispatchTrackEvent("addtrack", t));
        list.TrackRemoved = t => js.EnqueueMacrotask(() => For(engine, list).DispatchTrackEvent("removetrack", t));
        list.Changed = () => js.EnqueueMacrotask(() => For(engine, list).DispatchChange());
    }

    public int length => Model.Length;

    public JsTextTrack? this[int index] =>
        Model[index] is { } track && RawEngine is { } eng ? JsTextTrack.For(eng, track) : null;

    public JsTextTrack? getTrackById(string id) =>
        Model.GetTrackById(id) is { } track && RawEngine is { } eng ? JsTextTrack.For(eng, track) : null;

    public JsValue? onaddtrack { get => GetOn("addtrack"); set => SetOn("addtrack", value); }
    public JsValue? onremovetrack { get => GetOn("removetrack"); set => SetOn("removetrack", value); }
    public JsValue? onchange { get => GetOn("change"); set => SetOn("change", value); }

    /// <summary>Fires a trusted TrackEvent-interface event at this list (§4.7.10.12.3: the
    /// addtrack/removetrack events use TrackEvent with the track attribute initialized).</summary>
    internal void DispatchTrackEvent(string type, TextTrackModel track)
    {
        var evt = new JsTrackEvent(type);
        if (RawEngine is { } eng) evt.TrackValue = JsTextTrack.For(eng, track);
        DispatchLocal(evt, trusted: true);
    }

    /// <summary>Fires the plain change event (§4.7.10.12.7).</summary>
    internal void DispatchChange()
    {
        var evt = new JsEvent();
        evt.Init("change", false, false);
        DispatchLocal(evt, trusted: true);
    }
}

/// <summary>
/// TrackEvent exposed to JavaScript — the interface the REC's addtrack/removetrack events
/// use (§4.7.10.12.3), with a readonly track attribute. The public constructors are registered
/// as the TrackEvent global by the S3 patch request. createEvent('TrackEvent') stays
/// NOT_SUPPORTED_ERR (WPT TrackEvent/createEvent); there is no initTrackEvent.
/// </summary>
public class JsTrackEvent : JsEvent
{
    public JsTrackEvent(string type) : base(type) => InterfaceName = "TrackEvent";

    public JsTrackEvent(string type, JsValue options) : base(type, options)
    {
        InterfaceName = "TrackEvent";
        if (options.IsObject())
        {
            var t = options.Get("track");
            if (!t.IsUndefined() && !t.IsNull() && t.ToObject() is JsTextTrack track)
                TrackValue = track;
        }
    }

    internal object? TrackValue { get; set; }

    /// <summary>readonly attribute (TextTrack? track) — getter-only, so script assignment
    /// is ignored in sloppy mode (WPT TrackEvent/constructor asserts exactly that).</summary>
    public object? track => TrackValue;
}
