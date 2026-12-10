using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Lite.Platform.Cocoa;

[StructLayout(LayoutKind.Sequential)]
internal struct CGPoint
{
    public double X;
    public double Y;
    public CGPoint(double x, double y) { X = x; Y = y; }
}

[StructLayout(LayoutKind.Sequential)]
internal struct CGSize
{
    public double Width;
    public double Height;
    public CGSize(double width, double height) { Width = width; Height = height; }
}

[StructLayout(LayoutKind.Sequential)]
internal struct CGRect
{
    public CGPoint Origin;
    public CGSize Size;
    public CGRect(double x, double y, double width, double height)
    {
        Origin = new CGPoint(x, y);
        Size = new CGSize(width, height);
    }
}

/// <summary>
/// Minimal Objective-C runtime, AppKit, and CoreGraphics P/Invoke bindings for macOS.
/// Handles the x64 vs arm64 ABI difference for large struct returns (<see cref="CGRect"/>).
/// </summary>
[SupportedOSPlatform("macos")]
internal static class ObjC
{
    private const string LibObjC = "/usr/lib/libobjc.A.dylib";
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    // NSWindowStyleMask
    internal const nuint NSWindowStyleMaskTitled = 1 << 0;
    internal const nuint NSWindowStyleMaskClosable = 1 << 1;
    internal const nuint NSWindowStyleMaskMiniaturizable = 1 << 2;
    internal const nuint NSWindowStyleMaskResizable = 1 << 3;

    // NSBackingStoreType
    internal const nuint NSBackingStoreBuffered = 2;

    // NSApplicationActivationPolicy
    internal const nint NSApplicationActivationPolicyRegular = 0;

    // NSEventType
    internal const nuint NSEventTypeLeftMouseDown = 1;
    internal const nuint NSEventTypeLeftMouseUp = 2;
    internal const nuint NSEventTypeMouseMoved = 5;
    internal const nuint NSEventTypeLeftMouseDragged = 6;
    internal const nuint NSEventTypeKeyDown = 10;
    internal const nuint NSEventTypeKeyUp = 11;
    internal const nuint NSEventTypeFlagsChanged = 12;
    internal const nuint NSEventTypeApplicationDefined = 15;
    internal const nuint NSEventTypeScrollWheel = 22;

    internal static readonly nuint NSEventMaskAny = unchecked((nuint)ulong.MaxValue);

    // NSEventModifierFlags
    internal const nuint NSEventModifierFlagShift = 1 << 17;
    internal const nuint NSEventModifierFlagControl = 1 << 18;
    internal const nuint NSEventModifierFlagOption = 1 << 19;
    internal const nuint NSEventModifierFlagCommand = 1 << 20;

    // NSModalResponse
    internal const nint NSModalResponseOK = 1;

    // CGBitmapInfo for Skia BGRA8888 premultiplied on little-endian
    internal const uint kCGImageAlphaPremultipliedFirst = 2;
    internal const uint kCGBitmapByteOrder32Little = 2 << 12;
    internal const int kCGRenderingIntentDefault = 0;

    static ObjC()
    {
        // Load macOS frameworks so Objective-C classes (NSApplication, NSWindow, NSAlert, etc.)
        // are registered before objc_getClass is called.
        NativeLibrary.Load("/System/Library/Frameworks/Foundation.framework/Foundation");
        NativeLibrary.Load("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics");
        NativeLibrary.Load("/System/Library/Frameworks/AppKit.framework/AppKit");
    }

    internal static void EnsureFrameworksLoaded() { }

    // ---- Objective-C runtime ---------------------------------------------------------------

