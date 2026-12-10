using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using Lite.Platform.Cocoa;
using Lite.Utils;

namespace Lite.Platform;

/// <summary>
/// Modal dialogs for script and form controls. Windows uses Win32 dialogs; macOS uses AppKit
/// (<c>NSAlert</c> / <c>NSOpenPanel</c>); Linux shells out to zenity or kdialog when installed
/// (falling back to the console for alerts).
/// </summary>
internal static class PlatformDialogs
{
    /// <summary>window.alert(): blocks until the user dismisses the message.</summary>
    public static void Alert(string message)
    {
        if (OperatingSystem.IsWindows())
        {
            User32.MessageBox(IntPtr.Zero, message, "Alert", 0);
            return;
        }
        if (OperatingSystem.IsMacOS())
        {
            if (CocoaWindowHost.HasActiveWindow)
            {
                ShowMacAlert(message);
                return;
            }
            Console.Error.WriteLine($"[alert] {message}");
            return;
        }

        if (RunDialog("zenity", ["--info", "--title=Alert", "--no-markup", "--text", message], out _) is not null ||
            RunDialog("kdialog", ["--title", "Alert", "--msgbox", message], out _) is not null)
            return;
        Console.Error.WriteLine($"[alert] {message}");
    }

    /// <summary>macOS/Linux Open dialog for &lt;input type=file&gt;; returns absolute paths, or empty if cancelled or unavailable.</summary>
    public static string[] ShowOpenDialog(string accept, bool multiple)
    {
        if (OperatingSystem.IsMacOS())
            return ShowMacOpenDialog(accept, multiple);

        var patterns = AcceptPatterns(accept);

        var zenityArgs = new List<string> { "--file-selection", "--title=Choose File" + (multiple ? "(s)" : "") };
        if (multiple) zenityArgs.AddRange(["--multiple", "--separator=\n"]);
        if (patterns.Length > 0) zenityArgs.Add("--file-filter=Accepted | " + string.Join(' ', patterns));
        if (RunDialog("zenity", zenityArgs, out var output) is { } zenityExit)
            return zenityExit == 0 ? SplitPaths(output) : [];

        var kdialogArgs = new List<string> { "--getopenfilename", Environment.CurrentDirectory };
        if (patterns.Length > 0) kdialogArgs.Add(string.Join(' ', patterns));
        if (multiple) kdialogArgs.AddRange(["--multiple", "--separate-output"]);
        if (RunDialog("kdialog", kdialogArgs, out output) is { } kdialogExit)
            return kdialogExit == 0 ? SplitPaths(output) : [];

        Console.Error.WriteLine("[file picker] Install zenity or kdialog to choose files on Linux.");
        return [];
    }

    [SupportedOSPlatform("macos")]
    private static void ShowMacAlert(string message)
    {
        var pool = ObjC.AutoreleasePoolPush();
        try
        {
            ObjC.EnsureFrameworksLoaded();
            var alert = ObjC.SendIntPtr(ObjC.SendIntPtr(ObjC.GetClass("NSAlert"), ObjC.Sel("alloc")), ObjC.Sel("init"));
            if (alert == IntPtr.Zero) return;
            try
            {
                ObjC.SendVoid(alert, ObjC.Sel("setMessageText:"), ObjC.ToNSString("Alert"));
                ObjC.SendVoid(alert, ObjC.Sel("setInformativeText:"), ObjC.ToNSString(message));
                ObjC.SendNInt(alert, ObjC.Sel("runModal"));
            }
            finally
            {
                ObjC.SendVoid(alert, ObjC.Sel("release"));
            }
        }
        finally
        {
            ObjC.AutoreleasePoolPop(pool);
        }
    }

    [SupportedOSPlatform("macos")]
    private static string[] ShowMacOpenDialog(string accept, bool multiple)
    {
        var pool = ObjC.AutoreleasePoolPush();
        try
        {
            ObjC.EnsureFrameworksLoaded();
            var panel = ObjC.SendIntPtr(ObjC.GetClass("NSOpenPanel"), ObjC.Sel("openPanel"));
            if (panel == IntPtr.Zero) return [];

            ObjC.SendVoid(panel, ObjC.Sel("setCanChooseFiles:"), (byte)1);
            ObjC.SendVoid(panel, ObjC.Sel("setCanChooseDirectories:"), (byte)0);
            ObjC.SendVoid(panel, ObjC.Sel("setAllowsMultipleSelection:"), (byte)(multiple ? 1 : 0));

            var extensions = accept.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(a => a.StartsWith('.') && a.Length > 1)
                .Select(a => a[1..])
                .ToArray();
            if (extensions.Length > 0)
            {
                var nsExts = new IntPtr[extensions.Length];
                for (var i = 0; i < extensions.Length; i++) nsExts[i] = ObjC.ToNSString(extensions[i]);
                var nsArray = ObjC.SendIntPtrArray(ObjC.GetClass("NSArray"), ObjC.Sel("arrayWithObjects:count:"), nsExts, (nuint)nsExts.Length);
                if (nsArray != IntPtr.Zero)
                    ObjC.SendVoid(panel, ObjC.Sel("setAllowedFileTypes:"), nsArray);
            }

            if (ObjC.SendNInt(panel, ObjC.Sel("runModal")) != ObjC.NSModalResponseOK)
                return [];

            var urls = ObjC.SendIntPtr(panel, ObjC.Sel("URLs"));
            if (urls == IntPtr.Zero) return [];
            var count = (int)ObjC.SendNUInt(urls, ObjC.Sel("count"));
            var paths = new List<string>(count);
            var selObjectAtIndex = ObjC.Sel("objectAtIndex:");
            var selPath = ObjC.Sel("path");
            for (var i = 0; i < count; i++)
            {
                var url = ObjC.SendIntPtr(urls, selObjectAtIndex, (nuint)i);
                var path = ObjC.FromNSString(ObjC.SendIntPtr(url, selPath));
                if (!string.IsNullOrEmpty(path)) paths.Add(path);
            }
            return paths.ToArray();
        }
        finally
        {
            ObjC.AutoreleasePoolPop(pool);
        }
    }

    /// <summary>Translates an HTML <c>accept</c> attribute into glob patterns (".png" → "*.png"; MIME types are skipped).</summary>
    private static string[] AcceptPatterns(string accept) =>
        accept.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(a => a.StartsWith('.'))
            .Select(a => "*" + a)
            .ToArray();

    private static string[] SplitPaths(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Runs a dialog tool and waits for it. Returns its exit code, or null if the tool is not installed.</summary>
    private static int? RunDialog(string tool, IEnumerable<string> args, out string output)
    {
        output = "";
        var info = new ProcessStartInfo(tool) { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        try
        {
            using var process = Process.Start(info);
            if (process is null) return null;
            output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return process.ExitCode;
        }
        catch (Win32Exception)
        {
            return null; // not on PATH
        }
    }
}
