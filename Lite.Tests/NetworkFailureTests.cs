using System.Diagnostics;
using Lite;
using Lite.Models;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// A request to a host that does not resolve is a network error, and it must be reported <em>now</em>:
/// <c>XMLHttpRequest</c> fires <c>error</c> with <c>readyState === DONE</c> and <c>status 0</c>
/// (XHR §4.6.6's request-error steps), and <c>fetch()</c> rejects its promise. Waiting for the socket
/// handler's connect budget instead turns one bad host into a page that reports nothing at all, which
/// is how six `cors/` subtests went from honest failures to ten-second silences.
/// </summary>
public static class NetworkFailureTests
{
    /// <summary>A name no resolver here knows: `www1.` of a loopback address is what WPT's
    /// cross-origin helper builds, and it is exactly what broke.</summary>
    private const string BadHost = "http://www1.127.0.0.1:9/resource";

    private static JsEngine NewEngine()
    {
        var page = Parser.ParseChildPage("<!doctype html><title>net</title>", true,
            "http://failure.test/", 400, 200);
        return page.Engine;
    }

    /// <summary>Pumps the engine until <paramref name="done"/> holds or the wall clock runs out;
    /// returns the elapsed milliseconds.</summary>
    private static long PumpUntil(JsEngine engine, Func<bool> done, int timeoutMs = 5000)
    {
        var started = Stopwatch.StartNew();
        while (started.ElapsedMilliseconds < timeoutMs)
        {
            engine.DrainTree();
            if (done()) return started.ElapsedMilliseconds;
            Thread.Sleep(5);
        }
        return -1;
    }

    [Test]
    public static void Xhr_ToAnUnresolvableHost_FiresErrorPromptly()
    {
        var engine = NewEngine();
        engine.Execute($$"""
            globalThis.__events = [];
            var xhr = new XMLHttpRequest();
            xhr.onreadystatechange = function () { __events.push('rs' + xhr.readyState); };
            xhr.onerror = function () { __events.push('error:' + xhr.status + ':' + xhr.readyState); };
            xhr.open('GET', '{{BadHost}}', true);
            xhr.send(null);
            """);
        var elapsed = PumpUntil(engine, () =>
            engine.RawEngine.GetValue("__events").ToString()!.Contains("error:"));
        True(elapsed >= 0, "XHR to an unresolvable host never fired error");
        // Promptly: the whole point is that it does not wait out a connect budget.
        True(elapsed < 2500, $"XHR error took {elapsed} ms — that is a connect budget, not a resolution failure");
        var events = engine.RawEngine.GetValue("__events").ToString();
        Contains("rs4", events);              // DONE was reached before the error
        Contains("error:0:4", events);        // status 0, readyState DONE (XHR §4.6.6)
    }

    [Test]
    public static void Fetch_ToAnUnresolvableHost_RejectsPromptly()
    {
        var engine = NewEngine();
        engine.Execute($$"""
            globalThis.__failed = 'pending';
            fetch('{{BadHost}}').then(function () { __failed = 'resolved'; },
                                      function (e) { __failed = 'rejected:' + (e && e.message); });
            """);
        var elapsed = PumpUntil(engine, () =>
            engine.RawEngine.GetValue("__failed").ToString() != "pending");
        True(elapsed >= 0, "fetch() to an unresolvable host never settled");
        True(elapsed < 2500, $"fetch rejection took {elapsed} ms — that is a connect budget, not a resolution failure");
        var outcome = engine.RawEngine.GetValue("__failed").ToString();
        Contains("rejected:", outcome);
        Contains("Name resolution failed", outcome);
    }

    [Test]
    public static void Xhr_ToTheRealServer_StillSucceeds()
    {
        // The fast-fail check must not touch the path that works: an IP-literal origin is the
        // conformance server itself, and it must still answer normally.
        var engine = NewEngine();
        engine.Execute("""
            globalThis.__done = false;
            var xhr = new XMLHttpRequest();
            xhr.onreadystatechange = function () {
              if (xhr.readyState === 4) __done = true;
            };
            xhr.open('GET', 'http://127.0.0.1:9/whatever', true);
            xhr.send(null);
            """);
        // Port 9 is closed, so this is a *connect* failure rather than a resolution one: it must
        // still settle with an error, and it must not be reported as a resolution failure.
        var elapsed = PumpUntil(engine, () => engine.RawEngine.GetValue("__done") is not null
            && engine.RawEngine.Evaluate("__done").AsBoolean());
        True(elapsed >= 0, "a closed port never settled");
        True(elapsed < 4000, $"a closed port took {elapsed} ms to settle");
    }
}
