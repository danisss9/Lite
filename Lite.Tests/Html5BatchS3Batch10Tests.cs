using Lite;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Pins the S6-P7 shim-side extraction of rulings-batch-s3-10.md: when fetch()
/// receives a Request object, the shim merges the Request's mode/credentials/method into
/// the options passed to __nativeFetch (init options win per Fetch §4.3; the Request fills
/// the gaps). Native mode support (S6 batch 6) is on main since Window 3.5.
///
/// Both ways: the mock-capture pins override __nativeFetch and record the options object
/// the shim passes — pre-batch-10 the shim passed the caller's options through unchanged,
/// so Request-carried mode/credentials/method never reached the native side (captures read
/// 'undefined|undefined|undefined' for Request inputs); post-batch-10 they read the merged
/// values. The plain-options pin (S6-P7 item 2) and the default-Request preservation pin
/// pass in both eras where noted.</summary>
public static class Html5BatchS3Batch10Tests
{
    private static JsEngine NewEngine() =>
        Parser.ParseChildPage("<!doctype html><body></body></html>", true, "http://test/", 800, 600).Engine!;

    private static long PumpUntil(JsEngine engine, Func<bool> done, int timeoutMs = 5000)
    {
        var started = System.Diagnostics.Stopwatch.StartNew();
        while (started.ElapsedMilliseconds < timeoutMs)
        {
            engine.DrainTree();
            if (done()) return started.ElapsedMilliseconds;
            System.Threading.Thread.Sleep(5);
        }
        return -1;
    }

    // Mock __nativeFetch that records the options object the shim passes
    // (mode|credentials|method) and settles the fetch successfully.
    private const string CaptureMock = """
        Object.defineProperty(globalThis, '__nativeFetch', {
          value: function (url, opts, cb) {
            globalThis.__captured = [
              String(opts && opts.mode),
              String(opts && opts.credentials),
              String(opts && opts.method)
            ].join('|');
            cb({ ok: true, status: 200, statusText: 'OK', body: 'hi', error: null, contentType: 'text/plain' });
          },
          configurable: true, writable: true
        });
        """;

    private static string RunCapture(JsEngine engine, string script)
    {
        engine.Execute(CaptureMock + script);
        var elapsed = PumpUntil(engine, () =>
            engine.RawEngine.GetValue("__captured")?.ToString() is { } c && c.Length > 0);
        True(elapsed >= 0, "fetch never reached __nativeFetch");
        return engine.RawEngine.GetValue("__captured").ToString() ?? "";
    }

    [Test]
    public static void Fetch_RequestModeExtractedIntoOptions()
    {
        // S6-P7 core: fetch(new Request(url, {mode:'no-cors'})) must pass the Request's
        // mode (and its default credentials/method) to the native side.
        var engine = NewEngine();
        var captured = RunCapture(engine, """
            globalThis.__captured = '';
            fetch(new Request('http://example.test/x', { mode: 'no-cors' }))
              .then(function () {}, function () {});
            """);
        Equal("no-cors|same-origin|GET", captured);
    }

    [Test]
    public static void Fetch_InitOptionsOverrideRequest()
    {
        // Fetch §4.3: fetch(request, init) — init wins; the Request fills only the gaps
        // (method comes from the Request here because the init did not set it).
        var engine = NewEngine();
        var captured = RunCapture(engine, """
            globalThis.__captured = '';
            fetch(new Request('http://example.test/x', { mode: 'no-cors' }),
                  { mode: 'cors', credentials: 'include' })
              .then(function () {}, function () {});
            """);
        Equal("cors|include|GET", captured);
    }

    [Test]
    public static void Fetch_PlainOptionsPassThrough()
    {
        // S6-P7 item 2: fetch(url, {mode:...}) — the shim passes the caller's options
        // through unchanged (no Request involved, nothing to merge). Passes in both eras.
        var engine = NewEngine();
        var captured = RunCapture(engine, """
            globalThis.__captured = '';
            fetch('http://example.test/x', { mode: 'no-cors', credentials: 'omit' })
              .then(function () {}, function () {});
            """);
        Equal("no-cors|omit|undefined", captured);
    }

    [Test]
    public static void Fetch_DefaultRequestUnchanged()
    {
        // Preservation through the new merge code path: a default Request merges the
        // native defaults (cors/same-origin/GET), so a data: Request still succeeds
        // exactly as before the batch (real native path, no mock).
        var engine = NewEngine();
        engine.Execute("""
            globalThis.__result = 'pending';
            fetch(new Request('data:text/plain,hi')).then(function (r) { return r.text(); }).then(function (t) {
              globalThis.__result = 'ok:' + t;
            }, function (e) {
              globalThis.__result = 'reject:' + (e && e.name ? e.name : String(e));
            });
            """);
        var elapsed = PumpUntil(engine, () =>
            engine.RawEngine.GetValue("__result")?.ToString() is { } r && r != "pending");
        True(elapsed >= 0, "fetch never settled");
        Equal("ok:hi", engine.RawEngine.GetValue("__result").ToString() ?? "");
    }
}

