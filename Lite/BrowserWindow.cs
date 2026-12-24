using System.Diagnostics;
using Lite.Animation;
using Lite.Interaction;
using Lite.Layout;
using Lite.Media;
using Lite.Models;
using Lite.Network;
using Lite.Platform;
using Lite.Scripting;
using SkiaSharp;

namespace Lite;

public class BrowserWindow
{
    private string _url;
    private readonly string _title;
    private readonly int _initialWidth;
    private readonly int _initialHeight;
    private readonly BrowserSession _session = new();

    private int _width;
    private int _height;
    private LayoutNode? _rootNode;

    /// <summary>The loaded document's layout root (null before the first load completes) —
    /// headless callers (visual runners) render from it after driving input.</summary>
    internal LayoutNode? RootNode => _rootNode;
    private IntPtr _pixels;
    private List<HitRegion> _hitRegions = [];
    private readonly Viewport _viewport = new();
    private IWindowHost _host = null!;
    // Headless mode (conformance harness, unit tests, embedding): the host is a no-op and
    // input-driven navigations complete synchronously — there is no UI thread to hand off to.
    private bool _headless;

    // Scrollbar drag state
    private bool _draggingScrollbar;
    // Held-modifier state for the DOM-key-name input path (SendKey): the bridge delivers one
    // key at a time with no modifier word, so chords like Shift+Tab are reconstructed here.
    private bool _keyShift, _keyCtrl, _keyAlt, _keyMeta;
    private float _scrollbarGrabOffset; // Y offset within thumb where drag started

    // Range slider drag state
    private Guid? _draggingRange;

    /// <summary>The node the current press started on, held until the matching release. A press
    /// that crosses elements clicks their nearest common inclusive ancestor rather than the
    /// element under the pointer at release (UI Events §3.5), so the mousedown target has to
    /// survive the interval between the two events.</summary>
    private LayoutNode? _pressTarget;
    private SKRect _draggingRangeRect;
    private float _rangeMin, _rangeMax, _rangeStep;

    // Animation timer
    private const uint AnimationTimerMs = 16; // ~60 fps
    private bool _timerRunning;

    // Browser-style loading indicator shown while a navigation loads on a background thread,
    // followed by a short cross-fade that reveals the rendered page.
    private LoadingAnimation? _loading;
    private PageTransition? _pageTransition;
    private SKBitmap? _transitionFrame; // keeps the on-screen composite's pixels alive

    // Background navigation handoff: written by the load task, read on the UI thread.
    // _loadReady is volatile so the non-volatile fields written before it are visible once set.
    private volatile bool _loadReady;
    private Page? _loadedPage;
    private Exception? _loadError;
    private string? _pendingUrl;
    private const long MinLoadingMs = 450; // keep the loading indicator visible at least this long

    // Change event: snapshot value on focus for comparison on blur
    private string? _focusedValueSnapshot;

    // RAF timing
    private readonly Stopwatch _rafStopwatch = Stopwatch.StartNew();

    public BrowserWindow(string url, string title = "Lite", int width = 800, int height = 600)
    {
        _url = url;
        _title = title;
        _initialWidth = width;
        _initialHeight = height;
    }

    /// <summary>A window on an explicit session — headless callers that load a page with the
    /// user's settings (a user style sheet enabled as a test prerequisite).</summary>
    internal BrowserWindow(string url, BrowserSession session, int width = 800, int height = 600)
        : this(url, "Lite", width, height)
    {
        _session = session;
    }

    public void Run()
    {
        AnimationEngine.Reset();
        var initialPage = Parser.TraversePage(new NavigationRequest(_url), _initialWidth, _initialHeight, _session, _sessionHistory);
        _rootNode = initialPage.Root;
        _url = initialPage.Root.DocumentState?.Address ?? _url;
        AnimationEngine.StartAnimations(_rootNode);

        // Bind viewport to JS engine for window.scrollTo/scrollBy
        JsEngine.Instance?.SetViewport(_viewport);

        _host = CreateHost();
        if (!_host.Create(_title, _initialWidth, _initialHeight))
        {
            Console.WriteLine("Window creation failed!");
            _host.Dispose();
            return;
        }

        // autofocus: focus first element with the attribute
        if (_rootNode != null)
        {
            var af = FindFirst(_rootNode, n => n.Attributes.ContainsKey("autofocus"));
            if (af != null) FormState.FocusedInput = af.NodeKey;
        }

        // Kick off the animation timer if the page has CSS animations
        if (_rootNode != null)
        {
            AnimationEngine.Tick(_rootNode); // initial frame
            StartAnimationTimer();
        }

        // Wake the message loop whenever the JS event loop queues work (timers, fetch, etc.).
        // PostTask is thread-safe, so this is safe to call from background timer threads.
        if (JsEngine.Instance is { } jsEngine)
        {
            jsEngine.TaskEnqueued += () => _host.PostTask();
            // Form submission (and other JS-driven navigation) routes through here.
            jsEngine.OnNavigate = request => Navigate(request);
            // document.title updates the window caption.
            jsEngine.OnTitleChange = t => _host.SetTitle(t.Length == 0 ? _title : t);
            // Reflect the parsed document's <title> in the caption.
            if (Parser.Document?.Title is { Length: > 0 } docTitle)
                _host.SetTitle(docTitle);
            // Flush any tasks already queued during initial script execution (incl. iframe load).
            if (jsEngine.HasPendingTreeTasks)
                _host.PostTask();
        }

        _host.RunLoop();
        _host.Dispose();
        _rootNode?.DocumentState?.Engine?.Dispose();
        _session.Dispose();
    }

    /// <summary>
    /// Headless initialization for the conformance harness and unit tests: loads the page and
    /// binds the engine exactly like <see cref="Run"/> — viewport, navigation and title hooks,
    /// autofocus, first frame — but against the supplied host and without entering a run loop;
    /// the caller drives the event loop and the <c>On*</c> input callbacks. A pre-parsed
    /// <paramref name="page"/> may be supplied instead of a URL (its engine becomes the active
    /// instance). Returns the page's engine, or null when the page carries none.
    /// </summary>
    internal JsEngine? RunHeadless(IWindowHost host, Page? page = null)
    {
        _headless = true;
        _host = host;
        AnimationEngine.Reset();
        var loaded = page ?? Parser.TraversePage(new NavigationRequest(_url), _initialWidth, _initialHeight, _session, _sessionHistory);
        _rootNode = loaded.Root;
        _url = loaded.Root.DocumentState?.Address ?? _url;
        _width = _initialWidth;
        _height = _initialHeight;
        _viewport.ViewportHeight = _height;
        AnimationEngine.StartAnimations(_rootNode);

        var engine = loaded.Engine;
        if (engine is null) return null;
        JsEngine.Instance = engine;
        engine.SetViewport(_viewport);
        engine.UpdateViewportSize(_width, _height);
        engine.TaskEnqueued += () => _host.PostTask();
        engine.OnNavigate = request => Navigate(request);
        engine.OnTitleChange = t => _host.SetTitle(t.Length == 0 ? _title : t);
        if (loaded.Document?.Title is { Length: > 0 } docTitle)
            _host.SetTitle(docTitle);

        // autofocus: focus first element with the attribute (mirrors Run()).
        var af = FindFirst(_rootNode, n => n.Attributes.ContainsKey("autofocus"));
        if (af != null) FormState.FocusedInput = af.NodeKey;

        AnimationEngine.Tick(_rootNode);
        (_pixels, _hitRegions) = Drawer.Draw(_width, _height, _rootNode, _viewport);
        return engine;
    }

    /// <summary>Picks the native windowing backend for the current OS.</summary>
    private IWindowHost CreateHost()
    {
        if (OperatingSystem.IsWindows()) return new Win32WindowHost(this);
        if (OperatingSystem.IsMacOS()) return new CocoaWindowHost(this);
        if (OperatingSystem.IsLinux()) return new X11WindowHost(this);
        throw new PlatformNotSupportedException("Lite supports Windows (Win32), macOS (Cocoa), and Linux (X11) windows.");
    }

    // ---- Host callbacks -------------------------------------------------------------------
    // Each native window host (Win32, X11) translates its events into these calls on the UI
    // thread. While a navigation is loading, interaction with the (soon-to-be-replaced) page
    // and its JS engine is frozen; paint, sizing, the timer (which drives the loading
    // animation) and close still run.

    /// <summary>The current frame: a BGRA8888 premultiplied buffer of <c>Width*Height</c> pixels.</summary>
    internal (IntPtr Pixels, int Width, int Height) Frame => (_pixels, _width, _height);

    /// <summary>Drains the JS event loop after <see cref="IWindowHost.PostTask"/> woke the UI thread.</summary>
    internal void OnTask()
    {
        if (_loading != null) return;
        if (_rootNode != null && JsEngine.Instance is { } taskEngine)
        {
            // A drained task may itself start a navigation (e.g. location.href = …).
            // Skip the live redraw while a loading/reveal overlay owns the screen so we
            // don't clobber its frame; the animation timer keeps it updated instead.
            if (taskEngine.DrainTree() && _loading == null && _pageTransition == null)
            {
                Redraw(_rootNode);
                _host.Invalidate();
                // A script that brought an animated image on screen needs the timer running.
                if (AnimatedImages.Pending(Environment.TickCount64))
                    StartAnimationTimer();
            }
            // If a drained task queued more work, make sure we come back for it.
            if (taskEngine.HasPendingTreeTasks)
                _host.PostTask();
        }
    }

    /// <summary>Animation timer tick: loading indicator, reveal cross-fade, then CSS animations and rAF.</summary>
    internal void OnTimer()
    {
        // Phase 1: a navigation is loading on a background thread. Animate the loading
        // indicator and commit the new page once it's ready (and has shown long enough).
        if (_loading != null)
        {
            if (_loadReady && _loading.ElapsedMs >= MinLoadingMs)
            {
                FinalizeNavigation();
            }
            else
            {
                var prevFrame = _transitionFrame;
                _pixels = _loading.RenderFrame(_width, _height, out _transitionFrame);
                prevFrame?.Dispose();
                _host.Invalidate();
            }
            return;
        }

        // Phase 2: reveal cross-fade out of the loading screen after a load completed.
        if (_pageTransition != null)
        {
            if (!_pageTransition.IsComplete)
            {
                var prevFrame = _transitionFrame;
                _pixels = _pageTransition.RenderFrame(_width, _height, out _transitionFrame);
                prevFrame?.Dispose();
                _host.Invalidate();
                return;
            }

            // Reveal finished — drop the snapshots and resume live rendering below.
            _pageTransition.Dispose();
            _pageTransition = null;
            _transitionFrame?.Dispose();
            _transitionFrame = null;
        }

        // Phase 3: normal CSS animation / requestAnimationFrame tick.
        if (_rootNode != null)
        {
            var stillRunning = AnimationEngine.Tick(_rootNode);
            // Animated images (GIF): show each one's frame due now.
            stillRunning |= AnimatedImages.Advance(Environment.TickCount64, _rootNode);

            // Dispatch animation/transition lifecycle events
            foreach (var ev in AnimationEngine.DrainEvents())
                EventDispatcher.Dispatch(ev.Node.NodeKey, ev.EventType, _rootNode);

            // Flush requestAnimationFrame callbacks
            var engine = JsEngine.Instance;
            var rafRan = engine?.FlushRAFTree(_rafStopwatch.Elapsed.TotalMilliseconds) ?? false;

            Redraw(_rootNode);
            _host.Invalidate();
            // The paint itself may have reached an animated image for the first time.
            if (!stillRunning && !(engine?.HasPendingTreeRAF ?? false) && !AnimatedImages.Pending(Environment.TickCount64))
                StopAnimationTimer();
        }
    }

