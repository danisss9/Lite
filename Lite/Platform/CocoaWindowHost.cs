using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Lite.Models;
using Lite.Platform.Cocoa;

namespace Lite.Platform;

/// <summary>
/// Native Cocoa/AppKit window host for macOS (Apple Silicon and Intel). Runs an explicit
/// <c>NSApplication</c> event loop on the main thread, renders <see cref="BrowserWindow.Frame"/>
/// through CoreGraphics inside a flipped <c>NSView</c>, and wakes the loop from background
/// threads with <c>NSEventTypeApplicationDefined</c>.
/// </summary>
[SupportedOSPlatform("macos")]
internal sealed class CocoaWindowHost(BrowserWindow window) : IWindowHost
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate byte BoolGetterDelegate(IntPtr self, IntPtr cmd);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DrawRectDelegate(IntPtr self, IntPtr cmd, CGRect dirtyRect);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void NotificationDelegate(IntPtr self, IntPtr cmd, IntPtr notification);

    // Pinned delegate instances for registered Objective-C method IMPs.
    private static readonly BoolGetterDelegate ReturnYesImp = static (_, _) => 1;
    private static readonly DrawRectDelegate DrawRectImp = OnDrawRect;
    private static readonly NotificationDelegate WindowWillCloseImp = OnWindowWillClose;
    private static readonly NotificationDelegate WindowDidResizeImp = OnWindowDidResize;

    private static readonly ConcurrentDictionary<IntPtr, CocoaWindowHost> HostsByView = new();
    private static readonly ConcurrentDictionary<IntPtr, CocoaWindowHost> HostsByWindow = new();

    private static readonly object ClassInitLock = new();
    private static IntPtr _viewClass;
    private static IntPtr _delegateClass;

    internal static bool HasActiveWindow => !HostsByWindow.IsEmpty;

    private IntPtr _app;
    private IntPtr _window;
    private IntPtr _view;
    private IntPtr _delegate;
    private IntPtr _colorSpace;

    private int _width;
    private int _height;
    private bool _dirty;
    private bool _running;

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private uint _timerIntervalMs;
    private long _nextTickMs;
    private CursorType _currentCursor = CursorType.Default;

    private static void EnsureClassesRegistered()
    {
        if (_viewClass != IntPtr.Zero) return;
        lock (ClassInitLock)
        {
            if (_viewClass != IntPtr.Zero) return;
            ObjC.EnsureFrameworksLoaded();

            var nsView = ObjC.GetClass("NSView");
            var viewCls = ObjC.AllocateClassPair(nsView, "LiteCocoaView", 0);
            if (viewCls != IntPtr.Zero)
            {
                ObjC.AddMethod(viewCls, ObjC.Sel("isFlipped"), Marshal.GetFunctionPointerForDelegate(ReturnYesImp), "c@:");
                ObjC.AddMethod(viewCls, ObjC.Sel("acceptsFirstResponder"), Marshal.GetFunctionPointerForDelegate(ReturnYesImp), "c@:");
                ObjC.AddMethod(viewCls, ObjC.Sel("drawRect:"), Marshal.GetFunctionPointerForDelegate(DrawRectImp), "v@:{CGRect={CGPoint=dd}{CGSize=dd}}");
                ObjC.RegisterClassPair(viewCls);
                _viewClass = viewCls;
            }
            else
            {
                _viewClass = ObjC.GetClass("LiteCocoaView");
            }

            var nsObject = ObjC.GetClass("NSObject");
            var delCls = ObjC.AllocateClassPair(nsObject, "LiteCocoaWindowDelegate", 0);
            if (delCls != IntPtr.Zero)
            {
                ObjC.AddMethod(delCls, ObjC.Sel("windowWillClose:"), Marshal.GetFunctionPointerForDelegate(WindowWillCloseImp), "v@:@");
                ObjC.AddMethod(delCls, ObjC.Sel("windowDidResize:"), Marshal.GetFunctionPointerForDelegate(WindowDidResizeImp), "v@:@");
                ObjC.RegisterClassPair(delCls);
                _delegateClass = delCls;
            }
            else
            {
                _delegateClass = ObjC.GetClass("LiteCocoaWindowDelegate");
            }
        }
    }

    public bool Create(string title, int width, int height)
    {
        var pool = ObjC.AutoreleasePoolPush();
        try
        {
            EnsureClassesRegistered();

            _app = ObjC.SendIntPtr(ObjC.GetClass("NSApplication"), ObjC.Sel("sharedApplication"));
            if (_app == IntPtr.Zero) return false;
            ObjC.SendBool(_app, ObjC.Sel("setActivationPolicy:"), ObjC.NSApplicationActivationPolicyRegular);
            ObjC.SendVoid(_app, ObjC.Sel("finishLaunching"));

            var style = ObjC.NSWindowStyleMaskTitled | ObjC.NSWindowStyleMaskClosable |
                        ObjC.NSWindowStyleMaskMiniaturizable | ObjC.NSWindowStyleMaskResizable;
            var rect = new CGRect(100, 100, width, height);
            var nsWindow = ObjC.SendIntPtr(ObjC.GetClass("NSWindow"), ObjC.Sel("alloc"));
            _window = ObjC.SendIntPtr(nsWindow, ObjC.Sel("initWithContentRect:styleMask:backing:defer:"),
                rect, style, ObjC.NSBackingStoreBuffered, 0);
            if (_window == IntPtr.Zero) return false;

            ObjC.SendVoid(_window, ObjC.Sel("setReleasedWhenClosed:"), (byte)0);
            ObjC.SendVoid(_window, ObjC.Sel("setAcceptsMouseMovedEvents:"), (byte)1);

            var viewAlloc = ObjC.SendIntPtr(_viewClass, ObjC.Sel("alloc"));
            _view = ObjC.SendIntPtr(viewAlloc, ObjC.Sel("initWithFrame:"), new CGRect(0, 0, width, height));
            if (_view == IntPtr.Zero) return false;

            _delegate = ObjC.SendIntPtr(ObjC.SendIntPtr(_delegateClass, ObjC.Sel("alloc")), ObjC.Sel("init"));
            _colorSpace = ObjC.CGColorSpaceCreateDeviceRGB();

            HostsByView[_view] = this;
            HostsByWindow[_window] = this;

            ObjC.SendVoid(_window, ObjC.Sel("setContentView:"), _view);
            ObjC.SendVoid(_window, ObjC.Sel("setDelegate:"), _delegate);
            ObjC.SendBool(_window, ObjC.Sel("makeFirstResponder:"), _view);
            SetTitle(title);

            // Lay out at the requested size before showing so the first drawRect: has a frame.
            Resize(width, height);
            ObjC.SendVoid(_window, ObjC.Sel("makeKeyAndOrderFront:"), IntPtr.Zero);
            ObjC.SendVoid(_app, ObjC.Sel("activateIgnoringOtherApps:"), (byte)1);
            return true;
        }
        finally
        {
            ObjC.AutoreleasePoolPop(pool);
        }
    }

    public void RunLoop()
    {
        var nsDateClass = ObjC.GetClass("NSDate");
        var selDistantFuture = ObjC.Sel("distantFuture");
        var selDistantPast = ObjC.Sel("distantPast");
        var selDateWithInterval = ObjC.Sel("dateWithTimeIntervalSinceNow:");
        var selNextEvent = ObjC.Sel("nextEventMatchingMask:untilDate:inMode:dequeue:");
        var selSendEvent = ObjC.Sel("sendEvent:");
        var selUpdateWindows = ObjC.Sel("updateWindows");
        var selDisplayIfNeeded = ObjC.Sel("displayIfNeeded");
        var selSetNeedsDisplay = ObjC.Sel("setNeedsDisplay:");
        var defaultMode = ObjC.ToNSString("kCFRunLoopDefaultMode");
        // Retain the mode string for the lifetime of the loop.
        ObjC.SendIntPtr(defaultMode, ObjC.Sel("retain"));

        _running = true;
        try
        {
            while (_running)
            {
                var pool = ObjC.AutoreleasePoolPush();
                try
                {
                    if (_dirty)
                    {
                        _dirty = false;
                        ObjC.SendVoid(_view, selSetNeedsDisplay, (byte)1);
                        ObjC.SendVoid(_view, selDisplayIfNeeded);
                    }

                    IntPtr deadline;
                    if (_timerIntervalMs > 0)
                    {
                        var remainingMs = Math.Max(0, _nextTickMs - _clock.ElapsedMilliseconds);
                        deadline = remainingMs == 0
                            ? ObjC.SendIntPtr(nsDateClass, selDistantPast)
                            : ObjC.SendIntPtr(nsDateClass, selDateWithInterval, remainingMs / 1000.0);
                    }
                    else
                    {
                        deadline = ObjC.SendIntPtr(nsDateClass, selDistantFuture);
                    }

                    var ev = ObjC.SendIntPtr(_app, selNextEvent, ObjC.NSEventMaskAny, deadline, defaultMode, 1);
                    while (_running && ev != IntPtr.Zero)
                    {
                        var forward = HandleEvent(ev);
                        if (forward) ObjC.SendVoid(_app, selSendEvent, ev);
                        if (!_running) break;
                        var past = ObjC.SendIntPtr(nsDateClass, selDistantPast);
                        ev = ObjC.SendIntPtr(_app, selNextEvent, ObjC.NSEventMaskAny, past, defaultMode, 1);
                    }
                    if (!_running) break;

                    ObjC.SendVoid(_app, selUpdateWindows);

                    if (_timerIntervalMs > 0 && _clock.ElapsedMilliseconds >= _nextTickMs)
                    {
                        _nextTickMs = _clock.ElapsedMilliseconds + _timerIntervalMs;
                        window.OnTimer();
                    }
                }
                finally
                {
                    ObjC.AutoreleasePoolPop(pool);
                }
            }
        }
        finally
        {
            ObjC.SendVoid(defaultMode, ObjC.Sel("release"));
        }
    }

    /// <summary>Returns true if the event should also be forwarded to <c>[NSApp sendEvent:]</c>.</summary>
    private bool HandleEvent(IntPtr ev)
    {
        var type = ObjC.SendNUInt(ev, ObjC.Sel("type"));
        switch (type)
        {
            case ObjC.NSEventTypeApplicationDefined:
                window.OnTask();
                return false;

            case ObjC.NSEventTypeLeftMouseDown:
            {
                var (x, y, inBounds) = EventPoint(ev);
                if (inBounds) window.OnMouseDown(x, y);
                return true;
            }

            case ObjC.NSEventTypeLeftMouseUp:
            {
                var (x, y, _) = EventPoint(ev);
                window.OnMouseUp(x, y);
                UpdateCursor(x, y);
                return true;
            }

            case ObjC.NSEventTypeMouseMoved:
            case ObjC.NSEventTypeLeftMouseDragged:
            {
                var (x, y, inBounds) = EventPoint(ev);
                if (inBounds || type == ObjC.NSEventTypeLeftMouseDragged)
                {
                    window.OnMouseMove(x, y);
                    UpdateCursor(x, y);
                }
                return true;
            }

            case ObjC.NSEventTypeScrollWheel:
            {
                var (x, y, inBounds) = EventPoint(ev);
                if (inBounds)
                {
                    var precise = ObjC.SendBool(ev, ObjC.Sel("hasPreciseScrollingDeltas")) != 0;
                    var delta = precise
                        ? (int)Math.Round(ObjC.SendDouble(ev, ObjC.Sel("scrollingDeltaY")) * 4.0)
                        : (int)Math.Round(ObjC.SendDouble(ev, ObjC.Sel("deltaY")) * 120.0);
                    if (delta != 0) window.OnWheel(x, y, delta);
                }
                return true;
            }

            case ObjC.NSEventTypeKeyDown:
                return HandleKey(ev, down: true);

            case ObjC.NSEventTypeKeyUp:
                HandleKey(ev, down: false);
                return false;

            default:
                return true;
        }
    }

    private (int X, int Y, bool InBounds) EventPoint(IntPtr ev)
    {
        var winPt = ObjC.SendPoint(ev, ObjC.Sel("locationInWindow"));
        var viewPt = ObjC.SendPoint(_view, ObjC.Sel("convertPoint:fromView:"), winPt, IntPtr.Zero);
        var x = (int)Math.Round(viewPt.X);
        var y = (int)Math.Round(viewPt.Y);
        var inBounds = x >= 0 && y >= 0 && x < _width && y < _height;
        return (x, y, inBounds);
    }

    private bool HandleKey(IntPtr ev, bool down)
    {
        var flags = ObjC.SendNUInt(ev, ObjC.Sel("modifierFlags"));
        var modifiers = new KeyModifiers(
            Ctrl: (flags & ObjC.NSEventModifierFlagControl) != 0,
            Shift: (flags & ObjC.NSEventModifierFlagShift) != 0,
            Alt: (flags & ObjC.NSEventModifierFlagOption) != 0,
            Meta: (flags & ObjC.NSEventModifierFlagCommand) != 0);

        var keyCode = ObjC.SendUShort(ev, ObjC.Sel("keyCode"));
        var vk = CocoaKeys.ToVirtualKey(keyCode);
        window.OnKey(down, vk, modifiers);

        if (!down) return false;

        // Let Cmd shortcuts (Cmd+Q, Cmd+W, Cmd+M, etc.) pass through to AppKit.
        if (modifiers.Meta) return true;

        if (vk == 0x08) { window.OnChar('\b'); return false; }
        if (vk == 0x0D) { window.OnChar('\r'); return false; }

        if (!modifiers.Ctrl)
        {
            var chars = ObjC.FromNSString(ObjC.SendIntPtr(ev, ObjC.Sel("characters")));
            if (!string.IsNullOrEmpty(chars))
            {
                foreach (var c in chars)
                    if (!char.IsControl(c) && (c < '\uF700' || c > '\uF8FF'))
                        window.OnChar(c);
            }
        }
        // Swallow non-Cmd KeyDown so AppKit does not play the system alert beep.
        return false;
    }

    private static void OnDrawRect(IntPtr self, IntPtr cmd, CGRect dirtyRect)
    {
        if (HostsByView.TryGetValue(self, out var host))
            host.Paint();
    }

    private static void OnWindowWillClose(IntPtr self, IntPtr cmd, IntPtr notification)
    {
        var nsWindow = ObjC.SendIntPtr(notification, ObjC.Sel("object"));
        if (HostsByWindow.TryGetValue(nsWindow, out var host))
            host._running = false;
    }

    private static void OnWindowDidResize(IntPtr self, IntPtr cmd, IntPtr notification)
    {
        var nsWindow = ObjC.SendIntPtr(notification, ObjC.Sel("object"));
        if (!HostsByWindow.TryGetValue(nsWindow, out var host)) return;
        var bounds = ObjC.SendRect(host._view, ObjC.Sel("bounds"));
        var w = Math.Max(1, (int)Math.Round(bounds.Size.Width));
        var h = Math.Max(1, (int)Math.Round(bounds.Size.Height));
        if (w != host._width || h != host._height)
            host.Resize(w, h);
    }

    private void Resize(int width, int height)
    {
        _width = width;
        _height = height;
        window.OnResize(width, height);
        _dirty = true;
    }

    private void Paint()
    {
        var (pixels, width, height) = window.Frame;
        if (pixels == IntPtr.Zero || width <= 0 || height <= 0) return;

        var currentCtx = ObjC.SendIntPtr(ObjC.GetClass("NSGraphicsContext"), ObjC.Sel("currentContext"));
        if (currentCtx == IntPtr.Zero) return;
        var cgContext = ObjC.SendIntPtr(currentCtx, ObjC.Sel("CGContext"));
        if (cgContext == IntPtr.Zero) return;

        var provider = ObjC.CGDataProviderCreateWithData(IntPtr.Zero, pixels, (nuint)(width * height * 4), IntPtr.Zero);
        if (provider == IntPtr.Zero) return;
        try
        {
            var image = ObjC.CGImageCreate(
                (nuint)width, (nuint)height, 8, 32, (nuint)(width * 4),
                _colorSpace, ObjC.kCGBitmapByteOrder32Little | ObjC.kCGImageAlphaPremultipliedFirst,
                provider, IntPtr.Zero, 0, ObjC.kCGRenderingIntentDefault);
            if (image == IntPtr.Zero) return;
            try
            {
                // LiteCocoaView is flipped (top-left origin), so flip the CGContext before
                // CGContextDrawImage (which assumes bottom-left origin) to draw right-side up.
                var bounds = ObjC.SendRect(_view, ObjC.Sel("bounds"));
                ObjC.CGContextSaveGState(cgContext);
                ObjC.CGContextTranslateCTM(cgContext, 0, bounds.Size.Height);
                ObjC.CGContextScaleCTM(cgContext, 1.0, -1.0);
                ObjC.CGContextDrawImage(cgContext, new CGRect(0, 0, bounds.Size.Width, bounds.Size.Height), image);
                ObjC.CGContextRestoreGState(cgContext);
            }
            finally
            {
                ObjC.CGImageRelease(image);
            }
        }
        finally
        {
            ObjC.CGDataProviderRelease(provider);
        }
    }

    private void UpdateCursor(int x, int y)
    {
        var cursor = window.CursorAt(x, y);
        if (cursor == _currentCursor) return;
        _currentCursor = cursor;

        var selector = cursor switch
        {
            CursorType.Pointer => "pointingHandCursor",
            CursorType.Text => "IBeamCursor",
            CursorType.Crosshair => "crosshairCursor",
            CursorType.Move => "openHandCursor",
            CursorType.EResize or CursorType.WResize => "resizeLeftRightCursor",
            CursorType.NResize or CursorType.SResize => "resizeUpDownCursor",
            _ => "arrowCursor",
        };
        var nsCursor = ObjC.SendIntPtr(ObjC.GetClass("NSCursor"), ObjC.Sel(selector));
        if (nsCursor != IntPtr.Zero)
            ObjC.SendVoid(nsCursor, ObjC.Sel("set"));
    }

    public void Invalidate() => _dirty = true;

    public void PostTask()
    {
        if (_app == IntPtr.Zero) return;
        var pool = ObjC.AutoreleasePoolPush();
        try
        {
            var ev = ObjC.SendIntPtr(
                ObjC.GetClass("NSEvent"),
                ObjC.Sel("otherEventWithType:location:modifierFlags:timestamp:windowNumber:context:subtype:data1:data2:"),
                ObjC.NSEventTypeApplicationDefined, new CGPoint(0, 0), 0, 0.0, 0, IntPtr.Zero, 0, 0, 0);
            if (ev != IntPtr.Zero)
                ObjC.SendVoid(_app, ObjC.Sel("postEvent:atStart:"), ev, (byte)0);
        }
        finally
        {
            ObjC.AutoreleasePoolPop(pool);
        }
    }

    public void StartTimer(uint intervalMs)
    {
        _timerIntervalMs = Math.Max(1, intervalMs);
        _nextTickMs = _clock.ElapsedMilliseconds + _timerIntervalMs;
    }

    public void StopTimer() => _timerIntervalMs = 0;

    public void SetTitle(string title)
    {
        if (_window == IntPtr.Zero) return;
        var pool = ObjC.AutoreleasePoolPush();
        try
        {
            var nsTitle = ObjC.ToNSString(title);
            ObjC.SendVoid(_window, ObjC.Sel("setTitle:"), nsTitle);
        }
        finally
        {
            ObjC.AutoreleasePoolPop(pool);
        }
    }

    // AppKit delivers NSLeftMouseDragged and NSLeftMouseUp even when the pointer leaves the window.
    public void CaptureMouse() { }

    public void ReleaseMouse() { }

    public string[] ShowOpenFileDialog(string accept, bool multiple) => PlatformDialogs.ShowOpenDialog(accept, multiple);

    public void Dispose()
    {
        if (_view != IntPtr.Zero)
        {
            HostsByView.TryRemove(_view, out _);
            ObjC.SendVoid(_view, ObjC.Sel("release"));
            _view = IntPtr.Zero;
        }
        if (_window != IntPtr.Zero)
        {
            HostsByWindow.TryRemove(_window, out _);
            ObjC.SendVoid(_window, ObjC.Sel("setDelegate:"), IntPtr.Zero);
            ObjC.SendVoid(_window, ObjC.Sel("close"));
            ObjC.SendVoid(_window, ObjC.Sel("release"));
            _window = IntPtr.Zero;
        }
        if (_delegate != IntPtr.Zero)
        {
            ObjC.SendVoid(_delegate, ObjC.Sel("release"));
            _delegate = IntPtr.Zero;
        }
        if (_colorSpace != IntPtr.Zero)
        {
            ObjC.CGColorSpaceRelease(_colorSpace);
            _colorSpace = IntPtr.Zero;
        }
    }
}
