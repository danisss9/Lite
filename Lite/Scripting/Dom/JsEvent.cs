using Lite.Scripting.Runtime;

namespace Lite.Scripting.Dom;

/// <summary>DOM Event object exposed to JavaScript. Also serves as MouseEvent /
/// KeyboardEvent / CustomEvent (a superset of their properties).</summary>
public class JsEvent
{
    internal JsEvent() { }

    /// <summary>The Web IDL interface this instance presents (MouseEvent, CustomEvent, …).
    /// Null means the plain Event interface. Feeds the exposure-time branding so instanceof
    /// and the prototype chain answer the concrete interface (createEvent aliases).</summary>
    internal string? InterfaceName { get; set; }

    /// <summary>new Event(type) / new CustomEvent(type).</summary>
    public JsEvent(string type) => this.type = type;

    /// <summary>new Event(type, { bubbles, cancelable }) / new CustomEvent(type, { detail }).</summary>
    public JsEvent(string type, JsValue options)
    {
        this.type = type;
        if (options.IsObject())
        {
            var o = options.AsObject();
            var b = o.Get("bubbles"); if (b.IsBoolean()) bubbles = b.AsBoolean();
            var c = o.Get("cancelable"); if (c.IsBoolean()) cancelable = c.AsBoolean();
            var d = o.Get("detail"); if (!d.IsUndefined() && !d.IsNull()) detail = d;

            // MouseEvent / WheelEvent / PointerEvent init dictionaries (a superset is read here).
            void Num(string k, Action<float> set) { var v = o.Get(k); if (v.IsNumber()) set((float)v.AsNumber()); }
            void NumD(string k, Action<double> set) { var v = o.Get(k); if (v.IsNumber()) set(v.AsNumber()); }
            void Flag(string k, Action<bool> set) { var v = o.Get(k); if (v.IsBoolean()) set(v.AsBoolean()); }
            void Str(string k, Action<string> set) { var v = o.Get(k); if (v.IsString()) set(v.AsString()); }

            Num("clientX", v => clientX = v); Num("clientY", v => clientY = v);
            Num("screenX", v => screenX = v); Num("screenY", v => screenY = v);
            Num("button", v => button = (int)v); Num("buttons", v => buttons = (int)v);
            Flag("ctrlKey", v => ctrlKey = v); Flag("shiftKey", v => shiftKey = v);
            Flag("altKey", v => altKey = v); Flag("metaKey", v => metaKey = v);
            NumD("deltaX", v => deltaX = v); NumD("deltaY", v => deltaY = v);
            NumD("deltaZ", v => deltaZ = v); Num("deltaMode", v => deltaMode = (int)v);
            Num("pointerId", v => pointerId = (int)v);
            Str("pointerType", v => pointerType = v);
            Flag("isPrimary", v => isPrimary = v);
            Num("pressure", v => pressure = v);
            Str("key", v => key = v); Str("code", v => code = v);
            Num("location", v => location = (int)v);
            Flag("repeat", v => repeat = v); Flag("isComposing", v => isComposing = v);
            Num("charCode", v => charCode = (int)v); Num("keyCode", v => keyCode = (int)v);
            Num("which", v => which = (int)v);
            Str("data", v => data = v);
            var rt = o.Get("relatedTarget");
            if (!rt.IsUndefined()) relatedTarget = rt;
        }
    }

    public string type { get; internal set; } = string.Empty;
    public bool bubbles { get; internal set; }
    public bool cancelable { get; internal set; }
    public double timeStamp { get; } = JsEngine.Instance?.PerformanceNow() ?? 0.0;

    /// <summary>CustomEvent / UIEvent payload.</summary>
    public object? detail { get; internal set; }
    /// <summary>UIEvent.view (Window or null).</summary>
    public object? view { get; internal set; }
    public object? target { get; internal set; }
    public bool persisted { get; internal set; }

    /// <summary>The path entry the listener is running on — an element, the document facade,
    /// or the window (DOM §2.9's virtual path head). The dispatcher sets it before each entry.</summary>
    public object? currentTarget { get; internal set; }
    public int eventPhase { get; internal set; } // 0=NONE, 1=CAPTURING, 2=AT_TARGET, 3=BUBBLING