    /// <summary>The client area changed size; re-lays out and repaints at the new size.</summary>
    internal void OnResize(int width, int height)
    {
        _width = width;
        _height = height;
        _viewport.ViewportHeight = _height;

        // While loading, only re-render the loading frame at the new size (re-sizing the
        // pixel buffer to match the client area) and leave the in-flight engine untouched.
        if (_loading != null)
        {
            var prevFrame = _transitionFrame;
            _pixels = _loading.RenderFrame(_width, _height, out _transitionFrame);
            prevFrame?.Dispose();
            _host.Invalidate();
            return;
        }

        // Update JS window.innerWidth / innerHeight
        JsEngine.Instance?.UpdateViewportSize(_width, _height);

        if (_pageTransition != null)
        {
            var prevFrame = _transitionFrame;
            _pixels = _pageTransition.RenderFrame(_width, _height, out _transitionFrame);
            prevFrame?.Dispose();
            _host.Invalidate();
            return;
        }

        if (_rootNode != null)
        {
            // Re-evaluate @media queries against the new viewport size
            _rootNode.ReapplyMediaStyles(_width, _height);
            (_pixels, _hitRegions) = Drawer.Draw(_width, _height, _rootNode, _viewport);
            _host.Invalidate();
        }
    }

    /// <summary>Paints the page after a script or an animation changed it. §5.11.3: the element
    /// under the pointer is hovered whether or not the pointer moved, so when the change put
    /// another one there its :hover rules apply (dom-hover-001: a timer removes the hovered
    /// element and the next one takes its place).</summary>
    private void Redraw(LayoutNode root)
    {
        (_pixels, _hitRegions) = Drawer.Draw(_width, _height, root, _viewport);
        if (_pointerPosition is not var (x, y) || !PseudoClassState.AnyDynamicRules) return;
        AnimationEngine.SnapshotForTransition(root);
        if (!PseudoClassState.UpdateHover(root, x, y + _viewport.ScrollY)) return;
        if (AnimationEngine.DetectAndStartTransitions(root)) StartAnimationTimer();
        (_pixels, _hitRegions) = Drawer.Draw(_width, _height, root, _viewport);
    }

    /// <summary>Where the pointer last was in the client area; null once it left.</summary>
    private (int X, int Y)? _pointerPosition;

    /// <summary>Re-renders the frame and hit regions from the current tree. Headless input
    /// injection refreshes before each gesture so hit-testing sees script-driven DOM changes.</summary>
    internal void RefreshFrame()
    {
        if (_rootNode != null) Redraw(_rootNode);
    }

    /// <summary>Mouse wheel at client point (x, y); <paramref name="delta"/> is in WHEEL_DELTA units (120 per notch, positive away from the user).</summary>
    internal void OnWheel(int x, int y, int delta)
    {
        if (_loading != null) return;
        var scrollAmount = -delta / 120f * 60f;

        // Try scrolling a per-element scrollable container first
        var contentPtY = y + _viewport.ScrollY;
        var scrollTarget = _rootNode != null
            ? FindScrollableAncestor(_rootNode, x, contentPtY)
            : null;

        // The wheel event targets the element under the cursor and bubbles (UI Events §3.5: the
        // scrolling container sees it by propagation, not by being the target) — a page listening
        // on the element it scrolled the pointer over must receive it. preventDefault() suppresses
        // the scroll regardless of which ancestor the listener sits on.
        var wheelTarget = HitTargetNode(x, contentPtY) ?? _rootNode;
        var wheelPrevented = DispatchWheelEvent(wheelTarget, x, y, contentPtY, -delta / 120f * 60f);

        if (!wheelPrevented)
        {
            if (scrollTarget?.ScrollState != null)
                scrollTarget.ScrollState.ScrollBy(scrollAmount);
            else
                _viewport.ScrollBy(scrollAmount);
        }

        if (_rootNode != null)
        {
            (_pixels, _hitRegions) = Drawer.Draw(_width, _height, _rootNode, _viewport);
            _host.Invalidate();
        }
    }

    /// <summary>Primary button pressed at client point (x, y).</summary>
    internal void OnMouseDown(int x, int y)
    {
        if (_loading != null) return;
        // A new press starts: anything the previous one held is stale (its release never came),
        // and a stale target would become the ancestor of some later click.
        _pressTarget = null;

        if (_viewport.HitThumb(x, y, _width))
        {
            _draggingScrollbar = true;
            _scrollbarGrabOffset = y - _viewport.ThumbTop;
            _host.CaptureMouse();
        }
        else if (_viewport.HitTrack(x, _width))
        {
            var targetScrollY = _viewport.ScrollYFromThumbTop(y, _viewport.ThumbHeight / 2f);
            _viewport.ScrollTo(targetScrollY);
            if (_rootNode != null)
            {
                (_pixels, _hitRegions) = Drawer.Draw(_width, _height, _rootNode, _viewport);
                _host.Invalidate();
            }
        }
        else
        {
            // Set :active on the node under cursor
            var contentY = y + _viewport.ScrollY;
            var pressed = PointerAt(TopRegionAt(x, contentY), x, y);
            if (_rootNode != null)
                AnimationEngine.SnapshotForTransition(_rootNode);
            if (PseudoClassState.SetActive(pressed.Root, pressed.X, pressed.ContentY) && _rootNode != null)
            {
                if (AnimationEngine.DetectAndStartTransitions(_rootNode))
                    StartAnimationTimer();
                (_pixels, _hitRegions) = Drawer.Draw(_width, _height, _rootNode, _viewport);
                _host.Invalidate();
            }

            // Dispatch mousedown event with coordinates. A press enters the element first, so the
            // boundary events fire before mousedown exactly as they do in a real browser (no
            // mousemove: the pointer is already where it is).
            if (_rootNode != null && !pressed.InFrame && JsEngine.Instance is { } enterEngine)
                DispatchPointerBoundary(x, y, contentY, enterEngine);
            if (TopRegionAt(x, contentY) is >= 0 and var downIndex)
            {
                var at = PointerAt(downIndex, x, y);
                _pressTarget = FindNodeByKey(at.Root, _hitRegions[downIndex].NodeKey);
                if (at.Engine != null && _pressTarget != null)
                    DispatchMouseEvent("mousedown", _pressTarget, at.X, at.Y, at.ContentY, at.Engine);
            }

            // Start range drag if clicking on a range slider
            if (_rootNode != null)
            {
                if (TopRegionAt(x, contentY) is >= 0 and var ri)
                {
                    var region = _hitRegions[ri];
                    var at = PointerAt(ri, x, y);
                    if (region.InputAction == InputAction.Range)
                    {
                        var node = FindNodeByKey(at.Root, region.NodeKey);
                        if (node != null)
                        {
                            node.Attributes.TryGetValue("min", out var minStr);
                            node.Attributes.TryGetValue("max", out var maxStr);
                            node.Attributes.TryGetValue("step", out var stepStr);
                            float.TryParse(minStr ?? "0", System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out var minV);
                            float.TryParse(maxStr ?? "100", System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out var maxV);
                            float.TryParse(stepStr ?? "1", System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out var step);
                            _draggingRange = node.NodeKey;
                            _draggingRangeRect = region.Bounds;
                            _rangeMin = minV;
                            _rangeMax = maxV;
                            _rangeStep = step;
                            // Set initial value at click position
                            var ratio = Math.Clamp((x - region.Bounds.Left) / region.Bounds.Width, 0f, 1f);
                            var newVal = minV + ratio * (maxV - minV);
                            newVal = (float)(Math.Round(newVal / step) * step);
                            newVal = Math.Clamp(newVal, minV, maxV);
                            FormState.TextInputValues[node.NodeKey] =
                                newVal == Math.Floor(newVal)
                                    ? ((int)newVal).ToString()
                                    : newVal.ToString(System.Globalization.CultureInfo.InvariantCulture);
                            DispatchToControl(node.NodeKey, "input");
                            (_pixels, _hitRegions) = Drawer.Draw(_width, _height, _rootNode, _viewport);
                            _host.Invalidate();
                        }
                    }
                    else if (region.InputAction == InputAction.MediaToggle)
                    {
                        var node = FindNodeByKey(at.Root, region.NodeKey);
                        if (node != null && at.Engine is { } mediaEngine)
                        {
                            var el = Scripting.Dom.JsElement.For(mediaEngine.RawEngine, node);
                            if (el.paused) el.play(); else el.pause();
                            _host.PostTask();
                            (_pixels, _hitRegions) = Drawer.Draw(_width, _height, _rootNode, _viewport);
                            _host.Invalidate();
                        }
                    }
                }
            }

            // A listener in a frame may have changed what the frame shows.
            if (pressed.InFrame && _rootNode != null)
            {
                (_pixels, _hitRegions) = Drawer.Draw(_width, _height, _rootNode, _viewport);
                _host.Invalidate();
            }
        }
    }