    [DllImport(LibObjC, EntryPoint = "objc_getClass")]
    internal static extern IntPtr GetClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(LibObjC, EntryPoint = "sel_registerName")]
    internal static extern IntPtr Sel([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(LibObjC, EntryPoint = "objc_allocateClassPair")]
    internal static extern IntPtr AllocateClassPair(IntPtr superClass, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, nuint extraBytes);

    [DllImport(LibObjC, EntryPoint = "objc_registerClassPair")]
    internal static extern void RegisterClassPair(IntPtr cls);

    [DllImport(LibObjC, EntryPoint = "class_addMethod")]
    internal static extern byte AddMethod(IntPtr cls, IntPtr name, IntPtr imp, [MarshalAs(UnmanagedType.LPUTF8Str)] string types);

    [DllImport(LibObjC, EntryPoint = "objc_autoreleasePoolPush")]
    internal static extern IntPtr AutoreleasePoolPush();

    [DllImport(LibObjC, EntryPoint = "objc_autoreleasePoolPop")]
    internal static extern void AutoreleasePoolPop(IntPtr pool);

    // ---- objc_msgSend overloads ------------------------------------------------------------

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern IntPtr SendIntPtr(IntPtr receiver, IntPtr selector);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern IntPtr SendIntPtr(IntPtr receiver, IntPtr selector, IntPtr arg1);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern IntPtr SendIntPtr(IntPtr receiver, IntPtr selector, nuint arg1);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern IntPtr SendIntPtr(IntPtr receiver, IntPtr selector, double arg1);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern IntPtr SendIntPtr(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.LPUTF8Str)] string arg1);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern IntPtr SendIntPtr(IntPtr receiver, IntPtr selector, CGRect rect);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern IntPtr SendIntPtr(IntPtr receiver, IntPtr selector, CGRect contentRect, nuint styleMask, nuint backing, byte defer);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern IntPtr SendIntPtr(IntPtr receiver, IntPtr selector, nuint mask, IntPtr expiration, IntPtr mode, byte dequeue);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern IntPtr SendIntPtr(
        IntPtr receiver, IntPtr selector,
        nuint type, CGPoint location, nuint modifierFlags, double timestamp,
        nint windowNumber, IntPtr context, short subtype, nint data1, nint data2);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern IntPtr SendIntPtrArray(IntPtr receiver, IntPtr selector, IntPtr[] objects, nuint count);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern void SendVoid(IntPtr receiver, IntPtr selector);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern void SendVoid(IntPtr receiver, IntPtr selector, IntPtr arg1);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern void SendVoid(IntPtr receiver, IntPtr selector, byte arg1);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern void SendVoid(IntPtr receiver, IntPtr selector, IntPtr arg1, byte arg2);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern byte SendBool(IntPtr receiver, IntPtr selector);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern byte SendBool(IntPtr receiver, IntPtr selector, IntPtr arg1);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern nint SendNInt(IntPtr receiver, IntPtr selector);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern nuint SendNUInt(IntPtr receiver, IntPtr selector);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern ushort SendUShort(IntPtr receiver, IntPtr selector);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern double SendDouble(IntPtr receiver, IntPtr selector);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern CGPoint SendPoint(IntPtr receiver, IntPtr selector);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    internal static extern CGPoint SendPoint(IntPtr receiver, IntPtr selector, CGPoint point, IntPtr fromView);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend")]
    private static extern CGRect SendRectArm64(IntPtr receiver, IntPtr selector);

    [DllImport(LibObjC, EntryPoint = "objc_msgSend_stret")]
    private static extern void SendRectX64(out CGRect result, IntPtr receiver, IntPtr selector);

    /// <summary>Sends a message returning a 32-byte <see cref="CGRect"/>, using <c>objc_msgSend_stret</c> on x64 and <c>objc_msgSend</c> on arm64.</summary>
    internal static CGRect SendRect(IntPtr receiver, IntPtr selector)
    {
        if (RuntimeInformation.ProcessArchitecture == Architecture.X64)
        {
            SendRectX64(out var rect, receiver, selector);
            return rect;
        }
        return SendRectArm64(receiver, selector);
    }

    // ---- NSString helpers ------------------------------------------------------------------

    internal static IntPtr ToNSString(string text)
    {
        var cls = GetClass("NSString");
        return SendIntPtr(cls, Sel("stringWithUTF8String:"), text);
    }

    internal static string? FromNSString(IntPtr nsString)
    {
        if (nsString == IntPtr.Zero) return null;
        var utf8 = SendIntPtr(nsString, Sel("UTF8String"));
        return utf8 == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(utf8);
    }

    // ---- CoreGraphics ----------------------------------------------------------------------

    [DllImport(CoreGraphics)]
    internal static extern IntPtr CGColorSpaceCreateDeviceRGB();

    [DllImport(CoreGraphics)]
    internal static extern void CGColorSpaceRelease(IntPtr space);

    [DllImport(CoreGraphics)]
    internal static extern IntPtr CGDataProviderCreateWithData(IntPtr info, IntPtr data, nuint size, IntPtr releaseData);

    [DllImport(CoreGraphics)]
    internal static extern void CGDataProviderRelease(IntPtr provider);

    [DllImport(CoreGraphics)]
    internal static extern IntPtr CGImageCreate(
        nuint width, nuint height, nuint bitsPerComponent, nuint bitsPerPixel, nuint bytesPerRow,
        IntPtr space, uint bitmapInfo, IntPtr provider, IntPtr decode, byte shouldInterpolate, int intent);

    [DllImport(CoreGraphics)]
    internal static extern void CGImageRelease(IntPtr image);

    [DllImport(CoreGraphics)]
    internal static extern void CGContextSaveGState(IntPtr context);

    [DllImport(CoreGraphics)]
    internal static extern void CGContextRestoreGState(IntPtr context);

    [DllImport(CoreGraphics)]
    internal static extern void CGContextTranslateCTM(IntPtr context, double tx, double ty);

    [DllImport(CoreGraphics)]
    internal static extern void CGContextScaleCTM(IntPtr context, double sx, double sy);

    [DllImport(CoreGraphics)]
    internal static extern void CGContextDrawImage(IntPtr context, CGRect rect, IntPtr image);
}