// ---- End-to-end S6-P7 verification against the REAL native side (on main since Window 3.5) ----
// A loopback TcpListener plays the HTTP server; cross-origin is expressed as
// localhost:PORT vs 127.0.0.1:PORT (different authority, same server). This exercises
// the whole chain: shim options merge -> JsValue marshaling -> native mode read ->
// Fetch §6.1 opaque response. Unit tests have no WPT server, so this substitutes.

public static class Html5BatchS3Batch10EndToEndTests
{
    private static JsEngine NewEngineAt(string baseUrl) =>
        Parser.ParseChildPage("<!doctype html><body></body></html>", true, baseUrl, 800, 600).Engine!;

    private static long PumpUntil(JsEngine engine, Func<bool> done, int timeoutMs = 8000)
    {
        var started = System.Diagnostics.Stopwatch.StartNew();
        while (started.ElapsedMilliseconds < timeoutMs)
        {
            engine.DrainTree();
            if (done()) return started.ElapsedMilliseconds;
            System.Threading.Thread.Sleep(5);
        }
        return -1;
    }

    /// <summary>Serves one HTTP request with a 200 response carrying the given extra
    /// headers, then stops. Returns the port.</summary>
    private static int StartServer(string extraHeaders, System.Threading.CancellationTokenSource cts)
    {
        var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                while (!cts.IsCancellationRequested)
                {
                    using var client = listener.AcceptTcpClient();
                    var stream = client.GetStream();
                    var buf = new byte[4096];
                    var read = stream.Read(buf, 0, buf.Length); // request headers (GET, no body)
                    if (read <= 0) continue;
                    var head = "HTTP/1.1 200 OK\r\nContent-Length: 5\r\nContent-Type: text/plain\r\n" +
                               extraHeaders + "Connection: close\r\n\r\nhello";
                    var bytes = System.Text.Encoding.ASCII.GetBytes(head);
                    stream.Write(bytes, 0, bytes.Length);
                }
            }
            catch { /* listener stopped */ }
            finally { listener.Stop(); }
        });
        return port;
    }

    private static string RunFetch(JsEngine engine, string script)
    {
        engine.Execute(script);
        var elapsed = PumpUntil(engine, () =>
            engine.RawEngine.GetValue("__result")?.ToString() is { } r && r != "pending");
        True(elapsed >= 0, "fetch never settled");
        return engine.RawEngine.GetValue("__result").ToString() ?? "";
    }

    [Test]
    public static void Fetch_NoCorsCrossOrigin_ReturnsOpaqueResponse()
    {
        // S6-P7 acceptance, end-to-end: cross-origin + mode no-cors -> opaque response
        // (status 0, type "opaque", empty body) per Fetch §6.1.
        using var cts = new System.Threading.CancellationTokenSource();
        var port = StartServer("", cts);
        var engine = NewEngineAt("http://127.0.0.1:1/");
        var result = RunFetch(engine, $$"""
            globalThis.__result = 'pending';
            fetch('http://127.0.0.1:{{port}}/x', { mode: 'no-cors' }).then(function (r) {
              return r.text().then(function (t) {
                globalThis.__result = r.status + '|' + r.type + '|' + t + '|' + r.bodyUsed;
              });
            }, function (e) { globalThis.__result = 'reject:' + (e && e.name ? e.name : String(e)); });
            """);
        cts.Cancel();
        Equal("0|opaque||true", result);
    }

    [Test]
    public static void Fetch_SameOrigin_KeepsBasicResponse()
    {
        // Control: same authority as the document -> normal 200 basic response with body.
        using var cts = new System.Threading.CancellationTokenSource();
        var port = StartServer("", cts);
        var engine = NewEngineAt($"http://127.0.0.1:{port}/");
        var result = RunFetch(engine, $$"""
            globalThis.__result = 'pending';
            fetch('http://127.0.0.1:{{port}}/x').then(function (r) {
              return r.text().then(function (t) {
                globalThis.__result = r.status + '|' + r.type + '|' + t;
              });
            }, function (e) { globalThis.__result = 'reject:' + (e && e.name ? e.name : String(e)); });
            """);
        cts.Cancel();
        Equal("200|basic|hello", result);
    }

    [Test]
    public static void Fetch_RequestModeNoCors_EndToEnd()
    {
        // S6-P7 core path end-to-end: the Request's mode travels shim -> native and
        // produces the opaque response (this is the call that lost mode pre-batch-10).
        using var cts = new System.Threading.CancellationTokenSource();
        var port = StartServer("", cts);
        var engine = NewEngineAt("http://127.0.0.1:1/");
        var result = RunFetch(engine, $$"""
            globalThis.__result = 'pending';
            var req = new Request('http://127.0.0.1:{{port}}/x', { mode: 'no-cors' });
            fetch(req).then(function (r) {
              globalThis.__result = r.status + '|' + r.type;
            }, function (e) { globalThis.__result = 'reject:' + (e && e.name ? e.name : String(e)); });
            """);
        cts.Cancel();
        Equal("0|opaque", result);
    }
}