    /// <summary>Pointer moved to client point (x, y).</summary>
    internal void OnMouseMove(int x, int y)
    {
        if (_loading != null) return;
        if (_draggingScrollbar)
        {
            var targetScrollY = _viewport.ScrollYFromThumbTop(y, _scrollbarGrabOffset);
            _viewport.ScrollTo(targetScrollY);
            if (_rootNode != null)
            {
                (_pixels, _hitRegions) = Drawer.Draw(_width, _height, _rootNode, _viewport);
                _host.Invalidate();
            }
        }
        else if (_draggingRange != null && _rootNode != null)
        {
            var ratio = Math.Clamp((x - _draggingRangeRect.Left) / _draggingRangeRect.Width, 0f, 1f);
            var newVal = _rangeMin + ratio * (_rangeMax - _rangeMin);
            newVal = (float)(Math.Round(newVal / _rangeStep) * _rangeStep);
            newVal = Math.Clamp(newVal, _rangeMin, _rangeMax);
            FormState.TextInputValues[_draggingRange.Value] =
                newVal == Math.Floor(newVal)
                    ? ((int)newVal).ToString()
                    : newVal.ToString(System.Globalization.CultureInfo.InvariantCulture);
            DispatchToControl(_draggingRange.Value, "input");
            (_pixels, _hitRegions) = Drawer.Draw(_width, _height, _rootNode, _viewport);
            _host.Invalidate();
        }
        else
        {
            // Update :hover state
            var contentY = y + _viewport.ScrollY;
            _pointerPosition = x < 0 || y < 0 || x >= _width || y >= _height ? null : (x, y);
            // A pointer outside the frame cannot produce a release inside it, so the press is over
            // as far as this document is concerned (UI Events §3.5: no mouseup target, no click).
            if (x < 0 || y < 0 || x >= _width || y >= _height) _pressTarget = null;

            if (_rootNode != null)
                AnimationEngine.SnapshotForTransition(_rootNode);
            var hoverChanged = PseudoClassState.UpdateHover(_rootNode, x, contentY);
            if (hoverChanged && _rootNode != null)
            {
                if (AnimationEngine.DetectAndStartTransitions(_rootNode))
                    StartAnimationTimer();
                (_pixels, _hitRegions) = Drawer.Draw(_width, _height, _rootNode, _viewport);
                _host.Invalidate();
            }

            // The movement event sequence, after the hover state is current: mouseout/mouseover
            // when the hit target changed, then mousemove.
            if (_rootNode != null && JsEngine.Instance is { } moveEngine)
                DispatchPointerMove(x, y, contentY, moveEngine);
        }
    }

    /// <summary>Primary button released at client point (x, y).</summary>
    internal void OnMouseUp(int x, int y)
    {
        if (_loading != null) return;
        // Release range drag
        _draggingRange = null;

        if (_draggingScrollbar)
        {
            _draggingScrollbar = false;
            _host.ReleaseMouse();
            return;
        }

        // Clear :active state
        if (_rootNode != null)
            AnimationEngine.SnapshotForTransition(_rootNode);
        var activeChanged = PseudoClassState.ClearActive();
        if (activeChanged && _rootNode != null && AnimationEngine.DetectAndStartTransitions(_rootNode))
            StartAnimationTimer();

        var contentY = y + _viewport.ScrollY;
        var handled = false;
        var prevFocus = FormState.FocusedInput;

        // Close any open dropdown if clicking outside it
        var clickedOnDropdown = false;

        // Dispatch mouseup event with coordinates
        var upIndex = TopRegionAt(x, contentY);
        // The click target shares a document with the release point, so this holds for both.
        var at = PointerAt(upIndex, x, y);
        if (upIndex >= 0 && at.Engine != null && FindNodeByKey(at.Root, _hitRegions[upIndex].NodeKey) is { } upNode)
            DispatchMouseEvent("mouseup", upNode, at.X, at.Y, at.ContentY, at.Engine);

        // The click is targeted at the nearest common inclusive ancestor of the mousedown and
        // mouseup targets, and the activation behaviour that follows belongs to that same
        // element (UI Events §3.5) — a press that started on one sibling and ended on another
        // clicks their container, and pressing a button and releasing outside it submits
        // nothing.
        var (clickTarget, clickIndex) = ResolveClickTarget(upIndex, x, contentY);
        _pressTarget = null;
        if (clickTarget is not null && clickIndex < 0)
        {
            // The click target's own box does not answer at the release point — a container the
            // pointer reached only through a descendant, say. It is still the click's target.
            DispatchClickWithCoords(clickTarget.NodeKey, at);
            handled = true;
        }

        foreach (var ri in clickTarget is not null && clickIndex >= 0 ? new[] { clickIndex } : Array.Empty<int>())
        {
            var region = _hitRegions[ri];

            // Interaction focus (HTML §3.2.2): activating a form control focuses it, mirroring
            // HTMLElement.focus() — the document's activeElement moves and focus/focusin fire
            // (blur/focusout on the previous element), not just the layout focus state.
            if (region.InputAction != InputAction.None && at.Engine is { } focusEngine)
                FocusNode(FindNodeByKey(at.Root, region.NodeKey), focusEngine);

            if (region.Href != null)
            {
                if (!at.InFrame)
                    Navigate(region.Href);
                else if (clickTarget is { } link && !ClickIsCanceled(link.NodeKey, at))
                    Scripting.Dom.BrowsingContextNavigation.FollowFrameLink(link, at.Engine!, region.Href);
                handled = true;
                break;
            }

            if (region.InputAction == InputAction.TextInput)
            {
                FormState.FocusedInput = region.NodeKey;
                // Activation dispatches click on form controls too (the §4.11.5.3 input
                // event sequence ends in a click on the control), not only on buttons/links.
                DispatchClickWithCoords(region.NodeKey, at);
                handled = true;
                break;
            }

            if (region.InputAction is InputAction.Checkbox or InputAction.Radio)
            {
                // The dispatch itself changes the checkedness, as it does for script click().
                DispatchClickWithCoords(region.NodeKey, at);
                handled = true;
                break;
            }

            if (region.InputAction == InputAction.NumberUp || region.InputAction == InputAction.NumberDown)
            {
                var node = FindNodeByKey(at.Root, region.NodeKey);
                if (node != null)
                {
                    node.Attributes.TryGetValue("step", out var stepStr);
                    node.Attributes.TryGetValue("min", out var minStr);
                    node.Attributes.TryGetValue("max", out var maxStr);
                    node.Attributes.TryGetValue("value", out var defVal);
                    float.TryParse(stepStr ?? "1", System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var step);
                    float.TryParse(minStr, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var minV);
                    float.TryParse(maxStr, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var maxV);
                    var hasMin = !string.IsNullOrEmpty(minStr);
                    var hasMax = !string.IsNullOrEmpty(maxStr);
                    var curText = FormState.GetTextValue(node.NodeKey, defVal ?? "0");
                    float.TryParse(curText, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var curVal);
                    curVal += region.InputAction == InputAction.NumberUp ? step : -step;
                    if (hasMin && curVal < minV) curVal = minV;
                    if (hasMax && curVal > maxV) curVal = maxV;
                    FormState.TextInputValues[node.NodeKey] =
                        curVal == Math.Floor(curVal)
                            ? ((int)curVal).ToString()
                            : curVal.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    DispatchToControl(node.NodeKey, "input");
                }
                DispatchClickWithCoords(region.NodeKey, at);
                handled = true;
                break;
            }

            if (region.InputAction == InputAction.Range)
            {
                // Range click is handled in OnMouseDown; the click event still fires.
                DispatchClickWithCoords(region.NodeKey, at);
                handled = true;
                break;
            }

            if (region.InputAction == InputAction.SelectDropdown)
            {
                clickedOnDropdown = true;
                // Check if this is a dropdown option click
                if (FormState.OpenDropdown == region.NodeKey && Drawer.SelectOptionMap.TryGetValue(ri, out var optIdx))
                {
                    var node = FindNodeByKey(at.Root, region.NodeKey);
                    if (node != null)
                    {
                        node.Attributes.TryGetValue("_optionValues", out var optValStr);
                        if (optValStr != null)
                        {
                            var vals = optValStr.Split('|');
                            if (optIdx < vals.Length)
                                FormState.TextInputValues[node.NodeKey] = vals[optIdx];
                        }
                    }
                    FormState.OpenDropdown = null;
                }
                else if (FormState.OpenDropdown == region.NodeKey)
                {
                    // Clicking the select again closes it
                    FormState.OpenDropdown = null;
                }
                else
                {
                    // Open dropdown
                    FormState.OpenDropdown = region.NodeKey;
                }
                DispatchClickWithCoords(region.NodeKey, at);
                handled = true;
                break;
            }

            if (region.InputAction == InputAction.Button)
            {
                var canceled = ClickIsCanceled(region.NodeKey, at);
                var btn = FindNodeByKey(at.Root, region.NodeKey);
                // The top page submits even when a listener canceled the click.
                if (!(canceled && at.InFrame) && btn != null && IsSubmitControl(btn) && FindAncestorForm(btn) is { } submitForm)
                    SubmitForm(submitForm, btn);
                handled = true;
                break;
            }

            if (region.InputAction == InputAction.FileOpen)
            {
                OpenFilePicker(region.NodeKey);
                DispatchClickWithCoords(region.NodeKey, at);
                handled = true;
                break;
            }

            if (DispatchClickWithCoords(region.NodeKey, at))
            {
                handled = true;
                break;
            }
        }

        // Close dropdown if clicked elsewhere
        if (!clickedOnDropdown && FormState.OpenDropdown != null)
        {
            FormState.OpenDropdown = null;
            handled = true;
        }

        var focusChanged = !handled && FormState.FocusedInput != null;
        if (focusChanged)
        {
            var focused = FocusedNode();
            FormState.FocusedInput = null;
            // Clicking non-focusable content moves focus to the body: the active element
            // blurs (focus leaves it), mirroring script-initiated blur().
            if (focused is { } blurred)
            {
                if (EngineOf(blurred) is { } blurEngine)
                {
                    EventDispatcher.DispatchToNode(blurred, "blur", blurEngine, trusted: true);
                    EventDispatcher.DispatchToNode(blurred, "focusout", blurEngine, bubbles: true, trusted: true);
                }
                ClearActiveElements(blurred);
                PseudoClassState.SetFocus(null);
            }
        }

        // Fire "change" event if value changed since focus
        if (prevFocus != null && prevFocus != FormState.FocusedInput && _rootNode != null)
        {
            var currentVal = FormState.TextInputValues.GetValueOrDefault(prevFocus.Value, "");
            if (currentVal != (_focusedValueSnapshot ?? ""))
                DispatchToControl(prevFocus.Value, "change");
        }

        // Snapshot value for newly focused input
        if (FormState.FocusedInput != null && FormState.FocusedInput != prevFocus)
            _focusedValueSnapshot = FormState.TextInputValues.GetValueOrDefault(FormState.FocusedInput.Value, "");
        else if (FormState.FocusedInput == null)
            _focusedValueSnapshot = null;

        // Update :focus pseudo-class state
        if (FormState.FocusedInput != prevFocus)
        {
            if (_rootNode != null)
                AnimationEngine.SnapshotForTransition(_rootNode);
            PseudoClassState.SetFocus(FormState.FocusedInput is { } focusedKey ? FindInPages(_rootNode, focusedKey) : null);
            if (_rootNode != null && AnimationEngine.DetectAndStartTransitions(_rootNode))
                StartAnimationTimer();
        }

        if (at.InFrame) _host.PostTask();
        if ((handled || focusChanged || activeChanged || at.InFrame) && _rootNode != null)
        {
            (_pixels, _hitRegions) = Drawer.Draw(_width, _height, _rootNode, _viewport);
            _host.Invalidate();
        }
    }

