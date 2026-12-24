using Lite.Models;
using Lite.Network;

namespace Lite.Scripting.Dom;

/// <summary>
/// Choosing a browsing context by keyword or name (HTML §5.1.6) and navigating it, shared by
/// <c>window.open</c> and by forms that carry a <c>target</c> or <c>formtarget</c>.
/// </summary>
internal static class BrowsingContextNavigation
{
    internal const string BlankDocument = "<!doctype html><html><head></head><body></body></html>";

    /// <summary>The existing context <paramref name="target"/> chooses, or null when it asks for
    /// a new one: empty, <c>_blank</c>, or a name no familiar context carries.</summary>
    internal static JsEngine? Resolve(JsEngine source, string target)
    {
        if (target.Length == 0 || Is(target, "_blank")) return null;
        if (Is(target, "_self")) return source;
        if (Is(target, "_parent")) return source.ParentContextEngine ?? source; // the top context is its own parent
        if (Is(target, "_top")) return TopOf(source);
        return AuxiliaryBrowsingContexts.FindByName(source, target);
    }

    private static bool Is(string target, string keyword) => target.Equals(keyword, StringComparison.OrdinalIgnoreCase);

    /// <summary>The top-level context of <paramref name="engine"/>'s tree (an auxiliary
    /// context is its own top — it has no parent context).</summary>
    internal static JsEngine TopOf(JsEngine engine)
    {
        var top = engine;
        while (top.ParentContextEngine is { } parent) top = parent;
        return top;
    }

    /// <summary>
    /// Sends a prepared form submission to the context its target names (HTML §4.10.22.3): the
    /// submitter's <c>formtarget</c> when it has one, else the form's <c>target</c>. Without a
    /// target, or when it chooses the submitting page itself, <paramref name="navigateSelf"/>
    /// gets the request. So does a target that would need a new context, which forms do not
    /// create yet.
    /// </summary>
    internal static void SubmitForm(LayoutNode form, LayoutNode? submitter, JsEngine source,
        NavigationRequest request, Action<NavigationRequest> navigateSelf)
    {
        string? target = null;
        if (submitter?.Attributes.TryGetValue("formtarget", out target) != true)
            form.Attributes.TryGetValue("target", out target);
        if (string.IsNullOrEmpty(target) || Is(target, "_self") || Is(target, "_blank"))
        {
            navigateSelf(request);
            return;
        }
        // Looked up from a task: a script that runs while its page is being parsed cannot see the
        // page's own iframes yet, nor the parent of the frame it runs in.
        source.EnqueueMacrotask(() =>
        {
            if (Resolve(source, target) is { } context &&
                (!ReferenceEquals(context, source) || source.ParentContextEngine is not null))
                QueueNavigation(source, context, request);
            else
                navigateSelf(request);
        });
    }

    /// <summary>Submits an untargeted form of a frame: the frame itself navigates.</summary>
    internal static void NavigateSelf(JsEngine frame, NavigationRequest request) => QueueNavigation(frame, frame, request);

    /// <summary>Follows a clicked link of a frame to the context its <c>target</c> names,
    /// or in the frame itself when it has none or asks for a new context. Only documents are
    /// loaded: a frame's content does not get to start the system's handler for another scheme.</summary>
    internal static void FollowFrameLink(LayoutNode link, JsEngine source, string href)
    {
        var target = link.Attributes.GetValueOrDefault("target", "");
        var context = target.Length == 0 ? source : Resolve(source, target) ?? source;
        var url = UrlUtils.Resolve(href.Trim(), source.DocumentBaseUrl) ?? href;
        if (ReferenceEquals(context, source) && url.Contains('#') && JsEngine.DiffersOnlyByFragment(source.CurrentUrl, url))
            source.Navigate(url, replace: false);
        else if (url == "about:blank" || Uri.TryCreate(url, UriKind.Absolute, out var absolute) && absolute.Scheme is "http" or "https" or "blob")
            QueueNavigation(source, context, new NavigationRequest(url), submitsForm: false);
    }

