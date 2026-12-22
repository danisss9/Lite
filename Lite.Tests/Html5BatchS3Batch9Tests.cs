using Lite;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Pins the S6-P6 fetch-shim consumption of rulings-batch-s3-9.md: the resolved
/// response now surfaces type/redirected/fragment-stripped url, a real Headers object,
/// bodyUsed tracking with second-read rejection, clone() (throws on disturbed body),
/// arrayBuffer() and blob() — consumed DEFENSIVELY so the shim works both before and
/// after S6's batch-5 native half merges (Window 3).
///
/// Both ways: the enriched-field pins override __nativeFetch with a mock carrying the
/// post-merge fields — pre-batch-9 the old shim ignored them (type/redirected undefined,
/// url unstripped, plain headers shape, no arrayBuffer/blob/clone/bodyUsed) and these
/// pins fail; post-batch-9 they pass. The degradation pin runs the REAL native path on
/// current main (fields absent) and asserts the defensive defaults. The error-path pin
/// preserves the Fetch §4.5 TypeError rejection.</summary>
public static class Html5BatchS3Batch9Tests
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

    private static string RunFetch(JsEngine engine, string script)
    {
        engine.Execute(script);
        var elapsed = PumpUntil(engine, () =>
            engine.RawEngine.GetValue("__result")?.ToString() is { } r && r != "pending");
        True(elapsed >= 0, "fetch never settled");
        return engine.RawEngine.GetValue("__result").ToString() ?? "";
    }

    // A mock __nativeFetch carrying the post-merge (S6 batch-5) FetchResult fields —
    // simulates the post-Window-3 native behavior on current main.
    private const string EnrichedMock = """
        Object.defineProperty(globalThis, '__nativeFetch', {
          value: function (url, opts, cb) {
            cb({ ok: true, status: 200, statusText: 'OK', body: 'hi', error: null,
                 contentType: 'text/plain', responseType: 'cors',
                 responseUrl: 'http://example.test/final#frag', redirected: true,
                 headers: [['content-type', 'text/plain'], ['x-a', 'b']] });
          },
          configurable: true, writable: true
        });
        """;

    [Test]
    public static void Fetch_ShimConsumesEnrichedFields()
    {
        var engine = NewEngine();
        var result = RunFetch(engine, EnrichedMock + """
            globalThis.__result = 'pending';
            fetch('http://example.test/start').then(function (resp) {
              globalThis.__result = [
                resp.type,
                String(resp.redirected),
                resp.url,
                resp.headers.get('x-a'),
                resp.headers.get('Content-Type'),
                String(resp.headers instanceof Headers),
                String(resp.bodyUsed)
              ].join('|');
            }, function (e) { globalThis.__result = 'reject:' + e.name; });
            """);
        Equal("cors|true|http://example.test/final|b|text/plain|true|false", result);
    }

    [Test]
    public static void Fetch_ShimBodyUsedTrackingAndClone()
    {
        var engine = NewEngine();
        var result = RunFetch(engine, EnrichedMock + """
            globalThis.__result = 'pending';
            fetch('http://example.test/start').then(function (resp) {
              var out = [];
              var cloneBefore = resp.clone();
              out.push('cloneBefore=' + (cloneBefore !== resp && cloneBefore.bodyUsed === false));
              resp.text().then(function (t) {
                out.push('text=' + t);
                out.push('used=' + resp.bodyUsed);
                resp.text().then(function () {
                  out.push('second=resolved'); done();
                }, function (e) {
                  out.push('second=reject:' + (e.constructor === TypeError ? 'TypeError' : e.name)); done();
                });
                function done() {
                  try { resp.clone(); out.push('cloneAfter=no-throw'); }
                  catch (e) { out.push('cloneAfter=' + (e.constructor === TypeError ? 'TypeError' : e.name)); }
                  globalThis.__result = out.join('|');
                }
              });
            }, function (e) { globalThis.__result = 'reject:' + e.name; });
            """);
        Equal("cloneBefore=true|text=hi|used=true|second=reject:TypeError|cloneAfter=TypeError", result);
    }

    [Test]
    public static void Fetch_ShimArrayBufferAndBlob()
    {
        var engine = NewEngine();
        var result = RunFetch(engine, EnrichedMock + """
            globalThis.__result = 'pending';
            fetch('http://example.test/start').then(function (resp) {
              var c = resp.clone();
              resp.arrayBuffer().then(function (buf) {
                c.blob().then(function (b) {
                  globalThis.__result = 'ab=' + buf.byteLength + '|blobSize=' + b.size + '|blobType=' + b.type;
                });
              });
            }, function (e) { globalThis.__result = 'reject:' + e.name; });
            """);
        Equal("ab=2|blobSize=2|blobType=text/plain", result);
    }

    [Test]
    public static void Fetch_ShimDegradesDefensivelyPreMerge()
    {
        // Real native path on current main (enriched fields absent): the defensive
        // defaults must hold — type "basic", redirected false, fragment-stripped url,
        // a real Headers object still answering the native contentType, bodyUsed flip.
        var engine = NewEngine();
        var result = RunFetch(engine, """
            var blob = new Blob(['hello'], { type: 'text/plain' });
            var url = URL.createObjectURL(blob);
            globalThis.__result = 'pending';
            fetch(url + '#frag').then(function (resp) {
              resp.text().then(function (t) {
                globalThis.__result = [
                  resp.type,
                  String(resp.redirected),
                  String(resp.url === url),
                  String(resp.headers instanceof Headers),
                  resp.headers.get('Content-Type'),
                  t,
                  String(resp.bodyUsed)
                ].join('|');
              });
            }, function (e) { globalThis.__result = 'reject:' + e.name; });
            """);
        Equal("basic|false|true|true|text/plain|hello|true", result);
    }

    [Test]
    public static void Fetch_ShimErrorPathUnchanged()
    {
        // Preservation: Fetch §4.5 — a native error still rejects with a TypeError
        // carrying the native message (promise_rejects_js compares constructor+name).
        var engine = NewEngine();
        var result = RunFetch(engine, """
            Object.defineProperty(globalThis, '__nativeFetch', {
              value: function (url, opts, cb) {
                cb({ ok: false, status: 0, statusText: '', body: '', error: 'network down' });
              },
              configurable: true, writable: true
            });
            globalThis.__result = 'pending';
            fetch('http://example.test/x').then(function () {
              globalThis.__result = 'resolved';
            }, function (e) {
              globalThis.__result = 'reject:' + (e.constructor === TypeError ? 'TypeError' : e.name) + ':' + e.message;
            });
            """);
        Equal("reject:TypeError:network down", result);
    }
}