    /// <summary>Key pressed or released; <paramref name="vk"/> is a Win32 virtual-key code (other hosts translate to it).</summary>
    internal void OnKey(bool down, int vk, KeyModifiers modifiers)
    {
        if (_loading != null) return;
        if (_rootNode == null) return;
        var proceed = DispatchKeyEvent(down, MapVirtualKey(vk), vk, MapVirtualKeyToCode(vk), modifiers);
        // Tab's default action is sequential focus navigation (Shift+Tab goes backwards).
        if (down && vk == 0x09 && proceed)
        {
            MoveFocus(modifiers.Shift);
            return;
        }

        // Handle Enter in single-line input → submit
        if (down && vk == 0x0D && FormState.FocusedInput != null)
        {
            var focNode = FindInPages(_rootNode, FormState.FocusedInput.Value);
            if (focNode != null && focNode.TagName == "INPUT")
            {
                // Walk up to find <form>, then submit (dispatch + navigate).
                if (FindAncestorForm(focNode) is { } formNode)
                    SubmitForm(formNode);
            }
        }
    }

    /// <summary>Key event from a DOM <c>key</c> value — the headless input bridge and hosts
    /// that only know key names. Resolves the Win32 code so <c>keyCode</c>/<c>code</c> match
    /// the native path; the key name is authoritative (unmapped printables keep theirs).</summary>
    internal void SendKey(string key, bool down)
    {
        if (_loading != null) return;
        if (_rootNode == null) return;
        var vk = ResolveVirtualKey(key);
        // Track held modifiers so shifted chords (Shift+Tab) work and every subsequent key
        // event carries the correct modifier flags.
        switch (vk)
        {
            case 0x10: _keyShift = down; break;
            case 0x11: _keyCtrl = down; break;
            case 0x12: _keyAlt = down; break;
            case 0x5B: _keyMeta = down; break;
        }
        var modifiers = new KeyModifiers(_keyCtrl, _keyShift, _keyAlt, _keyMeta);
        var proceed = DispatchKeyEvent(down, vk != 0 ? MapVirtualKey(vk) : key, vk, vk != 0 ? MapVirtualKeyToCode(vk) : "", modifiers);
        if (down && vk == 0x09 && proceed) MoveFocus(backward: _keyShift);
    }

    /// <summary>Sequential focus navigation (HTML §6.6.3): moves focus to the next (or
    /// previous) element in the sequential navigation order — positive tabindex values
    /// ascending, then tabindex 0 and the natively focusable elements in tree order — and
    /// wraps at the ends. Elements with a negative tabindex, disabled controls and elements
    /// that render no box are skipped. Returns whether focus moved.</summary>
    internal bool MoveFocus(bool backward)
    {
        if (_rootNode is null || JsEngine.Instance is not { } engine) return false;
        var order = SequentialFocusOrder(_rootNode);
        if (order.Count == 0) return false;
        var current = _rootNode.DocumentState?.ActiveElement;
        var index = current is null ? -1 : order.IndexOf(current);
        var next = backward
            ? order[index <= 0 ? order.Count - 1 : index - 1]
            : order[(index + 1) % order.Count];
        if (ReferenceEquals(next, current)) return false;
        AnimationEngine.SnapshotForTransition(_rootNode);
        var prevInput = FormState.FocusedInput;
        FormState.FocusedInput = next.TagName is "INPUT" or "TEXTAREA" or "SELECT" ? next.NodeKey : null;
        if (prevInput != FormState.FocusedInput)
            _focusedValueSnapshot = FormState.FocusedInput is { } focused
                ? FormState.TextInputValues.GetValueOrDefault(focused, "")
                : null;
        FocusNode(next, engine);
        if (AnimationEngine.DetectAndStartTransitions(_rootNode))
            StartAnimationTimer();
        (_pixels, _hitRegions) = Drawer.Draw(_width, _height, _rootNode, _viewport);
        _host.Invalidate();
        return true;
    }

    /// <summary>The document's sequential focus navigation order (HTML §6.6.3).</summary>
    internal static List<LayoutNode> SequentialFocusOrder(LayoutNode root)
    {
        var positive = new List<(int TabIndex, int Order, LayoutNode Node)>();
        var natural = new List<LayoutNode>();
        var seen = new HashSet<AngleSharp.Dom.INode>(ReferenceEqualityComparer.Instance);
        var order = 0;
        void Walk(LayoutNode node)
        {
            if (node.DomNode is AngleSharp.Dom.IElement && seen.Add(node.DomNode) && IsSequentiallyFocusable(node, out var tabIndex))
            {
                if (tabIndex > 0) positive.Add((tabIndex, order++, node));
                else natural.Add(node);
            }
            foreach (var child in node.Children) Walk(child);
        }
        Walk(root);
        return positive.OrderBy(p => p.TabIndex).ThenBy(p => p.Order).Select(p => p.Node).Concat(natural).ToList();
    }

    private static bool IsSequentiallyFocusable(LayoutNode node, out int tabIndex)
    {
        tabIndex = 0;
        var box = node.Box.BorderBox;
        if (box.Width <= 0 && box.Height <= 0) return false;
        if (node.Attributes.ContainsKey("disabled") && node.TagName is "BUTTON" or "INPUT" or "SELECT" or "TEXTAREA")
            return false;
        if (node.Attributes.TryGetValue("tabindex", out var raw) &&
            int.TryParse(raw.Trim(), System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out var parsed))
        {
            tabIndex = parsed;
            return parsed >= 0;
        }
        return node.TagName switch
        {
            "A" or "AREA" => node.Attributes.ContainsKey("href"),
            "INPUT" => !string.Equals(node.Attributes.GetValueOrDefault("type"), "hidden", StringComparison.OrdinalIgnoreCase),
            "BUTTON" or "SELECT" or "TEXTAREA" or "IFRAME" or "SUMMARY" => true,
            _ => node.Attributes.TryGetValue("contenteditable", out var editable) &&
                 (editable is "" || string.Equals(editable, "true", StringComparison.OrdinalIgnoreCase)),
        };
    }

    /// <summary>Interaction focus: mirrors <c>HTMLElement.focus()</c> from the input pipeline —
    /// the previous active element blurs (blur, focusout), the document's activeElement moves,
    /// and the new element receives focus/focusin (HTML §3.2.2, DOM focus events).</summary>
    /// <remarks>One element has the focus across the page and its frames: focus that moves to
    /// another document leaves the old one, and the elements that hold the new one's frame become
    /// their own documents' active elements.</remarks>
    private void FocusNode(LayoutNode? node, JsEngine engine)
    {
        if (node?.DocumentState is not { } state) return;
        var previous = FocusedNode();
        var leavesDocument = previous is not null && !ReferenceEquals(EngineOf(previous), engine);
        if (!leavesDocument) previous = state.ActiveElement;
        if (ReferenceEquals(previous, node)) return;
        if (previous is not null && EngineOf(previous) is { } previousEngine)
        {
            EventDispatcher.DispatchToNode(previous, "blur", previousEngine, trusted: true);
            EventDispatcher.DispatchToNode(previous, "focusout", previousEngine, bubbles: true, trusted: true);
        }
        if (leavesDocument)
        {
            ClearActiveElements(previous!);
            if (FormState.FocusedInput == previous!.NodeKey) FormState.FocusedInput = null;
        }
        state.ActiveElement = node;
        for (var frame = state.FrameNode; frame?.DocumentState is { } outer; frame = outer.FrameNode)
            outer.ActiveElement = frame;
        PseudoClassState.SetFocus(node);
        EventDispatcher.DispatchToNode(node, "focus", engine, trusted: true);
        EventDispatcher.DispatchToNode(node, "focusin", engine, bubbles: true, trusted: true);
    }

    /// <summary>Dispatches keydown/keyup to the focused element; returns false when a
    /// listener cancelled it (the key's default action must not run).</summary>
    private bool DispatchKeyEvent(bool down, string keyName, int vk, string code, KeyModifiers modifiers)
    {
        // Key events go to the focused element: the focused form control when there is one,
        // else the document's active element (tabindex, contenteditable), else the body.
        var targetNode = FormState.FocusedInput is { } focused ? FindInPages(_rootNode, focused) : null;
        targetNode ??= FocusedNode() is { } active && FindInPages(_rootNode, active.NodeKey) == active
            ? active
            : null;
        targetNode ??= FindFirst(_rootNode, n => n.TagName == "BODY");
        if (targetNode == null) return true;
        if (EngineOf(targetNode) is not { } jsEngine) return true;

        var evt = new Scripting.Dom.JsEvent();
        evt.Init(down ? "keydown" : "keyup", true, true);
        evt.key = keyName;
        evt.keyCode = vk;
        evt.code = code;
        evt.ctrlKey = modifiers.Ctrl;
        evt.shiftKey = modifiers.Shift;
        evt.altKey = modifiers.Alt;
        evt.metaKey = modifiers.Meta;
        evt.isTrusted = true; // user-agent-generated: native hosts and injected input alike
        evt.target = Scripting.Dom.JsElement.For(jsEngine.RawEngine, targetNode);
        EventDispatcher.DispatchEvent(targetNode, evt, jsEngine);
        var proceed = !evt.defaultPrevented;
        // UI Events §9.3.1: a character-producing key fires keypress after keydown and before
        // text input — printable keys carry the character code, Enter carries 13.
        if (down && (vk == 0x0D || (keyName.Length == 1 && !char.IsControl(keyName[0]))))
        {
            var press = new Scripting.Dom.JsEvent();
            press.Init("keypress", true, true);
            press.key = keyName;
            var charCode = vk == 0x0D ? 13 : keyName[0];
            press.charCode = charCode;
            press.keyCode = charCode;
            press.which = charCode;
            press.ctrlKey = modifiers.Ctrl;
            press.shiftKey = modifiers.Shift;
            press.altKey = modifiers.Alt;
            press.metaKey = modifiers.Meta;
            press.isTrusted = true;
            press.target = evt.target;
            EventDispatcher.DispatchEvent(targetNode, press, jsEngine);
            if (press.defaultPrevented) proceed = false;
        }
        return proceed;
    }