    /// <summary>Navigates <paramref name="context"/> from a macrotask of the top of its
    /// tree, because a frame's own queue dies with the document being replaced. A later
    /// navigation of the same frame supersedes one that has not started.</summary>
    private static void QueueNavigation(JsEngine source, JsEngine context, NavigationRequest request, bool submitsForm = true)
    {
        if (!MayNavigate(source, context, submitsForm)) return;
        var frame = (context.FrameElementWrapper as JsElement)?.Node;
        var version = frame is null ? 0 : ++frame.FrameNavigationVersion;
        TopOf(context).EnqueueMacrotask(() =>
        {
            if (frame is null)
            {
                Navigate(context, request, opener: null);
                return;
            }
            var parent = context.ParentContextEngine!;
            if (version != frame.FrameNavigationVersion || parent.IsDisposed ||
                !JsElement.For(parent.RawEngine, frame).isConnected) return;
            var replaced = frame.ChildPage?.Engine ?? context;
            NavigateFrame(replaced, request, opener: null);
            if (frame.ChildPage?.Engine is not { } current || ReferenceEquals(current, replaced)) return;
            // The replaced document is gone for good: point the WindowProxies held across the
            // tree at its successor, then free its QuickJS runtime.
            AuxiliaryBrowsingContexts.RetargetProxies(parent, replaced, current);
            replaced.Dispose();
        });
    }

    /// <summary>HTML §5.1.4 for a sandboxed page: it submits forms only with <c>allow-forms</c>,
    /// and navigates only itself, its own descendants and, with <c>allow-top-navigation</c>, the
    /// top-level context.</summary>
    private static bool MayNavigate(JsEngine source, JsEngine context, bool submitsForm)
    {
        if (source.SandboxFlags is not { } flags) return true;
        if (submitsForm && !flags.Contains("allow-forms")) return false;
        for (var engine = context; engine is not null; engine = engine.ParentContextEngine)
            if (ReferenceEquals(engine, source)) return true;
        return ReferenceEquals(context, TopOf(source)) && flags.Contains("allow-top-navigation");
    }

    /// <summary>Navigates an existing context. An auxiliary context is navigated from a task on
    /// its own queue, a frame at once, and a top-level page through its host.</summary>
    internal static void Navigate(JsEngine context, NavigationRequest request, JsEngine? opener)
    {
        if (AuxiliaryBrowsingContexts.RecordFor(context) is { } record)
            // Rulings-batch-15: navigating an existing auxiliary context is a task, not an
            // in-line re-parse. Enqueued on the context's own engine queue (co-sign condition 3)
            // with the record and request carried explicitly (condition 1); NavigateAuxiliary
            // re-reads record.Engine at run time.
            record.Engine.EnqueueMacrotask(() => NavigateAuxiliary(record, request));
        else if (context.ParentContextEngine is not null)
            NavigateFrame(context, request, opener);
        else
            context.RequestNavigation(request);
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
    internal static void NavigateAuxiliary(AuxiliaryBrowsingContext record, NavigationRequest request)
    {
        var url = request.Url;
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
                try { page = Parser.ParseChildPage(url, false, url, w, h, session, request: request); }
                catch { return; } // fetch failed: keep the current document (honest failure)
            }
        }
        finally { AuxiliaryBrowsingContexts.EndInit(); }
        AuxiliaryBrowsingContexts.Rebind(record, old, page.Engine, page);
        page.Engine.OnNavigate = req => NavigateAuxiliary(record, new NavigationRequest(req.Url));
    }

    /// <summary>Navigates an iframe context chosen by target resolution: re-parses through the
    /// same child-page pipeline a script-inserted iframe uses (parent engine + frame node, so
    /// ChildPage, the parent wiring and the sandbox flags all follow), carries a script-set
    /// window.name across, sets the opener the navigation brings (embedded-opener.html: a
    /// context navigated by window.open reports that opener), and queues the frame element's
    /// load event on the parent — the event the embedder observes.</summary>
    private static void NavigateFrame(JsEngine frameEngine, NavigationRequest request, JsEngine? opener)
    {
        var url = request.Url;
        var parent = frameEngine.ParentContextEngine;
        if (parent is null || frameEngine.FrameElementWrapper is not JsElement frameElement)
        {
            frameEngine.RequestNavigation(request);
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
                        parent, node, frameEngine.SandboxFlags, request: request);
                }
                catch
                {
                    frameEngine.RequestNavigation(request);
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
        parent.EnqueueMacrotask(() => EventDispatcher.DispatchToNode(node, "load", parent, bubbles: false, trusted: true));
    }
}
