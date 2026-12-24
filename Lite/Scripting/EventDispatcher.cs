using Lite.Scripting.Runtime;
using Lite.Models;
using Lite.Scripting.Dom;

namespace Lite.Scripting;

/// <summary>
/// Central event dispatcher with full DOM capturing → at-target → bubbling phases.
/// </summary>
internal static class EventDispatcher
{
    /// <summary>
    /// Dispatches <paramref name="eventType"/> to the node identified by
    /// <paramref name="nodeKey"/>. Also executes inline on* attribute code
    /// (e.g. onclick="...") through the active <see cref="JsEngine"/>.
    /// Returns <c>true</c> if at least one handler ran (caller should redraw).
    /// </summary>
    internal static bool Dispatch(Guid nodeKey, string eventType, LayoutNode? root)
    {
        var node = Find(root, nodeKey);
        if (node is null) return false;

        return JsEngine.Instance is { } engine && Dispatch(node, eventType, engine);
    }

    /// <summary>The same for a node already found, through the engine of its own document.</summary>
    internal static bool Dispatch(LayoutNode node, string eventType, JsEngine engine)
    {
        var evt = new JsEvent();
        evt.Init(eventType, true, true);
        evt.target = JsElement.For(engine.RawEngine, node);

        return DispatchEvent(node, evt, engine);
    }

    /// <summary>Dispatches a simple named event to a specific node through the given engine
    /// (e.g. an iframe's <c>load</c>). Builds the JsEvent and runs the full propagation path.
    /// <paramref name="trusted"/> marks user-agent-generated events — focus/blur fired by the
    /// focus() API or by interaction report <c>isTrusted</c> true, like real browsers.</summary>
    internal static bool DispatchToNode(LayoutNode node, string eventType, JsEngine engine, bool bubbles = false, bool trusted = false)
    {
        var evt = new JsEvent();
        evt.Init(eventType, bubbles, false);
        evt.isTrusted = trusted;
        evt.target = JsElement.For(engine.RawEngine, node);
        return DispatchEvent(node, evt, engine);
    }

    /// <summary>Dispatches a simple named event targeting <c>document</c> (HTML §"the end":
    /// readystatechange, DOMContentLoaded). Runs window capture, document at-target, and
    /// (when <paramref name="bubbles"/>) window bubble.</summary>
    internal static bool DispatchToDocument(string eventType, JsEngine engine, bool bubbles = false, bool trusted = true)
    {
        var document = engine.DocumentFacade;
        if (document is null) return false;
        var evt = new JsEvent();
        evt.Init(eventType, bubbles, false);
        evt.isTrusted = trusted;
        evt.target = document;
        evt.Dispatching = true;
        // composedPath() while travelling: document target, window above it (this
        // dispatcher always walks the window entry — see the phases below).
        evt.DispatchPath = new List<object?> { document, engine.RawEngine.GetValue("window") };
        var handled = false;
        try
        {
            evt.eventPhase = 1;
            if (!evt.PropagationStopped)
            {
                evt.currentTarget = engine.RawEngine.GetValue("window");
                if (engine.WindowPathListeners(eventType, evt, capture: true))
                    handled = true;
            }
            evt.eventPhase = 2;
            if (!evt.PropagationStopped)
            {
                evt.currentTarget = document;
                if (document.InvokePathListeners(eventType, evt, capturePhase: true))
                    handled = true;
                if (!evt.PropagationStopped && !evt.ImmediatePropagationStopped && document.InvokePathListeners(eventType, evt, capturePhase: false))
                    handled = true;
            }
            if (bubbles && !evt.PropagationStopped)
            {
                evt.eventPhase = 3;
                evt.currentTarget = engine.RawEngine.GetValue("window");
                if (engine.WindowPathListeners(eventType, evt, capture: false))
                    handled = true;
            }
        }
        finally
        {
            evt.Dispatching = false;
            evt.DispatchPath = null;
            evt.eventPhase = 0;
            evt.currentTarget = null;
        }
        return handled;
    }