    // Constants
    public int NONE { get; } = 0;
    public int CAPTURING_PHASE { get; } = 1;
    public int AT_TARGET { get; } = 2;
    public int BUBBLING_PHASE { get; } = 3;

    // Mouse event properties
    public float clientX { get; internal set; }
    public float clientY { get; internal set; }
    public float pageX { get; internal set; }
    public float pageY { get; internal set; }
    public float screenX { get; internal set; }
    public float screenY { get; internal set; }
    public int button { get; internal set; }
    public int buttons { get; internal set; }

    /// <summary>
    /// The other target of a boundary event (UI Events §3.5 — "the primary EventTarget" for
    /// <c>mouseover</c>/<c>mouseenter</c> is the entered element, for <c>mouseout</c>/<c>mouseleave</c>
    /// the exited one): the element the pointer came from or went to, or null when it left or
    /// entered the page. Every other event type reports null.
    /// </summary>
    public object? relatedTarget { get; internal set; }

    // PopStateEvent / HashChangeEvent properties
    public JsValue? state { get; internal set; }
    public string oldURL { get; internal set; } = string.Empty;
    public string newURL { get; internal set; } = string.Empty;

    // ErrorEvent properties
    public string message { get; internal set; } = string.Empty;
    public string filename { get; internal set; } = string.Empty;
    public long lineno { get; internal set; }
    public long colno { get; internal set; }
    public JsValue? error { get; internal set; }

    // PromiseRejectionEvent properties
    public JsValue? promise { get; internal set; }
    public JsValue? reason { get; internal set; }

    // WheelEvent properties (deltaMode: 0=pixel, 1=line, 2=page). The deltas are WebIDL
    // doubles — a float could not represent values like 3.1 exactly, and
    // Event-subclasses-constructors asserts the round-trip.
    public double deltaX { get; internal set; }
    public double deltaY { get; internal set; }
    public double deltaZ { get; internal set; }
    public int deltaMode { get; internal set; }
    public int DOM_DELTA_PIXEL { get; } = 0;
    public int DOM_DELTA_LINE { get; } = 1;
    public int DOM_DELTA_PAGE { get; } = 2;

    // PointerEvent properties
    public int pointerId { get; internal set; }
    public string pointerType { get; internal set; } = "mouse";
    public bool isPrimary { get; internal set; } = true;
    public float pressure { get; internal set; }
    public float width { get; internal set; } = 1;
    public float height { get; internal set; } = 1;

    // Keyboard event properties
    public string key { get; internal set; } = string.Empty;
    public int keyCode { get; internal set; }
    public string code { get; internal set; } = string.Empty;
    public int location { get; internal set; }
    public bool repeat { get; internal set; }
    public bool isComposing { get; internal set; }
    public int charCode { get; internal set; }
    public int which { get; internal set; }
    public bool ctrlKey { get; internal set; }
    public bool shiftKey { get; internal set; }
    public bool altKey { get; internal set; }
    public bool metaKey { get; internal set; }

    // CompositionEvent data.
    public string data { get; internal set; } = string.Empty;

    internal bool DefaultPrevented { get; private set; }
    internal bool PropagationStopped { get; private set; }
    internal bool ImmediatePropagationStopped { get; private set; }

    /// <summary>The event's path while the dispatch flag is set — target-first order
    /// (DOM §2.9 computes the path before dispatch starts). Set by the dispatcher for the
    /// duration of the dispatch and cleared when it completes; null when the event is not
    /// travelling. Entries are the invocation targets: element wrappers, the document
    /// facade, or the window's JsValue. Feeds <see cref="composedPath"/>.</summary>
    internal List<object?>? DispatchPath { get; set; }

    /// <summary>DOM §2.9 composedPath(): the event's path while the dispatch flag is set,
    /// an empty array otherwise. Target-first order; each entry converts by the ordinary
    /// host-value rules, so script sees the same wrapper identities it saw as
    /// currentTarget during the walk.</summary>
    public object?[] composedPath() => DispatchPath?.ToArray() ?? [];

    /// <summary>The "dispatch flag": set while the event travels its propagation path. While set,
    /// <see cref="initEvent"/> is a no-op and re-dispatching the same event throws InvalidStateError.</summary>
    internal bool Dispatching { get; set; }

