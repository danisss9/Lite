using Lite;
using Lite.Scripting;
using Lite.Scripting.Dom;
using Lite.Scripting.Runtime;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Pins the S6-P4 completion of rulings-batch-s3-8.md: fetch(Request) routes the
/// Request's captured blob (File API §6.6) through the __getBlobRef registration and the
/// 4th __nativeFetch argument (JsEngine.cs), so a fetch succeeds after the object URL was
/// revoked — the two red subtests of FileAPI/url/url-with-fetch.any.js ("Revoke blob URL
/// after creating Request, will fetch" and "...then clone Request, will fetch").
///
/// Both ways: pre-fix (JsEngine.cs reverted only) the two Request pins fail — the shim
/// loses the blob reference and the native side cannot resolve the revoked URL; the
/// preservation pins pass in both eras. The bridge re-registers the blob under a fresh
/// unguessable URL (temporary until S6's JsFetch.Native blob overload lands — patch
/// request docs/html5-phase/patches/s3-b8-s6-native-blob-overload.md).</summary>
public static class Html5BatchS3Batch8Tests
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

    [Test]
    public static void Fetch_RequestAfterRevokeSucceeds()
    {
        // url-with-fetch.any.js: "Revoke blob URL after creating Request, will fetch".
        // The Request took the blob reference at construction (S6's JsRequest.BlobRef);
        // the revoke must not affect the fetch.
        var engine = NewEngine();
        var result = RunFetch(engine, """
            var blob = new Blob(['test blob contents'], { type: 'text/plain' });
            var url = URL.createObjectURL(blob);
            var request = new Request(url);
            URL.revokeObjectURL(url);
            globalThis.__result = 'pending';
            fetch(request).then(function (r) { return r.text(); }).then(function (t) {
              globalThis.__result = 'ok:' + t;
            }, function (e) {
              globalThis.__result = 'reject:' + (e && e.name ? e.name : String(e));
            });
            """);
        Equal("ok:test blob contents", result);
    }

    [Test]
    public static void Fetch_RequestCloneAfterRevokeSucceeds()
    {
        // url-with-fetch.any.js: "Revoke blob URL after creating Request, then clone
        // Request, will fetch" — the clone must carry the blob reference (S6's clone
        // copies BlobRef) and the fetch must still succeed.
        var engine = NewEngine();
        var result = RunFetch(engine, """
            var blob = new Blob(['test blob contents']);
            var url = URL.createObjectURL(blob);
            var request = new Request(url);
            URL.revokeObjectURL(url);
            request = request.clone();
            globalThis.__result = 'pending';
            fetch(request).then(function (r) { return r.text(); }).then(function (t) {
              globalThis.__result = 'ok:' + t;
            }, function (e) {
              globalThis.__result = 'reject:' + (e && e.name ? e.name : String(e));
            });
            """);
        Equal("ok:test blob contents", result);
    }

    [Test]
    public static void Fetch_RevokedUrlStringStillRejects()
    {
        // Preservation: the bridge must apply ONLY when a captured blob arrives (4th
        // argument). A plain revoked URL string has no reference and must still fail
        // with a TypeError rejection (fetch-tests.js: revoked URLs fail).
        var engine = NewEngine();
        var result = RunFetch(engine, """
            var blob = new Blob(['x']);
            var url = URL.createObjectURL(blob);
            URL.revokeObjectURL(url);
            globalThis.__result = 'pending';
            fetch(url).then(function () {
              globalThis.__result = 'resolved';
            }, function (e) {
              globalThis.__result = 'reject:' + (e && e.constructor === TypeError ? 'TypeError' : String(e));
            });
            """);
        Equal("reject:TypeError", result);
    }

    [Test]
    public static void Fetch_PlainBlobUrlStringUnchanged()
    {
        // Preservation: the ordinary URL-string path (no Request) is byte-identical —
        // body and Content-Type still come through the native pre-resolve.
        var engine = NewEngine();
        var result = RunFetch(engine, """
            var blob = new Blob(['hello'], { type: 'text/plain' });
            var url = URL.createObjectURL(blob);
            globalThis.__result = 'pending';
            fetch(url).then(function (r) {
              return r.text().then(function (t) {
                globalThis.__result = 'ok:' + t + ':' + r.headers.get('Content-Type');
              });
            }, function (e) {
              globalThis.__result = 'reject:' + String(e);
            });
            """);
        Equal("ok:hello:text/plain", result);
    }

    [Test]
    public static void Fetch_NonBlobRequestUnchanged()
    {
        // Preservation: a Request over a non-blob URL has no BlobRef; the shim degrades
        // to the exact pre-batch string path (data: URL resolves natively).
        var engine = NewEngine();
        var result = RunFetch(engine, """
            var request = new Request('data:text/plain,hi');
            globalThis.__result = 'pending';
            fetch(request).then(function (r) { return r.text(); }).then(function (t) {
              globalThis.__result = 'ok:' + t;
            }, function (e) {
              globalThis.__result = 'reject:' + (e && e.name ? e.name : String(e));
            });
            """);
        Equal("ok:hi", result);
    }

    [Test]
    public static void JsErrors_DomShapeMessageProjectsNameAndMessage()
    {
        // Rulings-batch-s3-8.md R2: the CLR-side JavaScriptException.Message for a
        // JsErrors.Dom shape read "[object DOMException]" (bracket form) — the
        // "[object Object]" projection defect. Post-fix it reads the shape's own
        // name/message. Pre-fix this pin fails with "[object DOMException]".
        var engine = NewEngine();
        JsEngine.Instance = engine;
        var domEx = JsErrors.Dom(engine.RawEngine, "InvalidCharacterError", "boom");
        Equal("InvalidCharacterError: boom", domEx.Message);
        // Preservation: Native shapes (Error.prototype.toString works) and plain string
        // errors keep their existing text.
        Equal("TypeError: boom2", JsErrors.Native("TypeError", "boom2").Message);
        Equal("plain message", new JavaScriptException((JsValue)"plain message").Message);
    }
}