    /// <summary>
    /// Dispatches a JsEvent through the full propagation path (DOM §2.9): window → document →
    /// the node ancestors root-first → the target, capture then at-target then bubble. The
    /// window and document are virtual path entries — they exist only when the target is
    /// attached to the engine's document tree, and each carries its own listener store.
    /// </summary>
    internal static bool DispatchEvent(LayoutNode targetNode, JsEvent evt, JsEngine engine)
    {
        // Dispatch flag (DOM §2.9): an event already travelling its path can't be re-dispatched.
        if (evt.Dispatching)
            throw JsErrors.Dom("InvalidStateError", "Failed to execute 'dispatchEvent': The event is already being dispatched.");

        var handled = false;
        var eventType = evt.type;
        evt.Dispatching = true;

        // Determine which document (if any) owns the target's connected tree.
        // Active document nodes include both window (unless type == "load", DOM §2.9) and document;
        // detached/cloned/implementation documents include that document facade without window.
        var activeDocument = engine.DocumentFacade;
        JsDocument? pathDocument = null;
        var inActiveDocument = false;
        if (activeDocument is not null && WalkToRoot(targetNode, activeDocument.RootNode))
        {
            pathDocument = activeDocument;
            inActiveDocument = true;
        }
        else if (targetNode.DomNode is { } domNode)
        {
            var rootDom = domNode;
            while (rootDom.Parent is not null) rootDom = rootDom.Parent;
            if (rootDom is AngleSharp.Dom.IDocument ownerDoc)
            {
                if (activeDocument is not null && ReferenceEquals(ownerDoc, activeDocument.SourceDocument))
                {
                    pathDocument = activeDocument;
                    inActiveDocument = true;
                }
                else
                {
                    pathDocument = engine.FacadeFor(ownerDoc);
                }
            }
        }
        var includeWindow = inActiveDocument && eventType != "load";
        JsValue? pathDocumentValue = pathDocument is null
            ? null
            : (inActiveDocument ? engine.RawEngine.GetValue("document") : JsValue.FromObject(engine.RawEngine, pathDocument));

        // Build ancestor chain (root → ... → parent)
        var ancestors = new List<LayoutNode>();
        for (var p = targetNode.Parent; p != null; p = p.Parent)
            ancestors.Add(p);
        ancestors.Reverse(); // root-first

        // DOM §2.9: the path is computed before dispatch starts and exposed through
        // composedPath() while the dispatch flag is set — target-first order:
        // target, parent, …, root, document, window.
        var path = new List<object?> { evt.target };
        for (var i = ancestors.Count - 1; i >= 0; i--)
            path.Add(JsElement.For(engine.RawEngine, ancestors[i]));
        if (pathDocumentValue is not null) path.Add(pathDocumentValue);
        if (includeWindow) path.Add(engine.RawEngine.GetValue("window"));
        evt.DispatchPath = path;

        // Phase 1: CAPTURING (window → document → root → parent)
        evt.eventPhase = 1;
        if (includeWindow && !evt.PropagationStopped)
        {
            evt.currentTarget = engine.RawEngine.GetValue("window");
            if (engine.WindowPathListeners(eventType, evt, capture: true))
                handled = true;
        }
        if (pathDocument is not null && !evt.PropagationStopped)
        {
            evt.currentTarget = pathDocumentValue;
            if (pathDocument.InvokePathListeners(eventType, evt, capturePhase: true))
                handled = true;
        }
        foreach (var ancestor in ancestors)
        {
            if (evt.PropagationStopped) break;
            evt.currentTarget = JsElement.For(engine.RawEngine, ancestor);
            if (InvokeListeners(ancestor, eventType, evt, engine, capturePhase: true))
                handled = true;
        }

        // Phase 2: AT_TARGET — capture pass then bubble pass (DOM §2.9).
        // Calling stopPropagation() during the capture pass cancels the bubble pass at target.
        if (!evt.PropagationStopped)
        {
            evt.eventPhase = 2;
            evt.currentTarget = evt.target;
            if (InvokeListeners(targetNode, eventType, evt, engine, capturePhase: true))
                handled = true;
            if (!evt.PropagationStopped && !evt.ImmediatePropagationStopped && InvokeListeners(targetNode, eventType, evt, engine, capturePhase: false))
                handled = true;
            // Inline handler
            if (!evt.PropagationStopped && !evt.ImmediatePropagationStopped && InvokeHandlerAttribute(targetNode, eventType, evt, engine))
                handled = true;
        }

        // Phase 3: BUBBLING (parent → root → document → window)
        if (evt.bubbles && !evt.PropagationStopped)
        {
            evt.eventPhase = 3;
            for (int i = ancestors.Count - 1; i >= 0; i--)
            {
                if (evt.PropagationStopped) break;
                var ancestor = ancestors[i];
                evt.currentTarget = JsElement.For(engine.RawEngine, ancestor);
                if (InvokeListeners(ancestor, eventType, evt, engine, capturePhase: false))
                    handled = true;
                // Inline handler on ancestors during bubbling
                if (!evt.ImmediatePropagationStopped && InvokeHandlerAttribute(ancestor, eventType, evt, engine))
                    handled = true;
            }
            if (pathDocument is not null && !evt.PropagationStopped)
            {
                evt.currentTarget = pathDocumentValue;
                if (pathDocument.InvokePathListeners(eventType, evt, capturePhase: false))
                    handled = true;
            }
            if (includeWindow && !evt.PropagationStopped && !evt.ImmediatePropagationStopped)
            {
                evt.currentTarget = engine.RawEngine.GetValue("window");
                if (engine.WindowPathListeners(eventType, evt, capture: false))
                    handled = true;
            }
        }

        evt.eventPhase = 0;
        evt.Dispatching = false;
        evt.DispatchPath = null;
        // The propagation flags describe the dispatch, not the event object: cancelBubble and
        // stop-immediate read false once the path completes (dom/events/Event-cancelBubble).
        evt.ResetPropagationFlags();
        // Run Promise continuations scheduled by the handlers (microtask checkpoint).
        engine.FlushMicrotasks();
        return handled;
    }

