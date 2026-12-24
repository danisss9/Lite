using Lite.Scripting.Runtime;
using Lite.Network;

namespace Lite.Scripting.Dom;

/// <summary>
/// XMLHttpRequest. Async requests run the HTTP call on a background thread but marshal every
/// readyState transition and event callback back onto the engine's event loop via
/// <see cref="JsEngine.EnqueueMacrotask"/>, so QuickJS (which is bound to its owning thread) is only ever
/// touched from the UI/drain thread. Synchronous requests (async=false) run inline.
/// </summary>
public class JsXmlHttpRequest
{
    private readonly JsEngine _owner;

    internal JsXmlHttpRequest(JsEngine owner) => _owner = owner;

    // Ready states
    public int UNSENT { get; } = 0;
    public int OPENED { get; } = 1;
    public int HEADERS_RECEIVED { get; } = 2;
    public int LOADING { get; } = 3;
    public int DONE { get; } = 4;

    public int readyState { get; private set; } = 0;
    public int status { get; private set; } = 0;
    public string statusText { get; private set; } = "";
    public string responseText { get; private set; } = "";
    public string responseType { get; set; } = "";
    public bool withCredentials { get; set; }
    public object? response => responseText;

    public JsValue? onreadystatechange { get; set; }
    public JsValue? onloadstart { get; set; }
    public JsValue? onload { get; set; }
    public JsValue? onloadend { get; set; }
    public JsValue? onerror { get; set; }
    public JsValue? onprogress { get; set; }

    private readonly List<(string Type, JsValue Fn)> _listeners = [];

    private string _method = "GET";
    private string _url = "";
    private bool _async = true;
    private readonly Dictionary<string, string> _requestHeaders = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _responseHeaders = [];

    /// <summary>
    /// Blob URL resolution captured at open() time (File API §6.6: "XHR should take a
    /// reference to the blob as soon as it receives it in open()"). url-with-xhr.any.js
    /// revokes the object URL after open() and before send(), and the request must still
    /// succeed — so the lookup cannot wait until DoHttp runs.
    /// </summary>
    private HttpResult? _pendingBlobResult;

    public void addEventListener(string type, JsValue fn, JsValue? options = null)
    {
        if (fn is not null && !fn.IsUndefined() && !fn.IsNull()) _listeners.Add((type, fn));
    }

    public void removeEventListener(string type, JsValue fn, JsValue? options = null) =>
        _listeners.RemoveAll(l => l.Type == type && Equals(l.Fn, fn));

