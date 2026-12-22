using Lite;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>PR-S2-2a pin (rulings-batch-14): HTML 5.0 REC §11.3.1 obsolete no-op window
/// methods — window.captureEvents()/releaseEvents() exist, return undefined, and ignore
/// the event argument. The document-level twins are S2's custody.</summary>
public static class WindowObsoleteApiTests
{
    [Test]
    public static void Window_CaptureEventsReleaseEventsAreNoOpsReturningUndefined()
    {
        var engine = Parser.ParseChildPage("<!doctype html><body></body></html>",
            isSrcdoc: true, "http://test/a.html", 800, 600).Engine!;
        engine.RawEngine.Execute("""
            globalThis.r = [
              String(window.captureEvents() === undefined),
              String(window.releaseEvents() === undefined),
              String(window.captureEvents({ type: 'x' }) === undefined),
              String(typeof window.captureEvents),
              String(typeof window.releaseEvents),
            ].join('|');
            """);
        Equal("true|true|true|function|function", engine.RawEngine.Evaluate("r").ToString());
    }
}