    private static bool WalkToRoot(LayoutNode node, LayoutNode root)
    {
        for (var p = (LayoutNode?)node; p != null; p = p.Parent)
            if (ReferenceEquals(p, root)) return true;
        return false;
    }

    /// <summary>Runs <paramref name="node"/>'s <c>on&lt;type&gt;</c> content attribute, if it has one.
    /// The attribute value is a function body taking the event as its <c>event</c> parameter, with
    /// <c>this</c> bound to the element (HTML §8.1.5.1).</summary>
    private static bool InvokeHandlerAttribute(LayoutNode node, string eventType, JsEvent evt, JsEngine engine)
    {
        if (!node.Attributes.TryGetValue("on" + eventType, out var inlineCode)) return false;
        engine.ExecuteEventHandler(inlineCode, JsValue.FromObject(engine.RawEngine, JsElement.For(engine.RawEngine, node)),
            JsValue.FromObject(engine.RawEngine, evt));
        return true;
    }

    internal static bool ToJsBool(JsValue? v)
    {
        if (v is null || v.IsUndefined() || v.IsNull()) return false;
        if (v.IsBoolean()) return v.AsBoolean();
        if (v.IsNumber()) { var n = v.AsNumber(); return n != 0 && !double.IsNaN(n); }
        if (v.IsString()) return v.AsString().Length > 0;
        return true;
    }

    internal static (bool Capture, bool Once) ParseListenerOptions(JsValue? options, bool readOnce = true)
    {
        if (options is null || options.IsUndefined() || options.IsNull()) return (false, false);
        if (options.IsObject())
        {
            var o = options.AsObject();
            var capture = ToJsBool(o.Get("capture"));
            var once = readOnce && ToJsBool(o.Get("once"));
            return (capture, once);
        }
        return (ToJsBool(options), false);
    }