    public void open(string method, string url, bool async = true, string? user = null, string? password = null)
    {
        _method = method.ToUpperInvariant();
        _url = url;
        _async = async;
        // Capture the blob: URL resolution now, not at send() time.
        _pendingBlobResult = url.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)
            ? FromBlobUrl(url, _method)
            : null;
        readyState = 1; // OPENED
        FireReadyStateChange();
    }

    public void send(string? body = null)
    {
        if (_async)
        {
            // HTTP on a pool thread; all engine interaction is marshalled back via the macrotask queue.
            _owner.RunInBackground(() =>
            {
                var result = DoHttp(body);
                _owner.EnqueueMacrotask(() => Deliver(result));
                return Task.CompletedTask;
            });
        }
        else
        {
            Deliver(DoHttp(body));
        }
    }

    private sealed record HttpResult(bool Ok, int Status, string StatusText, string Body,
        Dictionary<string, string> Headers, string? Error);

    /// <summary>Performs the HTTP request off the engine thread. No QuickJS interaction here.</summary>
    private HttpResult DoHttp(string? body)
    {
        try
        {
            if (DataUri.IsDataUri(_url))
            {
                if (DataUri.TryDecodeText(_url, out var dataText, out _))
                    return new HttpResult(true, 200, "OK", dataText, [], null);
                return new HttpResult(false, 0, "", "", [], "malformed data URI");
            }

            // File API §6.6: blob: URLs resolve from the in-process registry. The lookup
            // was captured at open() time (_pendingBlobResult) so a revoke between open()
            // and send() does not affect the in-flight request.
            if (_pendingBlobResult is not null)
                return _pendingBlobResult;

            var resolved = _owner.ResolveAgainstCurrent(_url)!;
            var target = new Uri(resolved);
            var source = new Uri(_owner.DocumentState.Address);
            var crossOrigin = target.GetLeftPart(UriPartial.Authority) != source.GetLeftPart(UriPartial.Authority);
            using var request = new HttpRequestMessage(new HttpMethod(_method), resolved);
            if (crossOrigin) request.Headers.TryAddWithoutValidation("Origin", source.GetLeftPart(UriPartial.Authority));
            if (body != null)
            {
                request.Content = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(body));
                request.Content.Headers.TryAddWithoutValidation("Content-Type", "text/plain;charset=UTF-8");
            }
            foreach (var h in _requestHeaders)
            {
                if (request.Content is not null && h.Key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
                {
                    request.Content.Headers.Remove("Content-Type");
                    request.Content.Headers.TryAddWithoutValidation(h.Key, h.Value);
                }
                else if (!request.Headers.TryAddWithoutValidation(h.Key, h.Value))
                    request.Content?.Headers.TryAddWithoutValidation(h.Key, h.Value);
            }

            // A host that cannot be resolved is a network error now, not after the socket
            // handler's connect budget: XHR fires "error" (XHR §4.6.6) and the request never
            // leaves the engine.
            if (!Lite.Network.HostResolution.CanResolve(target.Host))
                return new HttpResult(false, 0, "", "", [], Lite.Network.HostResolution.FailureMessage(target.Host));

            var session = _owner.DocumentState.Session ?? new BrowserSession();
            using var response = (crossOrigin && !withCredentials ? session.NoCookieClient : session.Client).Send(request);
            if (crossOrigin && (!response.Headers.TryGetValues("Access-Control-Allow-Origin", out var origins) ||
                !origins.Any(value => value == source.GetLeftPart(UriPartial.Authority) || value == "*" && !withCredentials)))
                return new HttpResult(false, 0, "", "", [], "Cross-origin response failed CORS");
            var headers = new Dictionary<string, string>();
            foreach (var h in response.Headers)
                headers[h.Key.ToLowerInvariant()] = string.Join(", ", h.Value);
            foreach (var h in response.Content.Headers)
                headers[h.Key.ToLowerInvariant()] = string.Join(", ", h.Value);

            var text = response.Content.ReadAsStringAsync().Result;
            return new HttpResult(true, (int)response.StatusCode, response.ReasonPhrase ?? "", text, headers, null);
        }
        catch (Exception ex)
        {
            return new HttpResult(false, 0, "", "", [], ex.Message);
        }
    }

    /// <summary>
    /// Resolves a blob: URL from the in-process registry (File API §6.6). Only GET is
    /// supported — every other method is a network error (fetch-tests.js iterates HEAD,
    /// POST, DELETE, OPTIONS, PUT, CUSTOM and expects each to fail). The fragment is
    /// stripped before lookup; the registry key is the exact serialized URL, so a query
    /// string or extra path segment misses and fails. The blob's type becomes the
    /// response's Content-Type header (url-with-xhr.any.js asserts getResponseHeader).
    /// </summary>
    private static HttpResult FromBlobUrl(string url, string method)
    {
        if (!method.Equals("GET", StringComparison.OrdinalIgnoreCase))
            return new HttpResult(false, 0, "", "", [], $"Method {method} not allowed for blob: URL");

        var fragmentIdx = url.IndexOf('#');
        var lookupUrl = fragmentIdx >= 0 ? url[..fragmentIdx] : url;

        if (!BlobUrlRegistry.TryResolve(lookupUrl, out var blob) || blob is null)
            return new HttpResult(false, 0, "", "", [], "Blob URL not found or has been revoked");

        var contentType = string.IsNullOrEmpty(blob.type) ? "application/octet-stream" : blob.type;
        var headers = new Dictionary<string, string> { ["content-type"] = contentType };
        return new HttpResult(true, 200, "OK", blob.text(), headers, null);
    }

    /// <summary>Applies the result and fires events. Runs on the engine thread.</summary>
    private void Deliver(HttpResult result)
    {
        FireEvent(onloadstart, "loadstart");
        if (!result.Ok)
        {
            Console.WriteLine($"[XHR Error] {result.Error}");
            readyState = 4;
            FireReadyStateChange();
            FireEvent(onerror, "error");
            FireEvent(onloadend, "loadend");
            return;
        }

        status = result.Status;
        statusText = result.StatusText;
        _responseHeaders.Clear();
        foreach (var kv in result.Headers) _responseHeaders[kv.Key] = kv.Value;

        readyState = 2; FireReadyStateChange();   // HEADERS_RECEIVED
        readyState = 3; FireReadyStateChange();   // LOADING
        responseText = result.Body;
        readyState = 4; FireReadyStateChange();    // DONE
        FireEvent(onload, "load");
        FireEvent(onloadend, "loadend");
    }

    public void setRequestHeader(string name, string value) => _requestHeaders[name] = value;

    public string? getResponseHeader(string name) =>
        _responseHeaders.TryGetValue(name.ToLowerInvariant(), out var v) ? v : null;

    public string getAllResponseHeaders() =>
        string.Join("\r\n", _responseHeaders.Select(h => $"{h.Key}: {h.Value}"));

    public void abort() => readyState = 0;

    private void FireReadyStateChange()
    {
        FireEvent(onreadystatechange, "readystatechange");
    }

    private void FireEvent(JsValue? handler, string type)
    {
        var engine = _owner.RawEngine;
        if (engine is null) return;
        try
        {
            if (handler is not null && !handler.IsUndefined() && !handler.IsNull())
                engine.Invoke(handler);
            foreach (var (t, fn) in _listeners.ToList())
                if (t == type) engine.Invoke(fn);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[XHR Callback] {ex.Message}");
        }
    }
}