    /// <summary>A character was typed ('\b' for Backspace, '\r' for Enter).</summary>
    internal void OnChar(char c)
    {
        if (_loading != null) return;
        // WebDriver key code points (U+E000–U+E05F) are key codes, not text: a driver script
        // that sends a special key through send_keys makes the shim emit a char op for it,
        // and inserting a private-use character would corrupt the focused control's value.
        if (c is >= '\uE000' and <= '\uE05F') return;
        if (FormState.FocusedInput == null || _rootNode == null) return;
        if (c == '\b')
        {
            var key = FormState.FocusedInput.Value;
            if (FormState.TextInputValues.TryGetValue(key, out var cur) && cur.Length > 0)
                FormState.TextInputValues[key] = cur[..^1];
        }
        else if (c == '\r')
        {
            // Enter key — only allow in textareas
            var focusedNode = FindInPages(_rootNode, FormState.FocusedInput.Value);
            if (focusedNode?.TagName == "TEXTAREA")
            {
                var key = FormState.FocusedInput.Value;
                FormState.TextInputValues.TryGetValue(key, out var cur);
                FormState.TextInputValues[key] = (cur ?? string.Empty) + '\n';
            }
        }
        else if (!char.IsControl(c))
        {
            var key = FormState.FocusedInput.Value;
            FormState.TextInputValues.TryGetValue(key, out var cur);
            FormState.TextInputValues[key] = (cur ?? string.Empty) + c;
        }

        // Fire "input" event on the focused element
        DispatchToControl(FormState.FocusedInput.Value, "input");

        (_pixels, _hitRegions) = Drawer.Draw(_width, _height, _rootNode, _viewport);
        _host.Invalidate();
    }

    /// <summary>The cursor to show over client point (x, y) (CSS 2.1 §18.1): the topmost hit
    /// region's cursor, 'auto' resolved by context, with the url() image of a custom cursor.
    /// A region that only covers a margin does not answer — the same refusal the pointer paths
    /// make (<see cref="RegionClaimsPoint"/>).</summary>
    internal (CursorType Type, string? Image) CursorSpecAt(int x, int y)
    {
        var contentY = y + _viewport.ScrollY;
        return HitRegion.CursorAt(_hitRegions, x, contentY, r => RegionClaimsPoint(r, x, contentY));
    }

    internal CursorType CursorAt(int x, int y) => CursorSpecAt(x, y).Type;

    /// <summary>The bytes of a url() cursor image, through this window's session (cached by
    /// the session's HTTP stack); null when it cannot be fetched.</summary>
    internal byte[]? FetchCursorImage(string url) => Lite.Network.ResourceLoader.FetchBytes(url, null, _session);

    /// <summary>
    /// Handles a link click or scripted navigation. http(s) URLs load inside this window;
    /// non-http schemes (mailto:, etc.) open in the OS default browser. Pure fragment links
    /// (same document, differing only by #hash) scroll to the target and fire hashchange
    /// without a reload.
    /// </summary>
    private void Navigate(string href) => Navigate(new NavigationRequest(href));

    /// <summary>The browsing context's shared session history: every document this window
    /// loads reads and traverses the same list, so back/forward crosses documents.</summary>
    private readonly Lite.Scripting.Dom.SessionHistory _sessionHistory = new();

    private void Navigate(NavigationRequest request)
    {
        // A press does not survive the document it started in.
        _pressTarget = null;
        if (string.IsNullOrWhiteSpace(request.Url)) return;

        if (!Uri.TryCreate(new Uri(_url), request.Url, out var target)) return;

        // Same-document fragment navigation: scroll + hashchange, no reload.
        if (request.Method.Equals("GET", StringComparison.OrdinalIgnoreCase) &&
            DiffersOnlyByFragment(_url, target.AbsoluteUri))
        {
            if (JsEngine.Instance is { } navEngine)
            {
                var oldUrl = _url;
                _url = target.AbsoluteUri;
                navEngine.NotifyNavigated(_url);
                var frag = target.Fragment.TrimStart('#');
                navEngine.ScrollToFragment(frag);
                if (!string.Equals(oldUrl, _url, StringComparison.Ordinal))
                    navEngine.FireHashChange(oldUrl, _url);
            }
            if (_rootNode != null)
            {
                (_pixels, _hitRegions) = Drawer.Draw(_width, _height, _rootNode, _viewport);
                _host.Invalidate();
            }
            return;
        }

        // Headless (conformance harness, embedding): no UI thread animates a loading handoff,
        // so the navigation completes synchronously — load, commit, no loading screen or
        // reveal fade. Non-http(s) targets have no OS handler here and are dropped.
        if (_headless)
        {
            if (target.Scheme is not ("http" or "https")) return;
            var headlessUrl = target.ToString();
            _pendingUrl = headlessUrl;
            _loadedPage = null;
            _loadError = null;
            _loadReady = false;
            try { _loadedPage = Parser.TraversePage(request with { Url = headlessUrl }, _width, _height, _session, _sessionHistory); }
            catch (Exception ex) { _loadError = ex; }
            _loadReady = true;
            FinalizeNavigation();
            return;
        }

        // Non-http(s) schemes (mailto:, tel:, file:…) open in the OS default browser.
        if (target.Scheme is not ("http" or "https"))
        {
            Process.Start(new ProcessStartInfo(target.ToString()) { UseShellExecute = true });
            return;
        }

        // A navigation is already in flight — ignore re-entrant requests until it settles.
        if (_loading != null) return;

        // Internal link: load the new document on a background thread so the UI thread stays
        // free to animate a browser-style loading indicator while it fetches/parses/renders.
        var url = target.ToString();
        request = request with { Url = url };
        var navigationRequest = request;
        var w = _width;
        var h = _height;

        _pendingUrl = url;
        _loadedPage = null;
        _loadError = null;
        _loadReady = false;

        // Freeze the page we're leaving as a dimmed backdrop behind the loading bar, and show
        // the first loading frame immediately so there's no flash of the old page.
        _loading = new LoadingAnimation(CaptureFrame());
        _transitionFrame?.Dispose();
        _pixels = _loading.RenderFrame(w, h, out _transitionFrame);

        StartAnimationTimer(); // drives the loading animation + the completion check
        _host.Invalidate();

        Task.Run(() =>
        {
            try { _loadedPage = Parser.TraversePage(navigationRequest, w, h, _session, _sessionHistory); }
            catch (Exception ex) { _loadError = ex; }
            finally { _loadReady = true; } // volatile write — publishes the fields above
        });
    }

    /// <summary>
    /// Commits a finished background navigation: swaps in the new document, rebinds the JS
    /// engine to this window, and reveals the page with a short cross-fade out of the loading
    /// screen. Runs on the UI thread (from the animation timer) once the load is ready and the
    /// loading indicator has been shown for at least <see cref="MinLoadingMs"/>.
    /// </summary>
    private void FinalizeNavigation()
    {
        // The last loading frame doubles as the "from" image for the reveal fade.
        var fromImage = CaptureFrame();
        var newPage = _loadedPage;
        var newRoot = newPage?.Root;
        var error = _loadError;

        _loading?.Dispose();
        _loading = null;
        _loadedPage = null;
        _loadError = null;
        _loadReady = false;

        if (error != null || newRoot == null)
        {
            Console.WriteLine($"[Navigation] failed to load {_pendingUrl}: {error?.Message}");
            // Keep the page we were on; just repaint it live.
            if (_rootNode != null)
                (_pixels, _hitRegions) = Drawer.Draw(_width, _height, _rootNode, _viewport);
            fromImage?.Dispose();
            _host.Invalidate();
            return;
        }

        // Commit the new document (mirrors the setup in Run()). The outgoing engine may have
        // been created on a previous navigation's background thread — adopt it onto this thread
        // so its native runtime can be freed here. window.name persists across the navigation
        // (HTML §7.3): capture it before the outgoing engine tears down.
        var carriedName = _rootNode?.DocumentState?.Engine?.RawEngine.GetValue("name") is { } n && !n.IsUndefined() ? n.ToString() : null;
        _rootNode?.DocumentState?.Engine?.TransferTreeToCurrentThread();
        _rootNode?.DocumentState?.Engine?.Dispose();
        _url = newRoot.DocumentState?.Address ?? _pendingUrl!;
        FormState.FocusedInput = JsEngine.Instance?.DocumentState.ActiveElement is { } activeEl
            && activeEl.TagName is "INPUT" or "TEXTAREA" or "SELECT"
            ? activeEl.NodeKey
            : null;
        FormState.OpenDropdown = null;
        _viewport.ScrollTo(0);

        _rootNode = newRoot;
        AnimationEngine.ResetExcept(_rootNode);
        AnimationEngine.StartAnimations(_rootNode);

        // Rebind the freshly created JS engine (Parser.TraverseHtml replaced JsEngine.Instance).
        if (JsEngine.Instance is { } engine)
        {
            // Adopt the engine the background load created: from here on the UI thread drives
            // its event loop.
            engine.TransferTreeToCurrentThread();
            engine.SetViewport(_viewport);
            engine.UpdateViewportSize(_width, _height);
            engine.TaskEnqueued += () => _host.PostTask();
            engine.OnNavigate = request => Navigate(request);
            engine.OnTitleChange = t => _host.SetTitle(t.Length == 0 ? _title : t);
            if (!string.IsNullOrEmpty(carriedName)) engine.RawEngine.SetValue("name", carriedName);
            if (!engine.UrlMutatedByScript) engine.NotifyNavigated(_url);
            _host.SetTitle(newPage?.Document?.Title is { Length: > 0 } t2 ? t2 : _title);
        }

        // Re-apply autofocus for the freshly loaded page.
        var af = FindFirst(_rootNode, n => n.Attributes.ContainsKey("autofocus"));
        if (af != null) FormState.FocusedInput = af.NodeKey;

        AnimationEngine.Tick(_rootNode); // initial frame
        (_pixels, _hitRegions) = Drawer.Draw(_width, _height, _rootNode, _viewport);

        // Reveal the rendered page by fading out of the loading screen — windowed hosts only;
        // headless callers have no timer to drive the fade.
        if (!_headless)
        {
            var toImage = CaptureFrame();
            _pageTransition?.Dispose();
            _pageTransition = null;
            if (fromImage != null && toImage != null)
            {
                _pageTransition = new PageTransition(fromImage, toImage);
                _transitionFrame?.Dispose();
                _pixels = _pageTransition.RenderFrame(_width, _height, out _transitionFrame);
            }
            else
            {
                fromImage?.Dispose();
                toImage?.Dispose();
            }
        }
        else
        {
            fromImage?.Dispose();
            _pageTransition?.Dispose();
            _pageTransition = null;
        }

        // Run any tasks queued while scripts executed during the load (incl. iframe load events).
        if (JsEngine.Instance is { HasPendingTreeTasks: true })
            _host.PostTask();

        _host.Invalidate();
    }