    /// <summary>Invokes a DOM EventListener (function or { handleEvent } object) with the
    /// spec's <c>this</c> binding and <c>window.event</c> saved/restored around lookup+call.
    /// A listener another same-origin page added runs in that page's runtime, which also gets its
    /// errors and runs its promise jobs; once that page is gone the listener does nothing.</summary>
    internal static void InvokeListener(JsEngine? engine, Engine raw, JsValue handler, object? currentTarget, JsValue evtVal)
    {
        if (handler.Engine is { } own && !ReferenceEquals(own, raw))
        {
            if (JsEngine.For(own) is not { } owner) return;
            try { InvokeListener(owner, own, handler, currentTarget, evtVal); }
            catch (Exception ex) { owner.ReportListenerError(ex); }
            owner.FlushMicrotasks();
            return;
        }
        var prevEvent = raw.GetValue("event");
        raw.SetValue("event", evtVal);
        try
        {
            if (handler.IsCallable())
            {
                var thisVal = currentTarget is JsValue jv ? jv
                    : currentTarget is not null ? JsValue.FromObject(raw, currentTarget)
                    : raw.GetValue("window");
                raw.Call(handler, thisVal, evtVal);
            }
            else if (handler.IsObject())
            {
                // DOM §2.9 inner invoke: an object listener's handleEvent is Got at
                // dispatch time (every dispatch), a throwing getter propagates its exact
                // value, and a non-callable result — null, a number, or an absent
                // property — raises a TypeError. The dispatcher's per-listener catch
                // routes it to ReportListenerError, so it surfaces as an uncaught error
                // (the window "error" event) exactly like a throwing listener.
                var handleEvent = handler.AsObject().Get("handleEvent");
                if (!handleEvent.IsCallable())
                    throw JsErrors.Native(raw, "TypeError",
                        "The event listener's handleEvent property is not callable.");
                raw.Call(handleEvent, handler, evtVal);
            }
        }
        finally
        {
            raw.SetValue("event", prevEvent);
        }
    }

    private static bool InvokeListeners(LayoutNode node, string eventType, JsEvent evt, JsEngine engine, bool capturePhase)
    {
        var handled = false;
        var evtVal = JsValue.FromObject(engine.RawEngine, evt);
        foreach (var listener in node.EventListeners.ToList()) // ToList to allow modification during iteration
        {
            if (listener.EventType != eventType) continue;
            if (listener.Capture != capturePhase) continue;
            if (evt.ImmediatePropagationStopped) break;

            // The snapshot is taken at phase start, but DOM "inner invoke" checks the live list:
            // a listener removed by an earlier listener (or a nested dispatch) must not run.
            // Reference identity — a remove + re-add during dispatch is a new listener that was
            // not in the snapshot, so neither the old nor the new entry fires this dispatch.
            if (!node.EventListeners.Any(l => ReferenceEquals(l, listener))) continue;

            // A `once` listener is removed before it runs, so re-entrant dispatch can't re-invoke it.
            if (listener.Once) node.EventListeners.Remove(listener);

            try
            {
                if (listener.Handler is not null)
                    InvokeListener(engine, engine.RawEngine, listener.Handler, evt.currentTarget, evtVal);
                else
                    listener.LegacyHandler?.Invoke();
            }
            catch (Exception ex)
            {
                engine.ReportListenerError(ex);
            }
            handled = true;
        }
        return handled;
    }

    internal static LayoutNode? Find(LayoutNode? root, Guid key)
    {
        if (root is null) return null;
        var stack = new Stack<LayoutNode>();
        stack.Push(root);
        var visited = new HashSet<LayoutNode>(ReferenceEqualityComparer.Instance);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (!visited.Add(node)) continue;
            if (node.NodeKey == key) return node;
            for (int i = node.Children.Count - 1; i >= 0; i--)
                stack.Push(node.Children[i]);
        }
        return null;
    }
}
