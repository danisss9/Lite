namespace Lite.Platform.Cocoa;

/// <summary>Maps macOS Carbon/AppKit virtual key codes (<c>NSEvent.keyCode</c>, <c>kVK_*</c>)
/// to the Win32 virtual-key codes BrowserWindow's key tables use.</summary>
internal static class CocoaKeys
{
    public static int ToVirtualKey(ushort keyCode) => keyCode switch
    {
        // ANSI letters
        0x00 => 'A',
        0x0B => 'B',
        0x08 => 'C',
        0x02 => 'D',
        0x0E => 'E',
        0x03 => 'F',
        0x05 => 'G',
        0x04 => 'H',
        0x22 => 'I',
        0x26 => 'J',
        0x28 => 'K',
        0x25 => 'L',
        0x2E => 'M',
        0x2D => 'N',
        0x1F => 'O',
        0x23 => 'P',
        0x0C => 'Q',
        0x0F => 'R',
        0x01 => 'S',
        0x11 => 'T',
        0x20 => 'U',
        0x09 => 'V',
        0x0D => 'W',
        0x07 => 'X',
        0x10 => 'Y',
        0x06 => 'Z',

        // ANSI top-row digits
        0x1D => '0',
        0x12 => '1',
        0x13 => '2',
        0x14 => '3',
        0x15 => '4',
        0x17 => '5',
        0x16 => '6',
        0x1A => '7',
        0x1C => '8',
        0x19 => '9',

        // Editing / whitespace / control
        0x33 => 0x08, // BackSpace (kVK_Delete)
        0x30 => 0x09, // Tab
        0x24 or 0x4C => 0x0D, // Return, KeypadEnter
        0x35 => 0x1B, // Escape
        0x31 => 0x20, // Space
        0x75 => 0x2E, // ForwardDelete

        // Navigation
        0x74 => 0x21, // PageUp
        0x79 => 0x22, // PageDown
        0x77 => 0x23, // End
        0x73 => 0x24, // Home
        0x7B => 0x25, // LeftArrow
        0x7E => 0x26, // UpArrow
        0x7C => 0x27, // RightArrow
        0x7D => 0x28, // DownArrow

        // Modifiers
        0x38 or 0x3C => 0x10, // Shift, RightShift
        0x3B or 0x3E => 0x11, // Control, RightControl
        0x3A or 0x3D => 0x12, // Option, RightOption
        0x39 => 0x14,         // CapsLock
        0x37 => 0x5B,         // Command (LWin/Meta)
        0x36 => 0x5C,         // RightCommand (RWin/Meta)

        // Keypad
        0x52 => 0x60, // Keypad 0
        0x53 => 0x61, // Keypad 1
        0x54 => 0x62, // Keypad 2
        0x55 => 0x63, // Keypad 3
        0x56 => 0x64, // Keypad 4
        0x57 => 0x65, // Keypad 5
        0x58 => 0x66, // Keypad 6
        0x59 => 0x67, // Keypad 7
        0x5B => 0x68, // Keypad 8
        0x5C => 0x69, // Keypad 9
        0x43 => 0x6A, // Keypad Multiply
        0x45 => 0x6B, // Keypad Plus
        0x4E => 0x6D, // Keypad Minus
        0x41 => 0x6E, // Keypad Decimal
        0x4B => 0x6F, // Keypad Divide

        // Function keys
        0x7A => 0x70, // F1
        0x78 => 0x71, // F2
        0x63 => 0x72, // F3
        0x76 => 0x73, // F4
        0x60 => 0x74, // F5
        0x61 => 0x75, // F6
        0x62 => 0x76, // F7
        0x64 => 0x77, // F8
        0x65 => 0x78, // F9
        0x6D => 0x79, // F10
        0x67 => 0x7A, // F11
        0x6F => 0x7B, // F12

        // ANSI OEM punctuation
        0x29 => 0xBA, // Semicolon
        0x18 => 0xBB, // Equal
        0x2B => 0xBC, // Comma
        0x1B => 0xBD, // Minus
        0x2F => 0xBE, // Period
        0x2C => 0xBF, // Slash
        0x32 => 0xC0, // Grave
        0x21 => 0xDB, // LeftBracket
        0x2A => 0xDC, // Backslash
        0x1E => 0xDD, // RightBracket
        0x27 => 0xDE, // Quote

        _ => 0,
    };
}