    /// <summary>
    /// Copies the currently rendered pixel buffer into a standalone <see cref="SKImage"/>
    /// for use as a navigation snapshot. Returns null if nothing is drawn yet.
    /// </summary>
    private SKImage? CaptureFrame()
    {
        if (_pixels == IntPtr.Zero || _width <= 0 || _height <= 0) return null;
        var info = new SKImageInfo(_width, _height, SKColorType.Bgra8888, SKAlphaType.Premul);
        return SKImage.FromPixelCopy(info, _pixels, _width * 4);
    }

    private void StartAnimationTimer()
    {
        if (_timerRunning) return;
        _host.StartTimer(AnimationTimerMs);
        _timerRunning = true;
    }

    private void StopAnimationTimer()
    {
        if (!_timerRunning) return;
        _host.StopTimer();
        _timerRunning = false;
    }

    private static LayoutNode? FindNodeByKey(LayoutNode? root, Guid key)
    {
        if (root == null) return null;
        if (root.NodeKey == key) return root;
        foreach (var child in root.Children)
        {
            var result = FindNodeByKey(child, key);
            if (result != null) return result;
        }
        return null;
    }

    /// <summary>Finds a node in the page or in any of its frames.</summary>
    private static LayoutNode? FindInPages(LayoutNode? root, Guid key)
    {
        if (root is null) return null;
        if (FindNodeByKey(root, key) is { } own) return own;
        var pending = new Stack<LayoutNode>();
        pending.Push(root);
        while (pending.TryPop(out var node))
        {
            if (node.ChildPage is { } page && FindInPages(page.Root, key) is { } found) return found;
            foreach (var child in node.Children) pending.Push(child);
        }
        return null;
    }

    /// <summary>The engine of the document a node belongs to.</summary>
    private static JsEngine? EngineOf(LayoutNode node) => node.OwningDocument?.Engine ?? JsEngine.Instance;

    /// <summary>Fires a simple event at a form control of the page or of one of its frames.</summary>
    private void DispatchToControl(Guid key, string eventType)
    {
        if (FindInPages(_rootNode, key) is { } node && EngineOf(node) is { } engine)
            EventDispatcher.Dispatch(node, eventType, engine);
    }

    /// <summary>The focused element: the page's active element, or the one inside it when that is a
    /// frame. A script's focus() in a frame does not reach the documents around it, so with none
    /// here the control that takes the typing counts.</summary>
    private LayoutNode? FocusedNode()
    {
        LayoutNode? focused = null;
        for (var root = _rootNode; root?.DocumentState?.ActiveElement is { } active; root = active.ChildPage?.Root)
            focused = active;
        if (focused is null && FormState.FocusedInput is { } key && FindInPages(_rootNode, key) is { } input &&
            ReferenceEquals(input.DocumentState?.ActiveElement, input)) focused = input;
        return focused;
    }

    /// <summary>Takes the focus from a node's document and the documents that hold its frame.</summary>
    private void ClearActiveElements(LayoutNode focused)
    {
        for (var root = _rootNode; root?.DocumentState is { ActiveElement: { } active } state; root = active.ChildPage?.Root)
            state.ActiveElement = null;
        if (focused.DocumentState is { } own) own.ActiveElement = null;
    }

    private static LayoutNode? FindFirst(LayoutNode root, Func<LayoutNode, bool> predicate)
    {
        if (predicate(root)) return root;
        foreach (var child in root.Children)
        {
            var result = FindFirst(child, predicate);
            if (result != null) return result;
        }
        return null;
    }

    /// <summary>Dispatches a submit event for the form; if not prevented, navigates the form's target
    /// (this window, or the form's frame, unless it names another context) to the action URL.</summary>
    private void SubmitForm(LayoutNode form, LayoutNode? submitter = null)
    {
        var engine = EngineOf(form);
        if (engine == null || _rootNode == null) return;
        Interaction.FormSubmitter.Submit(form, engine, fireSubmitEvent: true, submitter,
            ReferenceEquals(engine, JsEngine.Instance)
                ? Navigate
                : request => Scripting.Dom.BrowsingContextNavigation.NavigateSelf(engine, request));
    }

    /// <summary>Shows the native Open dialog for an &lt;input type=file&gt;, records the chosen files
    /// in <see cref="FormState"/>, and fires an "input"/"change" event.</summary>
    private void OpenFilePicker(Guid nodeKey)
    {
        if (_rootNode == null) return;
        var node = FindInPages(_rootNode, nodeKey);
        if (node == null) return;

        var multiple = node.Attributes.ContainsKey("multiple");
        var accept = node.Attributes.GetValueOrDefault("accept", "");
        var paths = _host.ShowOpenFileDialog(accept, multiple);
        if (paths.Length == 0) return;

        var selected = new List<Interaction.SelectedFile>();
        foreach (var path in paths)
        {
            try
            {
                var info = new FileInfo(path);
                var text = info.Length <= 5_000_000 ? File.ReadAllText(path) : "";  // text-only model
                var modified = new DateTimeOffset(info.LastWriteTimeUtc).ToUnixTimeMilliseconds();
                selected.Add(new Interaction.SelectedFile(info.Name, info.Length, GuessMimeType(path), text, modified));
            }
            catch { /* skip unreadable files */ }
        }
        FormState.Files[nodeKey] = selected;

        // Notify listeners that the control's value changed.
        DispatchToControl(nodeKey, "input");
        DispatchToControl(nodeKey, "change");
    }