    /// <summary>The "initialized flag" (DOM §2.9): constructor-built events are born initialized,
    /// but <c>document.createEvent(...)</c> events are not until <see cref="initEvent"/> runs —
    /// dispatching an uninitialized event throws InvalidStateError.</summary>
    internal bool Initialized { get; set; } = true;

    public bool defaultPrevented => DefaultPrevented;

    /// <summary>Untrusted for script-created events; only user-agent-generated events are trusted.</summary>
    public bool isTrusted { get; internal set; }

    /// <summary>Legacy alias for <see cref="target"/>.</summary>
    public object? srcElement => target;

    /// <summary>Legacy accessor for the stop-propagation flag (true once stopPropagation ran).</summary>
    public bool cancelBubble
    {
        get => PropagationStopped;
        set { if (value) stopPropagation(); }
    }

    /// <summary>Legacy IE-style flag: reads !defaultPrevented; setting it false cancels the event.</summary>
    public bool returnValue
    {
        get => !DefaultPrevented;
        set { if (!value) preventDefault(); }
    }

    public void preventDefault()
    {
        if (cancelable) DefaultPrevented = true;
    }

    public void stopPropagation() => PropagationStopped = true;

    public void stopImmediatePropagation()
    {
        PropagationStopped = true;
        ImmediatePropagationStopped = true;
    }

    /// <summary>The dispatcher clears the propagation flags when the path completes: the flags
    /// describe the DISPATCH, not the event object, so cancelBubble reads false afterwards
    /// while defaultPrevented (the canceled flag) survives (dom/events/Event-cancelBubble).</summary>
    internal void ResetPropagationFlags()
    {
        PropagationStopped = false;
        ImmediatePropagationStopped = false;
    }

    /// <summary>Legacy Event.initEvent(type, bubbles?, cancelable?). Per DOM §2.9: the type arg is
    /// mandatory (0 args → TypeError), the call is a no-op while the event is being dispatched, and it
    /// resets the stop-propagation / stop-immediate / canceled flags. <paramref name="typeArg"/> is a
    /// JsValue so a missing first arg is detectable; the bool args are JsValue? so they coerce (and
    /// default to false when omitted).</summary>
    public void initEvent(JsValue? typeArg = null, JsValue? bubblesArg = null, JsValue? cancelableArg = null)
    {
        if (typeArg is null || typeArg.IsUndefined())
            throw JsErrors.Native("TypeError", "Failed to execute 'initEvent' on 'Event': 1 argument required, but only 0 present.");
        if (Dispatching) return; // dispatch flag set: the setter must short-circuit.

        type = TypeConverter.ToString(typeArg);
        bubbles = bubblesArg is not null && TypeConverter.ToBoolean(bubblesArg);
        cancelable = cancelableArg is not null && TypeConverter.ToBoolean(cancelableArg);
        Initialized = true;
        DefaultPrevented = false;
        PropagationStopped = false;
        ImmediatePropagationStopped = false;
    }

    /// <summary>Internal, strongly-typed initializer used by host dispatch code (not the JS surface).</summary>
    internal void Init(string typeArg, bool bubblesArg = false, bool cancelableArg = false)
    {
        type = typeArg;
        bubbles = bubblesArg;
        cancelable = cancelableArg;
        Initialized = true;
        DefaultPrevented = false;
        PropagationStopped = false;
        ImmediatePropagationStopped = false;
    }

    /// <summary>Legacy UIEvent.initUIEvent(type, bubbles?, cancelable?, view?, detail?).</summary>
    public void initUIEvent(JsValue typeArg, JsValue? bubblesArg = null, JsValue? cancelableArg = null,
        JsValue? viewArg = null, JsValue? detailArg = null)
    {
        initEvent(typeArg, bubblesArg, cancelableArg);
        if (Dispatching) return;
        if (viewArg is not null && !viewArg.IsUndefined() && !viewArg.IsNull()) view = viewArg;
        if (detailArg is not null && detailArg.IsNumber()) detail = (int)detailArg.AsNumber();
    }

