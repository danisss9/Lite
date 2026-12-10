using Lite.Platform.Cocoa;
using Lite.QuickJs;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

public static class CocoaKeysTests
{
    [Test]
    public static void CocoaKeys_MapsLettersDigitsAndEditing()
    {
        Equal((int)'A', CocoaKeys.ToVirtualKey(0x00));
        Equal((int)'Z', CocoaKeys.ToVirtualKey(0x06));
        Equal((int)'0', CocoaKeys.ToVirtualKey(0x1D));
        Equal((int)'9', CocoaKeys.ToVirtualKey(0x19));
        Equal(0x08, CocoaKeys.ToVirtualKey(0x33)); // BackSpace
        Equal(0x09, CocoaKeys.ToVirtualKey(0x30)); // Tab
        Equal(0x0D, CocoaKeys.ToVirtualKey(0x24)); // Return
        Equal(0x0D, CocoaKeys.ToVirtualKey(0x4C)); // KeypadEnter
        Equal(0x1B, CocoaKeys.ToVirtualKey(0x35)); // Escape
        Equal(0x20, CocoaKeys.ToVirtualKey(0x31)); // Space
        Equal(0x2E, CocoaKeys.ToVirtualKey(0x75)); // ForwardDelete
    }

    [Test]
    public static void CocoaKeys_MapsNavigationFunctionAndModifiers()
    {
        Equal(0x21, CocoaKeys.ToVirtualKey(0x74)); // PageUp
        Equal(0x22, CocoaKeys.ToVirtualKey(0x79)); // PageDown
        Equal(0x23, CocoaKeys.ToVirtualKey(0x77)); // End
        Equal(0x24, CocoaKeys.ToVirtualKey(0x73)); // Home
        Equal(0x25, CocoaKeys.ToVirtualKey(0x7B)); // Left
        Equal(0x26, CocoaKeys.ToVirtualKey(0x7E)); // Up
        Equal(0x27, CocoaKeys.ToVirtualKey(0x7C)); // Right
        Equal(0x28, CocoaKeys.ToVirtualKey(0x7D)); // Down

        Equal(0x70, CocoaKeys.ToVirtualKey(0x7A)); // F1
        Equal(0x7B, CocoaKeys.ToVirtualKey(0x6F)); // F12

        Equal(0x10, CocoaKeys.ToVirtualKey(0x38)); // Shift
        Equal(0x11, CocoaKeys.ToVirtualKey(0x3B)); // Control
        Equal(0x12, CocoaKeys.ToVirtualKey(0x3A)); // Option
        Equal(0x5B, CocoaKeys.ToVirtualKey(0x37)); // Command
        Equal(0, CocoaKeys.ToVirtualKey(0xFF));    // Unknown
    }

    [Test]
    public static void QuickJsNativeAsset_MatchesCurrentPlatform()
    {
        if (OperatingSystem.IsWindows())
        {
            True(QuickJsNativeAsset.RuntimeIdentifier.StartsWith("win-", StringComparison.Ordinal));
            Equal("litequickjs.dll", QuickJsNativeAsset.FileName);
        }
        else if (OperatingSystem.IsMacOS())
        {
            True(QuickJsNativeAsset.RuntimeIdentifier.StartsWith("osx-", StringComparison.Ordinal));
            Equal("liblitequickjs.dylib", QuickJsNativeAsset.FileName);
        }
        else if (OperatingSystem.IsLinux())
        {
            True(QuickJsNativeAsset.RuntimeIdentifier.StartsWith("linux-", StringComparison.Ordinal));
            Equal("liblitequickjs.so", QuickJsNativeAsset.FileName);
        }
    }
}