    private static string GuessMimeType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".svg" => "image/svg+xml",
        ".txt" => "text/plain",
        ".html" or ".htm" => "text/html",
        ".css" => "text/css",
        ".js" => "text/javascript",
        ".json" => "application/json",
        ".pdf" => "application/pdf",
        _ => "application/octet-stream",
    };

    /// <summary>True when two URLs are identical except for the #fragment.</summary>
    private static bool DiffersOnlyByFragment(string a, string b)
    {
        static string StripFragment(string u)
        {
            var i = u.IndexOf('#');
            return i < 0 ? u : u[..i];
        }
        return StripFragment(a) == StripFragment(b);
    }

    /// <summary>Walks up from a node to find its containing &lt;form&gt;.</summary>
    private static LayoutNode? FindAncestorForm(LayoutNode? node)
    {
        for (var p = node?.Parent; p != null; p = p.Parent)
            if (p.TagName == "FORM") return p;
        return null;
    }

    /// <summary>Whether a control submits its form when activated (button/input submit types).</summary>
    private static bool IsSubmitControl(LayoutNode node)
    {
        var type = node.Attributes.GetValueOrDefault("type", "").ToLowerInvariant();
        return node.TagName switch
        {
            "BUTTON" => type is "" or "submit",
            "INPUT" => type is "submit" or "image",
            _ => false,
        };
    }

    /// <summary>The node the pointer is currently over, for the boundary events of a move
    /// (UI Events §3.5: <c>mouseout</c> on the old target, <c>mouseover</c> on the new one).</summary>
    private LayoutNode? _pointerTarget;

    /// <summary>Whether a hit region answers for a client point. A region bounds a *layout* box,
    /// and a block's layout box carries its margins — but a margin lies outside the element's
    /// border edge and is painted by whatever is behind it, so pointer input over a margin belongs
    /// to the ancestor, never to the element (CSS 2.1 §8.1: margins are always transparent). This
    /// refuses exactly that one claim shape — a point inside the node's margin box but outside its
    /// border box — and leaves every other region answering as before, including widget sub-rects
    /// and inline fragments that legitimately sit outside the node's own box.
    /// <c>uievents/order-of-events/mouse-events/click-on-body.html</c> is the case: #guineapig's
    /// 100px bottom margin registered as a hit region, so the click that belongs to the blue
    /// &lt;body&gt; behind it reported #guineapig. The same defect sat under every click, hover and
    /// focus case, because the margin region swallowed the gap for mousedown, mouseup, the hit
    /// target and the InputAction dispatch alike.</summary>
    private bool RegionClaimsPoint(HitRegion region, int x, float contentY)
    {
        if (_rootNode is null) return true;
        if (FindNodeByKey(region.OwnerPage?.Root ?? _rootNode, region.NodeKey) is not { } node) return true;
        var box = node.Box;
        var (localX, localY) = (x - region.OwnerOffsetX, contentY - region.OwnerOffsetY);
        return !box.MarginBox.Contains(localX, localY) || box.BorderBox.Contains(localX, localY);
    }

    /// <summary>A pointer position as the document under it sees it: the page's own, or the frame's
    /// with coordinates relative to the frame.</summary>
    private readonly record struct PointerTarget(LayoutNode? Root, JsEngine? Engine, int X, int Y, float ContentY, bool InFrame);

    /// <summary>The client point (x, y) in the document that owns a hit region (-1: the page).</summary>
    private PointerTarget PointerAt(int regionIndex, int x, int y)
    {
        var contentY = y + _viewport.ScrollY;
        if (regionIndex < 0 || _hitRegions[regionIndex] is not { OwnerPage: { } page } region)
            return new(_rootNode, JsEngine.Instance, x, y, contentY, InFrame: false);
        var localY = contentY - region.OwnerOffsetY;
        return new(page.Root, page.Engine, (int)MathF.Floor(x - region.OwnerOffsetX),
            (int)MathF.Floor(localY - page.Viewport.ScrollY), localY, InFrame: true);
    }

    /// <summary>The index of the topmost region that answers for a point, of the page or of a frame
    /// in it; -1 when there is none.</summary>
    private int TopRegionAt(int x, float contentY)
    {
        if (_rootNode is null) return -1;
        var top = -1;
        for (var ri = _hitRegions.Count - 1; ri >= 0; ri--)
        {
            var region = _hitRegions[ri];
            if (region.CursorOnly || !region.Bounds.Contains(x, contentY)) continue;
            // A link around a frame can add its region after the frame's: the frame is still inside
            // it, so below the topmost region only a frame's can still answer.
            if (top >= 0 && region.OwnerPage is null) continue;
            if (!RegionClaimsPoint(region, x, contentY)) continue;
            if (region.OwnerPage is not null) return top < 0 || Holds(_hitRegions[top], region) ? ri : top;
            top = ri;
        }
        return top;
    }

    /// <summary>Whether the frame that owns <paramref name="inner"/> lies inside the element of <paramref name="outer"/>.</summary>
    private static bool Holds(HitRegion outer, HitRegion inner)
    {
        for (var frame = inner.OwnerPage?.Root.DocumentState?.FrameNode; frame is not null; frame = frame.OwningDocument?.FrameNode)
            for (var node = frame; node is not null; node = node.Parent)
                if (node.NodeKey == outer.NodeKey) return true;
        return false;
    }

    /// <summary>The topmost hit region's node at a client point, or the root when nothing is under
    /// the cursor — the target a trusted pointer event is dispatched to.</summary>
    private LayoutNode? HitTargetNode(int x, float contentY)
    {
        if (_rootNode is null) return null;
        // Outside the viewport the pointer has left the page: no target, which is what makes a
        // mouseout carry relatedTarget null rather than pointing at the root.
        if (x < 0 || contentY < 0 || x >= _width || contentY >= _height) return null;
        for (var ri = _hitRegions.Count - 1; ri >= 0; ri--)
        {
            var region = _hitRegions[ri];
            // The parent page does not see what is inside a frame, so skip the child's regions here.
            if (region.CursorOnly || region.OwnerPage is not null) continue;
            if (!region.Bounds.Contains(x, contentY)) continue;
            if (!RegionClaimsPoint(region, x, contentY)) continue;
            if (FindNodeByKey(_rootNode, region.NodeKey) is { } node) return node;
        }
        return _rootNode;
    }

    /// <summary>
    /// The boundary events of a pointer move (UI Events §3.5 <c>mouseout</c>/<c>mouseover</c>,
    /// dispatched to the page, trusted): only when the hit target actually changed, which is why
    /// this is separate from <see cref="DispatchPointerMove"/>. <c>relatedTarget</c> is not set —
    /// JsEvent has no such member yet (patch request, lanes/B.md §7).
    /// </summary>
    private void DispatchPointerBoundary(int x, int y, float contentY, JsEngine engine)
    {
        var target = HitTargetNode(x, contentY);
        if (_rootNode is null || ReferenceEquals(target, _pointerTarget)) return;
        var previous = _pointerTarget;
        // The order is the spec's: the bubbling event on the old target, the non-bubbling
        // leave events up its chain (deepest first), then the same pair for the new target —
        // over (bubbling) and enter along its chain, outermost first (UI Events §3.5).
        var common = CommonAncestor(previous, target);
        // The boundary events carry the other target (UI Events §3.5): the element entered for
        // out/leave, the element left for over/enter, null when the pointer left or entered the page.
        var entered = target is null ? null : Scripting.Dom.JsElement.For(engine.RawEngine, target);
        var exited = previous is null ? null : Scripting.Dom.JsElement.For(engine.RawEngine, previous);
        if (previous is not null)
        {
            DispatchMouseEvent("mouseout", previous, x, y, contentY, engine, entered);
            foreach (var node in Chain(previous, common))
                DispatchNonBubbling("mouseleave", node, x, y, contentY, engine, entered);
        }
        _pointerTarget = target;
        if (target is not null)
        {
            DispatchMouseEvent("mouseover", target, x, y, contentY, engine, exited);
            var entering = Chain(target, common);
            entering.Reverse();   // outermost first
            foreach (var node in entering)
                DispatchNonBubbling("mouseenter", node, x, y, contentY, engine, exited);
        }
    }

    /// <summary>An element and its ancestors up to (excluding) <paramref name="stop"/> — the chain
    /// <c>mouseenter</c>/<c>mouseleave</c> ride on.</summary>
    private static List<LayoutNode> Chain(LayoutNode? node, LayoutNode? stop)
    {
        var chain = new List<LayoutNode>();
        for (var current = node; current is not null && !ReferenceEquals(current, stop); current = current.Parent)
            chain.Add(current);
        return chain;
    }

    /// <summary>The nearest common inclusive ancestor of two hit targets among the boxes that have
    /// a DOM identity — the click's own target (UI Events §3.5). Anonymous layout boxes (the block
    /// wrapper a block-level element gets inside a block-level link, the line boxes, the generated
    /// ::before/::after boxes) stand in for their element, so they are walked through: a press on
    /// one child of a link and a release on its sibling clicks the link, not the anonymous box
    /// between them. Null when the two share no element at all, which is the "no click" answer.</summary>
    private static LayoutNode? NearestCommonElement(LayoutNode press, LayoutNode release)
    {
        for (LayoutNode? candidate = press; candidate is not null; candidate = candidate.Parent)
        {
            if (candidate.TagName.StartsWith('#')) continue;
            for (LayoutNode? node = release; node is not null; node = node.Parent)
                if (ReferenceEquals(node, candidate)) return candidate;
        }
        return null;
    }

    /// <summary>The click target of a completed press, and the index of that target's own hit
    /// region when the release point lies inside it. UI Events §3.5 targets <c>click</c> at the
    /// nearest common inclusive ancestor of the <c>mousedown</c> and <c>mouseup</c> targets, so a
    /// press that started on one sibling and ended on another clicks their container — and the
    /// press/release pair, not the release alone, decides which element's activation behaviour
    /// runs. <paramref name="upIndex"/> is the region under the pointer at release (-1 when the
    /// pointer left the page, in which case there is no click at all).</summary>
    private (LayoutNode? Target, int Index) ResolveClickTarget(int upIndex, int x, float contentY)
    {
        if (_rootNode is null || upIndex < 0) return (null, -1);
        var upNode = FindNodeByKey(_hitRegions[upIndex].OwnerPage?.Root ?? _rootNode, _hitRegions[upIndex].NodeKey);
        if (upNode is null) return (null, -1);
        // A release with no prior press behaves as it always did. A held target removed between
        // press and release keeps whatever ancestor chain it has left, so the click still goes to
        // the ancestor the two share — and to nothing at all (not to the root) when they share
        // none, which is what a detached target leaves behind when its chain is broken.
        if (_pressTarget is null) return (upNode, upIndex);
        var target = NearestCommonElement(_pressTarget, upNode);
        if (target is null) return (null, -1);
        if (ReferenceEquals(target, upNode)) return (target, upIndex);
        // A crossed press: the target answers only through its own box, and only where the
        // release point is actually inside it.
        for (var ri = _hitRegions.Count - 1; ri >= 0; ri--)
        {
            var region = _hitRegions[ri];
            if (region.CursorOnly || region.NodeKey != target.NodeKey) continue;
            if (!region.Bounds.Contains(x, contentY)) continue;
            if (!RegionClaimsPoint(region, x, contentY)) continue;
            return (target, ri);
        }
        return (target, -1);
    }

    private static LayoutNode? CommonAncestor(LayoutNode? a, LayoutNode? b)
    {
        var ancestors = new HashSet<LayoutNode>();
        for (var current = a; current is not null; current = current.Parent) ancestors.Add(current);
        for (var current = b; current is not null; current = current.Parent)
            if (ancestors.Contains(current)) return current;
        return null;
    }

    /// <summary>An enter/leave event: dispatched to one node, never capturing or bubbling (UI
    /// Events §3.5 gives mouseenter/mouseleave <c>bubbles: false</c>).</summary>
    private void DispatchNonBubbling(string eventType, LayoutNode node, int x, int y, float contentY, JsEngine engine,
        object? related = null)
    {
        // The pointer counterpart fires first, exactly like the mouseover/over pair.
        if (PointerTypeFor(eventType) is { } pointerType)
            DispatchSingleEvent(pointerType, node, x, y, contentY, engine, bubbles: false, related: related);
        DispatchSingleEvent(eventType, node, x, y, contentY, engine, bubbles: false, related: related);
    }

    /// <summary>
    /// A pointer move over the page (HTML §"user interaction", UI Events §3.5): the boundary events
    /// if the target changed, then <c>mousemove</c> on the target, both through the same
    /// <see cref="DispatchMouseEvent"/> path a mouse-down uses (so the compatibility pointer event
    /// precedes each of them and <c>isTrusted</c> is set).
    /// </summary>
    /// <remarks>
    /// Hover styling is a separate, earlier step in <see cref="OnMouseMove"/>: the <c>:hover</c>
    /// pseudo-class must already be current when the event fires, because a listener can read it.
    /// </remarks>
    private void DispatchPointerMove(int x, int y, float contentY, JsEngine engine)
    {
        DispatchPointerBoundary(x, y, contentY, engine);
        if (_pointerTarget is { } target)
            DispatchMouseEvent("mousemove", target, x, y, contentY, engine);
    }

    private void DispatchMouseEvent(string eventType, LayoutNode node, int x, int y, float contentY, JsEngine engine,
        object? related = null)
    {
        // Pointer event fires before its compatibility mouse event (mousedown→pointerdown, etc.).
        if (PointerTypeFor(eventType) is { } pointerType)
            DispatchPointerOrMouse(pointerType, node, x, y, contentY, engine, isPointer: true, related);
        DispatchPointerOrMouse(eventType, node, x, y, contentY, engine, isPointer: false, related);
    }

    /// <summary>Dispatches a cancelable "wheel" event to the node under the cursor. Returns true if
    /// a listener called preventDefault() (so the host should not scroll).</summary>
    private bool DispatchWheelEvent(LayoutNode? node, int x, int y, float contentY, float deltaY)
    {
        if (node is null || JsEngine.Instance is not { } engine) return false;
        var evt = new Scripting.Dom.JsEvent();
        evt.Init("wheel", true, true);
        evt.clientX = x;
        evt.clientY = y;
        evt.pageX = x;
        evt.pageY = (int)contentY;
        evt.deltaY = deltaY;
        evt.isTrusted = true;   // user-agent-generated: the host's own wheel, or an injected one
        evt.target = Scripting.Dom.JsElement.For(engine.RawEngine, node);
        EventDispatcher.DispatchEvent(node, evt, engine);
        return evt.defaultPrevented;
    }

    private static string? PointerTypeFor(string mouseType) => mouseType switch
    {
        "mousedown" => "pointerdown",
        "mouseup" => "pointerup",
        "mousemove" => "pointermove",
        "mouseover" => "pointerover",
        "mouseout" => "pointerout",
        "mouseenter" => "pointerenter",
        "mouseleave" => "pointerleave",
        _ => null,
    };

    private void DispatchPointerOrMouse(string eventType, LayoutNode node, int x, int y, float contentY, JsEngine engine,
        bool isPointer, object? related = null) =>
        DispatchSingleEvent(eventType, node, x, y, contentY, engine, isPointer, bubbles: true, cancelable: true, related);

    private void DispatchSingleEvent(string eventType, LayoutNode node, int x, int y, float contentY, JsEngine engine,
        bool isPointer = false, bool bubbles = true, bool cancelable = true, object? related = null)
    {
        var evt = new Scripting.Dom.JsEvent();
        evt.Init(eventType, bubbles, cancelable);
        evt.clientX = x;
        evt.clientY = y;
        evt.pageX = x;
        evt.pageY = (int)contentY;
        evt.button = 0;
        evt.isTrusted = true;
        if (isPointer) { evt.pointerId = 1; evt.pointerType = "mouse"; evt.isPrimary = true; }
        evt.target = Scripting.Dom.JsElement.For(engine.RawEngine, node);
        evt.relatedTarget = related;
        EventDispatcher.DispatchEvent(node, evt, engine);
    }

    /// <summary>Dispatches a click to a node of the document under the pointer; true when a listener handled it.</summary>
    private static bool DispatchClickWithCoords(Guid nodeKey, in PointerTarget at) => DispatchClick(nodeKey, at).Handled;

    /// <summary>Dispatches a click; true when a listener canceled it.</summary>
    private static bool ClickIsCanceled(Guid nodeKey, in PointerTarget at) => DispatchClick(nodeKey, at).Canceled;

    private static (bool Handled, bool Canceled) DispatchClick(Guid nodeKey, in PointerTarget at)
    {
        if (at.Engine is not { } engine || FindNodeByKey(at.Root, nodeKey) is not { } node) return (false, false);

        var evt = new Scripting.Dom.JsEvent();
        evt.Init("click", true, true);
        evt.clientX = at.X;
        evt.clientY = at.Y;
        evt.pageX = at.X;
        evt.pageY = (int)at.ContentY;
        evt.button = 0;
        evt.isTrusted = true; // user-agent-generated: the activation step of a real (or injected) click
        var element = Scripting.Dom.JsElement.For(engine.RawEngine, node);
        evt.target = element;
        return (element.DispatchClick(evt, engine), evt.defaultPrevented);
    }

    /// <summary>Resolves a DOM <c>key</c> value (or its left/right modifier variant) to the
    /// Win32 virtual-key code the input callbacks take. Returns 0 for unmapped names; callers
    /// keep the original key string as the event's authoritative <c>key</c>.</summary>
    internal static int ResolveVirtualKey(string key) => key switch
    {
        "Backspace" => 0x08,
        "Tab" => 0x09,
        "Enter" or "Return" => 0x0D,
        "Shift" or "ShiftLeft" or "ShiftRight" => 0x10,
        "Control" or "ControlLeft" or "ControlRight" => 0x11,
        "Alt" or "AltLeft" or "AltRight" => 0x12,
        "Pause" => 0x13,
        "CapsLock" => 0x14,
        "Escape" or "Esc" => 0x1B,
        " " or "Space" => 0x20,
        "PageUp" => 0x21,
        "PageDown" => 0x22,
        "End" => 0x23,
        "Home" => 0x24,
        "ArrowLeft" => 0x25,
        "ArrowUp" => 0x26,
        "ArrowRight" => 0x27,
        "ArrowDown" => 0x28,
        "Insert" => 0x2D,
        "Delete" => 0x2E,
        "Cancel" => 0x03,
        "Clear" => 0x0C,
        "Help" => 0x2F,
        "Meta" or "MetaLeft" or "MetaRight" => 0x5B,
        "Separator" => 0x6C,
        "*" => 0x6A,
        "+" => 0x6B,
        ";" => 0xBA,
        "=" => 0xBB,
        "," => 0xBC,
        "-" => 0xBD,
        "." => 0xBE,
        "/" => 0xBF,
        "`" => 0xC0,
        "[" => 0xDB,
        "\\" => 0xDC,
        "]" => 0xDD,
        "'" => 0xDE,
        // WebDriver key code points (U+E000–U+E05F), the numbering WPT tests use:
        // E004=Tab, E008=Shift, E009=Control, E03D=Meta, E050–E053 right-side modifiers.
        "\uE001" => 0x03, // Cancel
        "\uE002" => 0x2F, // Help
        "\uE003" => 0x08, // Backspace
        "\uE004" => 0x09, // Tab
        "\uE005" => 0x0C, // Clear
        "\uE006" or "\uE007" => 0x0D, // Return / Enter
        "\uE008" => 0x10, // Shift
        "\uE009" => 0x11, // Control
        "\uE00A" => 0x12, // Alt
        "\uE00B" => 0x13, // Pause
        "\uE00C" => 0x1B, // Escape
        "\uE00D" => 0x20, // Space
        "\uE00E" => 0x21, // PageUp
        "\uE00F" => 0x22, // PageDown
        "\uE010" => 0x23, // End
        "\uE011" => 0x24, // Home
        "\uE012" => 0x25, // ArrowLeft
        "\uE013" => 0x26, // ArrowUp
        "\uE014" => 0x27, // ArrowRight
        "\uE015" => 0x28, // ArrowDown
        "\uE016" => 0x2D, // Insert
        "\uE017" => 0x2E, // Delete
        "\uE018" => 0xBA, // Semicolon
        "\uE019" => 0xBB, // Equals
        "\uE024" => 0x6A, // NumpadMultiply
        "\uE025" => 0x6B, // NumpadAdd
        "\uE026" => 0x6C, // NumpadSeparator
        "\uE027" => 0x6D, // NumpadSubtract
        "\uE028" => 0x6E, // NumpadDecimal
        "\uE029" => 0x6F, // NumpadDivide
        "\uE03D" => 0x5B, // Meta
        "\uE050" => 0x10, // ShiftRight
        "\uE051" => 0x11, // ControlRight
        "\uE052" => 0x12, // AltRight
        "\uE053" => 0x5B, // MetaRight
        _ when key.Length == 1 && key[0] is >= '\uE01A' and <= '\uE023' => 0x60 + (key[0] - '\uE01A'), // Numpad0–9
        _ when key.Length == 1 && key[0] is >= '\uE031' and <= '\uE03C' => 0x70 + (key[0] - '\uE031'), // F1–F12
        _ when key.Length == 1 && AsciiChar.IsDigit(key[0]) => key[0],
        _ when key.Length == 1 && AsciiChar.IsLetter(key[0]) => char.ToUpperInvariant(key[0]),
        _ when key.Length >= 2 && key[0] == 'F' && int.TryParse(key[1..], out var fn) && fn is >= 1 and <= 12 => 0x70 + fn - 1,
        _ => 0
    };

    private static string MapVirtualKey(int vk) => vk switch
    {
        0x08 => "Backspace",
        0x09 => "Tab",
        0x0D => "Enter",
        0x10 => "Shift",
        0x11 => "Control",
        0x12 => "Alt",
        0x13 => "Pause",
        0x14 => "CapsLock",
        0x1B => "Escape",
        0x20 => " ",
        0x21 => "PageUp",
        0x22 => "PageDown",
        0x23 => "End",
        0x24 => "Home",
        0x25 => "ArrowLeft",
        0x26 => "ArrowUp",
        0x27 => "ArrowRight",
        0x28 => "ArrowDown",
        0x2D => "Insert",
        0x2E => "Delete",
        0x03 => "Cancel",
        0x0C => "Clear",
        0x2F => "Help",
        0x5B => "Meta",
        0x6C => "Separator",
        >= 0x30 and <= 0x39 => ((char)vk).ToString(),
        >= 0x41 and <= 0x5A => ((char)vk).ToString().ToLower(),
        >= 0x60 and <= 0x69 => (vk - 0x60).ToString(),
        0x6A => "*",
        0x6B => "+",
        0x6D => "-",
        0x6E => ".",
        0x6F => "/",
        >= 0x70 and <= 0x7B => "F" + (vk - 0x70 + 1),
        0xBA => ";",
        0xBB => "=",
        0xBC => ",",
        0xBD => "-",
        0xBE => ".",
        0xBF => "/",
        0xC0 => "`",
        0xDB => "[",
        0xDC => "\\",
        0xDD => "]",
        0xDE => "'",
        _ => "Unidentified"
    };

    private static string MapVirtualKeyToCode(int vk) => vk switch
    {
        0x08 => "Backspace",
        0x09 => "Tab",
        0x0D => "Enter",
        0x10 => "ShiftLeft",
        0x11 => "ControlLeft",
        0x12 => "AltLeft",
        0x13 => "Pause",
        0x14 => "CapsLock",
        0x1B => "Escape",
        0x20 => "Space",
        0x21 => "PageUp",
        0x22 => "PageDown",
        0x23 => "End",
        0x24 => "Home",
        0x25 => "ArrowLeft",
        0x26 => "ArrowUp",
        0x27 => "ArrowRight",
        0x28 => "ArrowDown",
        0x2D => "Insert",
        0x2E => "Delete",
        0x03 => "Cancel",
        0x0C => "Clear",
        0x2F => "Help",
        0x5B => "MetaLeft",
        0x6C => "NumpadSeparator",
        >= 0x30 and <= 0x39 => "Digit" + (char)vk,
        >= 0x41 and <= 0x5A => "Key" + (char)vk,
        >= 0x60 and <= 0x69 => "Numpad" + (vk - 0x60),
        0x6A => "NumpadMultiply",
        0x6B => "NumpadAdd",
        0x6D => "NumpadSubtract",
        0x6E => "NumpadDecimal",
        0x6F => "NumpadDivide",
        >= 0x70 and <= 0x7B => "F" + (vk - 0x70 + 1),
        0xBA => "Semicolon",
        0xBB => "Equal",
        0xBC => "Comma",
        0xBD => "Minus",
        0xBE => "Period",
        0xBF => "Slash",
        0xC0 => "Backquote",
        0xDB => "BracketLeft",
        0xDC => "Backslash",
        0xDD => "BracketRight",
        0xDE => "Quote",
        _ => "Unidentified"
    };

    /// <summary>
    /// Finds the innermost scrollable ancestor at the given content-space coordinates.
    /// Returns null if no scrollable element contains the point.
    /// </summary>
    private static LayoutNode? FindScrollableAncestor(LayoutNode root, float x, float contentY)
    {
        LayoutNode? best = null;
        FindScrollableAt(root, x, contentY, ref best);
        return best;
    }

    private static void FindScrollableAt(LayoutNode node, float x, float contentY, ref LayoutNode? best)
    {
        var box = node.Box.BorderBox;
        if (box.Width <= 0 || box.Height <= 0) goto children;
        if (!box.Contains(x, contentY)) return;

        if (node.ScrollState != null && node.ScrollState.NeedsScrollbar)
            best = node;

    children:
        foreach (var child in node.Children)
            FindScrollableAt(child, x, contentY, ref best);
    }
}