    /// <summary>Legacy CustomEvent.initCustomEvent(type, bubbles?, cancelable?, detail?).</summary>
    public void initCustomEvent(JsValue typeArg, JsValue? bubblesArg = null, JsValue? cancelableArg = null, JsValue? detailArg = null)
    {
        initEvent(typeArg, bubblesArg, cancelableArg);
        if (!Dispatching && detailArg is not null && !detailArg.IsUndefined()) detail = detailArg;
    }

    /// <summary>Legacy MouseEvent.initMouseEvent — only the subset this engine tracks is stored.</summary>
    public void initMouseEvent(JsValue typeArg, JsValue? bubblesArg = null, JsValue? cancelableArg = null,
        JsValue? view = null, JsValue? detailArg = null, JsValue? screenXArg = null, JsValue? screenYArg = null,
        JsValue? clientXArg = null, JsValue? clientYArg = null, JsValue? ctrl = null, JsValue? alt = null,
        JsValue? shift = null, JsValue? meta = null, JsValue? btn = null, params JsValue[] _)
    {
        initEvent(typeArg, bubblesArg, cancelableArg);
        if (Dispatching) return;
        if (clientXArg is not null && clientXArg.IsNumber()) clientX = (float)clientXArg.AsNumber();
        if (clientYArg is not null && clientYArg.IsNumber()) clientY = (float)clientYArg.AsNumber();
        if (btn is not null && btn.IsNumber()) button = (int)btn.AsNumber();
        if (ctrl is not null && ctrl.IsBoolean()) ctrlKey = ctrl.AsBoolean();
        if (alt is not null && alt.IsBoolean()) altKey = alt.AsBoolean();
        if (shift is not null && shift.IsBoolean()) shiftKey = shift.AsBoolean();
        if (meta is not null && meta.IsBoolean()) metaKey = meta.AsBoolean();
    }

    /// <summary>Legacy KeyboardEvent.initKeyboardEvent — subset stored.</summary>
    public void initKeyboardEvent(JsValue typeArg, JsValue? bubblesArg = null, JsValue? cancelableArg = null,
        JsValue? view = null, JsValue? keyArg = null, params JsValue[] _)
    {
        initEvent(typeArg, bubblesArg, cancelableArg);
        if (!Dispatching && keyArg is not null && keyArg.IsString()) key = keyArg.AsString();
    }

    /// <summary>WebIDL Window? conversion for UIEvent.view: the value must be the realm's
    /// window or null. In this engine <c>window === globalThis</c> (the HostShim aliases
    /// them), so the check is a global-object identity test plus the host-wrapped window
    /// proxies of nested contexts; anything else raises a TypeError. The realm is taken
    /// from the value itself — the process-wide singleton may belong to another page
    /// (unit tests parse child pages that restore it).</summary>
    private static bool IsWindowValue(JsValue v)
    {
        var engine = v.Engine ?? JsEngine.Instance?.RawEngine;
        if (engine is null || v.Native is not { } native) return false;
        if (engine.UnwrapHost(native) is JsWindow or JsWindowProxy) return true;
        using var global = engine.Realm.Global();
        return native.SameValue(global);
    }

    /// <summary>Reads the UIEvent init members the base superset reader does not cover:
    /// <c>view</c> (Window? — wrong type raises TypeError) and the <c>detail</c> default
    /// (UIEvent.detail is a long defaulting to 0; the base reader leaves it null when the
    /// dictionary omits it). Called by the per-interface subclasses after the base read.</summary>
    private protected void ReadUiEventInit(JsValue options)
    {
        if (!options.IsObject()) { detail = 0; return; }
        var o = options.AsObject();
        var d = o.Get("detail");
        if (d.IsUndefined() || d.IsNull()) detail = 0;
        var v = o.Get("view");
        if (v.IsUndefined() || v.IsNull()) return;
        if (!IsWindowValue(v))
        {
            const string message = "Failed to construct 'UIEvent': The provided value is not of type 'Window'.";
            var engine = v.Engine ?? JsEngine.Instance?.RawEngine;
            throw engine is not null
                ? JsErrors.Native(engine, "TypeError", message)
                : JsErrors.Native("TypeError", message);
        }
        view = v;
    }
}

/// <summary>CustomEvent (DOM §2.9): like Event plus a <c>detail</c> payload defaulting to
/// null. The base superset reader already reads <c>detail</c>; the subclass exists so the
/// wrapper brands into CustomEvent.prototype.</summary>
public class JsCustomEvent : JsEvent
{
    public JsCustomEvent(string type) : base(type) { InterfaceName = "CustomEvent"; }
    public JsCustomEvent(string type, JsValue options) : base(type, options) { InterfaceName = "CustomEvent"; }
}

/// <summary>UIEvent: Event plus <c>view</c> (Window?) and <c>detail</c> (long, default 0).</summary>
public class JsUiEvent : JsEvent
{
    public JsUiEvent(string type) : base(type) { InterfaceName = "UIEvent"; detail = 0; }
    public JsUiEvent(string type, JsValue options) : base(type, options)
    {
        InterfaceName = "UIEvent";
        ReadUiEventInit(options);
    }
}

/// <summary>FocusEvent: UIEvent plus <c>relatedTarget</c>.</summary>
public class JsFocusEvent : JsUiEvent
{
    public JsFocusEvent(string type) : base(type) { InterfaceName = "FocusEvent"; }
    public JsFocusEvent(string type, JsValue options) : base(type, options) { InterfaceName = "FocusEvent"; }
}

/// <summary>MouseEvent: UIEvent plus the coordinate/button/modifier members. The base
/// superset reader covers clientX/clientY/button/modifiers; the subclass adds screenX/
/// screenY/buttons and brands into MouseEvent.prototype.</summary>
public class JsMouseEvent : JsUiEvent
{
    public JsMouseEvent(string type) : base(type) { InterfaceName = "MouseEvent"; }
    public JsMouseEvent(string type, JsValue options) : base(type, options) { InterfaceName = "MouseEvent"; }
}

/// <summary>WheelEvent: MouseEvent plus deltaX/deltaY/deltaZ/deltaMode (read by the base
/// superset reader).</summary>
public class JsWheelEvent : JsMouseEvent
{
    public JsWheelEvent(string type) : base(type) { InterfaceName = "WheelEvent"; }
    public JsWheelEvent(string type, JsValue options) : base(type, options) { InterfaceName = "WheelEvent"; }
}

/// <summary>PointerEvent: MouseEvent plus the pointer members (read by the base superset
/// reader).</summary>
public class JsPointerEvent : JsMouseEvent
{
    public JsPointerEvent(string type) : base(type) { InterfaceName = "PointerEvent"; }
    public JsPointerEvent(string type, JsValue options) : base(type, options) { InterfaceName = "PointerEvent"; }
}

/// <summary>KeyboardEvent: UIEvent plus key/code/location/repeat/isComposing/charCode/
/// keyCode/which and the modifiers (read by the base superset reader).</summary>
public class JsKeyboardEvent : JsUiEvent
{
    public JsKeyboardEvent(string type) : base(type) { InterfaceName = "KeyboardEvent"; }
    public JsKeyboardEvent(string type, JsValue options) : base(type, options) { InterfaceName = "KeyboardEvent"; }
}

/// <summary>CompositionEvent: UIEvent plus <c>data</c> (read by the base superset reader).</summary>
public class JsCompositionEvent : JsUiEvent
{
    public JsCompositionEvent(string type) : base(type) { InterfaceName = "CompositionEvent"; }
    public JsCompositionEvent(string type, JsValue options) : base(type, options) { InterfaceName = "CompositionEvent"; }
}

/// <summary>InputEvent: UIEvent subclass presenting the InputEvent interface.</summary>
public class JsInputEvent : JsUiEvent
{
    public JsInputEvent(string type) : base(type) { InterfaceName = "InputEvent"; }
    public JsInputEvent(string type, JsValue options) : base(type, options) { InterfaceName = "InputEvent"; }
}

/// <summary>TextEvent: UIEvent subclass presenting the TextEvent interface.</summary>
public class JsTextEvent : JsUiEvent
{
    public JsTextEvent(string type) : base(type) { InterfaceName = "TextEvent"; }
    public JsTextEvent(string type, JsValue options) : base(type, options) { InterfaceName = "TextEvent"; }
}
