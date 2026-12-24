using Lite.Scripting.Runtime;

namespace Lite.Scripting.Dom;

/// <summary>
/// Backing implementation for the JavaScript fetch() shim. The HTTP request runs on a
/// background thread; the result is marshaled back onto the engine's event loop and the
/// supplied JS callback is invoked there (so QuickJS is only touched from the UI thread).
/// Supports http(s) and data: URLs.
/// </summary>
internal static class JsFetch
{
    /// <summary>Result object handed to the JS callback. Field names are read from JS.</summary>
    public sealed class FetchResult
    {
        public bool ok { get; set; }
        public int status { get; set; }
        public string statusText { get; set; } = "";
        public string body { get; set; } = "";
        public string? error { get; set; }
        /// <summary>The response's Content-Type — set for blob: and data: URLs so the
        /// JS shim can expose it through response.headers (patch request S6-P3).</summary>
        public string contentType { get; set; } = "";
        /// <summary>Response type per Fetch §6.1: "basic", "cors", "opaque", "default".
        /// Set by the native layer based on request mode and origin comparison.
        /// Consumed by the JS shim (patch request S6-P6).</summary>
        public string responseType { get; set; } = "basic";
        /// <summary>The final response URL after redirects, fragment included.
        /// The JS shim strips the fragment for response.url (patch request S6-P6).</summary>
        public string responseUrl { get; set; } = "";
        /// <summary>Whether the response went through at least one redirect.</summary>
        public bool redirected { get; set; }
        /// <summary>All response headers as name/value pairs for the JS shim to build
        /// a full Headers object (patch request S6-P6).</summary>
        public string[][] headers { get; set; } = [];
    }

    /// <summary>JS signature: __nativeFetch(url, options, callback).</summary>
    internal static void Native(JsEngine engine, string url, JsValue options, JsValue callback)
    {
        var method = "GET";
        var credentials = "same-origin";
        var mode = "cors";
        string? requestBody = null;
        if (options.IsObject())
        {
            var obj = options.AsObject();
            var m = obj.Get("method");
            if (m.IsString()) method = m.AsString().ToUpperInvariant();
            var b = obj.Get("body");
            if (b.IsString()) requestBody = b.AsString();
            var c = obj.Get("credentials");
            if (c.IsString()) credentials = c.AsString();
            var mo = obj.Get("mode");
            if (mo.IsString()) mode = mo.AsString();
        }

        var baseUrl = engine.DocumentBaseUrl;
        // Resolve blob: URLs synchronously, before the background thread is dispatched.
        // url-with-fetch.any.js: "Revoke blob URL after calling fetch, fetch should
        // succeed" — the JS caller revokes the object URL immediately after fetch()
        // returns, and the background thread would otherwise look up a revoked URL.
        // File API §6.6: fetch takes a reference to the blob when it receives the URL.
        FetchResult? preResolved = url.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)
            ? FromBlobUrl(url, method)
            : null;
        engine.RunInBackground(() =>
        {
            var result = preResolved ?? Execute(url, method, requestBody, baseUrl, engine.DocumentState.Session,
                engine.DocumentState.Address, credentials, mode);
            // Hop back to the UI thread before touching QuickJS.
            engine.EnqueueMacrotask(() =>
            {
                try { engine.RawEngine.Invoke(callback, JsValue.FromObject(engine.RawEngine, result)); }
                catch (Exception ex) { Console.WriteLine($"[fetch callback] {ex.Message}"); }
            });
            return Task.CompletedTask;
        });
    }

    private static FetchResult Execute(string url, string method, string? body, string? baseUrl,
        Lite.Network.BrowserSession? session, string documentUrl, string credentials, string mode = "cors")
    {
        try
        {
            if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                return FromDataUri(url, method);

            // File API §6.6: blob: URLs resolve from the in-process registry. Only GET is
            // supported; a fragment is stripped before lookup (fetch-tests.js: "with a
            // fragment should succeed"); query strings and extra path segments fail because
            // the registry key is the exact serialized URL (fetch-tests.js: "appending a
            // query string / path should cause fetch to fail").
            if (url.StartsWith("blob:", StringComparison.OrdinalIgnoreCase))
                return FromBlobUrl(url, method);

            var resolved = ResolveUrl(url, baseUrl);
            var target = new Uri(resolved);
            var source = new Uri(documentUrl);
            var crossOrigin = target.GetLeftPart(UriPartial.Authority) != source.GetLeftPart(UriPartial.Authority);
            // Same fail-fast rule as XHR: the promise rejects on an unresolvable name instead of
            // waiting out the connect budget (Fetch §4.1's network error).
            if (!Lite.Network.HostResolution.CanResolve(target.Host))
                return new FetchResult { ok = false, status = 0, error = Lite.Network.HostResolution.FailureMessage(target.Host) };
            using var request = new HttpRequestMessage(new HttpMethod(method), resolved);
            if (crossOrigin) request.Headers.TryAddWithoutValidation("Origin", source.GetLeftPart(UriPartial.Authority));
            if (body is not null)
                request.Content = new StringContent(body);

            session ??= new Lite.Network.BrowserSession();
            var sendCookies = credentials == "include" || credentials != "omit" && !crossOrigin;
            using var response = (sendCookies ? session.Client : session.NoCookieClient).Send(request);

            // Fetch §6.1: no-cors mode cross-origin returns an opaque response —
            // status 0, empty body, filtered headers. The request still completes
            // (the resource is fetched) but script cannot read the response.
            if (crossOrigin && mode == "no-cors")
            {
                return new FetchResult
                {
                    ok = false,
                    status = 0,
                    statusText = "",
                    body = "",
                    responseType = "opaque",
                    responseUrl = resolved,
                    redirected = false,
                    headers = [],
                };
            }

            if (crossOrigin)
            {
                var origin = source.GetLeftPart(UriPartial.Authority);
                var allowed = response.Headers.TryGetValues("Access-Control-Allow-Origin", out var origins)
                    && origins.Any(value => value == origin || value == "*" && !sendCookies);
                if (!allowed) return new FetchResult { error = "Cross-origin response failed CORS" };
            }
            var text = response.Content.ReadAsStringAsync().Result;

            // Fetch §6.1: response type is "basic" for same-origin, "cors" for cross-origin
            // that passed the CORS check, "opaque" for no-cors cross-origin.
            var responseType = crossOrigin ? "cors" : "basic";
            var finalUrl = response.RequestMessage?.RequestUri?.ToString() ?? resolved;
            var wasRedirected = !string.Equals(finalUrl, resolved, StringComparison.OrdinalIgnoreCase);

            // Collect all response headers for the JS shim.
            var headerPairs = new List<string[]>();
            foreach (var h in response.Headers)
                foreach (var v in h.Value)
                    headerPairs.Add(new[] { h.Key, v });
            if (response.Content.Headers.ContentType is not null)
                headerPairs.Add(new[] { "content-type", response.Content.Headers.ContentType.ToString() });

            return new FetchResult
            {
                ok = (int)response.StatusCode is >= 200 and < 300,
                status = (int)response.StatusCode,
                statusText = response.ReasonPhrase ?? "",
                body = text,
                responseType = responseType,
                responseUrl = finalUrl,
                redirected = wasRedirected,
                headers = headerPairs.ToArray(),
                contentType = response.Content.Headers.ContentType?.ToString() ?? "",
            };
        }
        catch (Exception ex)
        {
            return new FetchResult { error = ex.Message, status = 0, ok = false };
        }
    }

    private static FetchResult FromDataUri(string dataUri, string method = "GET")
    {
        if (!Lite.Network.DataUri.TryDecodeText(dataUri, out var text, out var mediaType))
            return new FetchResult { error = "malformed data URI" };
        // Fetch §4.5: HEAD responses have a null body — the payload is not returned.
        if (method.Equals("HEAD", StringComparison.OrdinalIgnoreCase)) text = "";
        return new FetchResult
        {
            ok = true, status = 200, statusText = "OK", body = text,
            responseType = "basic", responseUrl = dataUri,
            contentType = mediaType,
            headers = new[] { new[] { "content-type", mediaType } },
        };
    }

    /// <summary>
    /// Resolves a blob: URL from the in-process registry (File API §6.6). Only GET is
    /// supported — every other method is a network error (fetch-tests.js iterates HEAD,
    /// POST, DELETE, OPTIONS, PUT, CUSTOM and expects each to fail). The fragment is
    /// stripped before lookup; the registry key is the exact serialized URL, so a query
    /// string or extra path segment misses and fails.
    /// </summary>
    private static FetchResult FromBlobUrl(string url, string method)
    {
        if (!method.Equals("GET", StringComparison.OrdinalIgnoreCase))
            return new FetchResult { ok = false, status = 0, error = $"Method {method} not allowed for blob: URL" };

        var fragmentIdx = url.IndexOf('#');
        var lookupUrl = fragmentIdx >= 0 ? url[..fragmentIdx] : url;

        if (!BlobUrlRegistry.TryResolve(lookupUrl, out var blob) || blob is null)
            return new FetchResult { ok = false, status = 0, error = "Blob URL not found or has been revoked" };

        var contentType = blob.type;
        var contentLength = blob.size.ToString(System.Globalization.CultureInfo.InvariantCulture);
        // File API §6.6: blob: responses always carry Content-Type (the blob's type,
        // possibly empty) and Content-Length. scheme-blob.sub.any.js asserts
        // headers.get("Content-Type") === "" for type-less blobs — the header must
        // be present with an empty value, not absent (which would return null).
        var headers = new List<string[]>
        {
            new[] { "content-type", contentType },
            new[] { "content-length", contentLength },
        };

        return new FetchResult
        {
            ok = true,
            status = 200,
            statusText = "OK",
            body = blob.text(),
            contentType = contentType,
            responseType = "basic",
            responseUrl = url,
            headers = headers.ToArray(),
        };
    }

    private static string ResolveUrl(string src, string? baseUrl) =>
        Lite.Network.UrlUtils.Resolve(src, baseUrl) ?? src;
}

/// <summary>
/// The Fetch dependency's <c>Headers</c> interface (Fetch §5.1 of the 2014 snapshot: a list of
/// name/value pairs, names lowercased and values trimmed, duplicates combined with <c>", "</c>, and
/// the list exposed in sorted order).
/// </summary>
/// <remarks>
/// Scope, stated rather than implied: <c>getSetCookie</c> (a 2020 addition) is absent, no forbidden
/// header guard is enforced (there is no browsing-context request guard here to enforce it against),
/// and <c>entries</c>/<c>keys</c>/<c>values</c> return arrays — iterable, which is what the reviewed
/// queue asks for, but not the spec's lazy iterators.
/// </remarks>
public class JsHeaders
{
    private readonly List<KeyValuePair<string, string>> _list = [];

    public JsHeaders() { }

    /// <summary><c>new Headers(init)</c>: another Headers, a sequence of name/value pairs, or a
    /// record (an ordinary object, whose own enumerable properties are the pairs).</summary>
    public JsHeaders(JsValue? init) => Fill(init);

    private void Fill(JsValue? init)
    {
        if (init is null || init.IsUndefined() || init.IsNull()) return;
        switch (init.ToObject())
        {
            case JsHeaders other:
                foreach (var pair in other._list) _list.Add(pair);
                return;
            case System.Collections.IDictionary record:
                foreach (System.Collections.DictionaryEntry entry in record)
                    append(Text(entry.Key), Text(entry.Value));
                return;
            case object?[] sequence:
                foreach (var item in sequence)
                {
                    if (item is not object?[] { Length: >= 2 } pair)
                        throw new ArgumentException("Headers init sequence entries must be name/value pairs.");
                    append(Text(pair[0]), Text(pair[1]));
                }
                return;
        }
    }

    private static string Text(object? value) =>
        System.Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;

    /// <summary>The header list as lowercase name/value pairs in insertion order — what the request
    /// layer reads.</summary>
    internal IReadOnlyList<KeyValuePair<string, string>> Pairs => _list;

    public void append(string? name, string? value)
    {
        var key = Normalize(name);
        var text = (value ?? string.Empty).Trim(' ', '\t');
        ValidateNameValue(key, text);
        for (var i = 0; i < _list.Count; i++)
            if (_list[i].Key == key)
            {
                // Duplicates combine into one value with ", " between them (Fetch §5.1 append).
                _list[i] = new(key, _list[i].Value.Length == 0 ? text : _list[i].Value + ", " + text);
                return;
            }
        _list.Add(new(key, text));
    }

    public string? get(string? name)
    {
        var key = Normalize(name);
        foreach (var pair in _list) if (pair.Key == key) return pair.Value;
        return null;
    }

    /// <summary>Every value for a name — one item, because <see cref="append"/> already combined
    /// them into the list's single value for that name.</summary>
    public string[] getAll(string? name)
    {
        var value = get(name);
        return value is null ? [] : [value];
    }

    public bool has(string? name)
    {
        var key = Normalize(name);
        return _list.Any(pair => pair.Key == key);
    }

    /// <summary>Replaces the first occurrence and removes the rest, keeping its position.</summary>
    public void set(string? name, string? value)
    {
        var key = Normalize(name);
        var text = (value ?? string.Empty).Trim(' ', '\t');
        ValidateNameValue(key, text);
        var kept = false;
        for (var i = _list.Count - 1; i >= 0; i--)
        {
            if (_list[i].Key != key) continue;
            if (kept) { _list.RemoveAt(i); continue; }
            _list[i] = new(key, text);
            kept = true;
        }
        if (!kept) _list.Add(new(key, text));
    }

    /// <summary>Fetch §5.1 (2014 snapshot): header names must match the token production
    /// and values must not contain null bytes, CR, or LF. Throws TypeError on violation.</summary>
    private static void ValidateNameValue(string name, string value)
    {
        if (name.Length == 0)
            throw new ArgumentException("Header name must not be empty.", "name");
        foreach (var c in name)
        {
            // HTTP token characters per RFC 7230: alphanumeric and !#$%&'*+-.^_`|~
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9' or
                '!' or '#' or '$' or '%' or '&' or '\'' or '*' or '+' or '-' or '.' or
                '^' or '_' or '`' or '|' or '~')
                continue;
            throw new ArgumentException($"Invalid header name character: U+{(int)c:X4}", "name");
        }
        foreach (var c in value)
        {
            if (c is '\0' or '\r' or '\n')
                throw new ArgumentException($"Invalid header value character: U+{(int)c:X4}", "value");
        }
    }

    public void delete(string? name)
    {
        var key = Normalize(name);
        _list.RemoveAll(pair => pair.Key == key);
    }

    /// <summary>The names in sorted order (Fetch §5.1 sorts the list before iterating).</summary>
    public string[] keys() => Sorted().Select(pair => pair.Key).ToArray();

    public string[] values() => Sorted().Select(pair => pair.Value).ToArray();

    public string[][] entries() => Sorted().Select(pair => new[] { pair.Key, pair.Value }).ToArray();

    public void forEach(JsValue callback)
    {
        if (JsEngine.Instance?.RawEngine is not { } engine) return;
        // forEach's callback takes (value, name, headers) — the reverse of the pair (Fetch §5.1).
        foreach (var pair in Sorted()) engine.Invoke(callback, pair.Value, pair.Key, this);
    }

    private IEnumerable<KeyValuePair<string, string>> Sorted() =>
        _list.OrderBy(pair => pair.Key, StringComparer.Ordinal);

    internal static string Normalize(string? name) => (name ?? string.Empty).Trim(' ', '\t').ToLowerInvariant();
}

/// <summary>
/// The Fetch dependency's <c>Response</c> interface, as much of it as script in the reviewed queue
/// constructs directly: <c>new Response(body, init)</c> with §6.2's status and statusText
/// validation, the [SameObject] <c>headers</c>, the derived <c>ok</c>, and <c>clone()</c>.
/// </summary>
/// <remarks>
/// Deliberate gaps, so they are not mistaken for passes: there is no <c>ReadableStream</c> here, so
/// <c>body</c> is null (also the correct default for <c>new Response()</c>); <c>text()</c>/<c>json()</c>
/// answer synchronously with the stored body instead of through the body-mixin's promise, so a page
/// doing <c>response.text().then(…)</c> still fails — at a different statement than before, which is
/// not the same thing as progress; and <c>Response.error()</c>/<c>Response.redirect()</c> are absent
/// because the host bridge projects instance members only, so a static factory needs a JS-side
/// registration this lane is not licensed to add beyond the two globals.
/// </remarks>
public class JsResponse
{
    private readonly JsHeaders _headers;
    private readonly string _text;
    private readonly int _status;
    private readonly string _statusText;
    private string _type = "default";
    private string _url = string.Empty;
    private bool _redirected;
    private bool _bodyUsed;

    public JsResponse() : this(null, null) { }

    public JsResponse(JsValue? body, JsValue? init = null)
    {
        if (body is not null && !body.IsUndefined() && !body.IsNull())
            _text = body.AsString();
        else
            _text = string.Empty;

        _status = 200;
        _statusText = string.Empty;
        _headers = new JsHeaders();
        if (init is null || !init.IsObject()) return;

        var status = init.Get("status");
        if (!status.IsUndefined() && !status.IsNull())
        {
            var value = status.IsNumber() ? status.AsNumber() : double.NaN;
            // Fetch §6.2: init.status outside 200..599 is a RangeError.
            if (double.IsNaN(value) || value < 200 || value > 599 || value != Math.Floor(value))
                throw new ArgumentOutOfRangeException("status", "Response status must be an integer in 200..599.");
            _status = (int)value;
        }

        var statusText = init.Get("statusText");
        if (!statusText.IsUndefined() && !statusText.IsNull())
        {
            var text = statusText.AsString();
            // ByteString: every code unit must be <= 0xFF (U+0080 is legal, U+0100 is not).
            foreach (var c in text)
                if (c > 0xFF)
                    throw new ArgumentException("Response statusText must be a byte string.", "statusText");
            _statusText = text;
        }

        var headers = init.Get("headers");
        if (!headers.IsUndefined() && !headers.IsNull()) _headers = new JsHeaders(headers);
    }

    /// <summary>For <see cref="clone"/>, which already holds validated state.</summary>
    private JsResponse(int status, string statusText, string text)
    {
        _status = status;
        _statusText = statusText;
        _text = text;
        _headers = new JsHeaders();
    }

    /// <summary>Response type per Fetch §6.1: "basic", "cors", "default", "error",
    /// "opaque", or "opaqueredirect". "default" for script-constructed responses;
    /// the fetch path sets the actual type via <see cref="SetFetchState"/>.</summary>
    public string type => _type;

    /// <summary>The response's URL, fragment excluded (Fetch §6.1: "response's url
    /// list's last item, with its fragment set to null"). Set by the fetch path.</summary>
    public string url => _url;

    public bool ok => _status is >= 200 and <= 299;
    public int status => _status;
    public string statusText => _statusText;
    public JsHeaders headers => _headers;
    public bool redirected => _redirected;
    public bool bodyUsed => _bodyUsed;

    /// <summary>No <c>ReadableStream</c> in this engine — and null is also the spec's default for
    /// <c>new Response()</c>, which is what the reviewed page asserts.</summary>
    public object? body => null;

    /// <summary>Sets the fetch-path state (type, url, redirected) after construction.
    /// Used by the native fetch completion to stamp the actual response metadata.</summary>
    internal void SetFetchState(string responseType, string responseUrl, bool wasRedirected)
    {
        _type = responseType;
        // Fetch §6.1: the url getter returns the URL with its fragment excluded.
        var fragmentIdx = responseUrl.IndexOf('#');
        _url = fragmentIdx >= 0 ? responseUrl[..fragmentIdx] : responseUrl;
        _redirected = wasRedirected;
    }

    /// <summary>A response over the same status/statusText/headers with the body already read; the
    /// headers are copied, so mutating the clone's list does not touch the original's.</summary>
    public JsResponse clone()
    {
        if (_bodyUsed) throw new InvalidOperationException("Cannot clone a disturbed response body.");
        var copy = new JsResponse(_status, _statusText, _text);
        copy._type = _type;
        copy._url = _url;
        copy._redirected = _redirected;
        foreach (var pair in _headers.Pairs) copy._headers.append(pair.Key, pair.Value);
        return copy;
    }

    /// <summary>Body mixin (Fetch §5.2 of the 2014 snapshot): consumes the body and returns
    /// a Promise resolving to the body's text. Marks the body as used.</summary>
    public JsValue text()
    {
        if (_bodyUsed) return RejectedPromise("Body has already been consumed.");
        _bodyUsed = true;
        return ResolvedPromise(_text);
    }

    /// <summary>Body mixin: consumes the body and returns a Promise resolving to the
    /// result of parsing the body as JSON.</summary>
    public JsValue json()
    {
        if (_bodyUsed) return RejectedPromise("Body has already been consumed.");
        _bodyUsed = true;
        var engine = JsEngine.Instance?.RawEngine;
        if (engine is null) return RejectedPromise("No script engine.");
        try
        {
            var literal = System.Text.Json.JsonSerializer.Serialize(_text);
            return engine.Evaluate($"Promise.resolve(JSON.parse({literal}))");
        }
        catch (Exception ex)
        {
            return RejectedPromise(ex.Message);
        }
    }

    /// <summary>Body mixin: consumes the body and returns a Promise resolving to an
    /// ArrayBuffer containing the body's bytes (UTF-8 encoded).</summary>
    public JsValue arrayBuffer()
    {
        if (_bodyUsed) return RejectedPromise("Body has already been consumed.");
        _bodyUsed = true;
        var engine = JsEngine.Instance?.RawEngine;
        if (engine is null) return RejectedPromise("No script engine.");
        var bytes = System.Text.Encoding.UTF8.GetBytes(_text);
        var literal = System.Text.Json.JsonSerializer.Serialize(bytes);
        return engine.Evaluate($"Promise.resolve(new Uint8Array({literal}).buffer)");
    }

    /// <summary>Body mixin: consumes the body and returns a Promise resolving to a
    /// Blob containing the body, typed by the Content-Type header.</summary>
    public JsValue blob()
    {
        if (_bodyUsed) return RejectedPromise("Body has already been consumed.");
        _bodyUsed = true;
        var engine = JsEngine.Instance?.RawEngine;
        if (engine is null) return RejectedPromise("No script engine.");
        var contentType = _headers.get("content-type") ?? "";
        // Strip parameters (charset etc.) — the Blob type is the essence only.
        var semicolon = contentType.IndexOf(';');
        var essence = semicolon >= 0 ? contentType[..semicolon].Trim() : contentType.Trim();
        var blob = new JsBlob(_text, essence);
        engine.SetValue("__lastBlob", blob);
        return engine.Evaluate("Promise.resolve(__lastBlob)");
    }

    /// <summary>Body mixin: consumes the body and returns a Promise resolving to a
    /// FormData parsed from the body (multipart/form-data or application/x-www-form-urlencoded).</summary>
    public JsValue formData()
    {
        if (_bodyUsed) return RejectedPromise("Body has already been consumed.");
        _bodyUsed = true;
        return RejectedPromise("formData() parsing is not yet implemented.");
    }

    private static JsValue ResolvedPromise(string value)
    {
        var engine = JsEngine.Instance?.RawEngine;
        if (engine is null) return JsValue.Undefined;
        var literal = System.Text.Json.JsonSerializer.Serialize(value);
        return engine.Evaluate($"Promise.resolve({literal})");
    }

    private static JsValue RejectedPromise(string message)
    {
        var engine = JsEngine.Instance?.RawEngine;
        if (engine is null) return JsValue.Undefined;
        var literal = System.Text.Json.JsonSerializer.Serialize(message);
        return engine.Evaluate($"Promise.reject(new TypeError({literal}))");
    }
}

/// <summary>
/// The Fetch dependency's <c>Request</c> interface (Fetch §4.3 of the 2014 snapshot):
/// <c>new Request(input, init)</c> where the input is a URL string or another Request, the init
/// overrides any of the request's fields, the [SameObject] <c>headers</c> list, and <c>clone()</c>
/// over an independent copy.
/// </summary>
/// <remarks>
/// Deliberate gaps, in the same spirit as <see cref="JsResponse"/>: there is no
/// <c>ReadableStream</c> (so <c>body</c> is null and <c>bodyUsed</c> is always false), a string body
/// sets <c>Content-Type: text/plain;charset=UTF-8</c> as §4.3 step 8 requires but the bytes are
/// kept as text; and the request guard is not enforced (no forbidden-header filtering, only the
/// forbidden-method check). <c>fetch()</c> keeps its own native path — this class is constructor
/// surface for script that builds requests, not a re-plumbing of the fetch shim.
/// </remarks>
public class JsRequest
{
    private const string ClientReferrer = "about:client";

    public JsRequest() : this(null, null) { }

    public JsRequest(JsValue? input, JsValue? init = null)
    {
        var engine = JsEngine.Instance;
        var baseUrl = engine?.DocumentBaseUrl;

        // §4.3 step 1-3: a Request input is copied, a string input is parsed against the base URL.
        if (input is not null && input.ToObject() is JsRequest source)
        {
            Url = source.Url;
            Method = source.Method;
            Referrer = source.Referrer;
            ReferrerPolicy = source.ReferrerPolicy;
            Mode = source.Mode;
            Credentials = source.Credentials;
            Cache = source.Cache;
            Redirect = source.Redirect;
            Integrity = source.Integrity;
            HasBody = source.HasBody;
            BlobRef = source.BlobRef;
            _headers = source._headers;
        }
        else
        {
            var raw = input is null || input.IsUndefined() ? string.Empty : input.AsString();
            Url = Lite.Network.UrlUtils.Resolve(raw, baseUrl) ?? raw;
            Method = "GET";
            Referrer = ClientReferrer;
            ReferrerPolicy = string.Empty;
            Mode = "cors";
            Credentials = "same-origin";
            Cache = "default";
            Redirect = "follow";
            Integrity = string.Empty;
            _headers = new JsHeaders();
            // File API §6.6: a Request takes a reference to the blob when it receives
            // a blob: URL. url-with-fetch.any.js revokes the object URL after
            // new Request(url) and the fetch must still succeed.
            BlobRef = CaptureBlobRef(Url);
        }

        if (init is null || !init.IsObject()) return;

        var method = init.Get("method");
        if (!method.IsUndefined() && !method.IsNull())
        {
            var text = method.AsString();
            // §4.3: CONNECT, TRACE and TRACK are a TypeError; every other method is normalized.
            var upper = text.ToUpperInvariant();
            if (upper is "CONNECT" or "TRACE" or "TRACK")
                throw new ArgumentException($"Forbidden method: {upper}", "method");
            Method = upper;
        }

        var referrer = init.Get("referrer");
        if (!referrer.IsUndefined() && !referrer.IsNull())
        {
            var text = referrer.AsString();
            Referrer = text.Length == 0 ? string.Empty : text;
        }

        ReferrerPolicy = Text(init, "referrerPolicy", ReferrerPolicy);
        Mode = Text(init, "mode", Mode);
        Credentials = Text(init, "credentials", Credentials);
        Cache = Text(init, "cache", Cache);
        Redirect = Text(init, "redirect", Redirect);
        Integrity = Text(init, "integrity", Integrity);

        var headers = init.Get("headers");
        if (!headers.IsUndefined() && !headers.IsNull())
        {
            // An init replaces the list outright when copied from a Request, and starts empty when
            // the input was a string (§4.3 step 40 for a Request input, step 41 otherwise).
            var replacement = new JsHeaders();
            if (input?.ToObject() is JsRequest)
                foreach (var pair in _headers.Pairs) replacement.append(pair.Key, pair.Value);
            foreach (var pair in new JsHeaders(headers).Pairs) replacement.append(pair.Key, pair.Value);
            _headers = replacement;
        }

        var body = init.Get("body");
        if (!body.IsUndefined() && !body.IsNull())
        {
            // Fetch §4.3 (2014 snapshot): GET/HEAD requests cannot have a body.
            if (Method is "GET" or "HEAD")
                throw new ArgumentException($"{Method} request cannot have a body.", "body");
            BodyText = body.IsString() ? body.AsString() : body.AsString();
            HasBody = true;
            // §4.3 step 8: a string body is text/plain;charset=UTF-8, and the Content-Type header is
            // set only when the caller did not supply one.
            if (!_headers.has("content-type")) _headers.append("content-type", "text/plain;charset=UTF-8");
        }
    }

    /// <summary>A copy constructor for <see cref="clone"/>, which already holds validated state.</summary>
    private JsRequest(JsRequest source)
    {
        Url = source.Url;
        Method = source.Method;
        Referrer = source.Referrer;
        ReferrerPolicy = source.ReferrerPolicy;
        Mode = source.Mode;
        Credentials = source.Credentials;
        Cache = source.Cache;
        Redirect = source.Redirect;
        Integrity = source.Integrity;
        BodyText = source.BodyText;
        HasBody = source.HasBody;
        BlobRef = source.BlobRef;
        _headers = new JsHeaders();
        foreach (var pair in source._headers.Pairs) _headers.append(pair.Key, pair.Value);
    }

    private readonly JsHeaders _headers = new();

    private static string Text(JsValue init, string name, string fallback)
    {
        var value = init.Get(name);
        return value.IsUndefined() || value.IsNull() ? fallback : value.AsString();
    }

    /// <summary>The serialized URL, fragment included (Fetch §4.3's <c>url</c> getter does not
    /// exclude it, unlike <c>Response.url</c>).</summary>
    public string url => Url;
    public string method => Method;
    public JsHeaders headers => _headers;
    public string destination => string.Empty;
    public string referrer => Referrer;
    public string referrerPolicy => ReferrerPolicy;
    public string mode => Mode;
    public string credentials => Credentials;
    public string cache => Cache;
    public string redirect => Redirect;
    public string integrity => Integrity;
    public bool keepalive => false;
    public bool isReloadNavigation => false;
    public bool isHistoryNavigation => false;
    public bool bodyUsed => _bodyUsed;

    /// <summary>No <c>ReadableStream</c> here — null, as for <see cref="JsResponse.body"/>.</summary>
    public object? body => null;

    internal string Url { get; private set; } = string.Empty;
    internal string Method { get; private set; } = "GET";
    internal string Referrer { get; private set; } = ClientReferrer;
    internal string ReferrerPolicy { get; private set; } = string.Empty;
    internal string Mode { get; private set; } = "cors";
    internal string Credentials { get; private set; } = "same-origin";
    internal string Cache { get; private set; } = "default";
    internal string Redirect { get; private set; } = "follow";
    internal string Integrity { get; private set; } = string.Empty;
    internal string BodyText { get; private set; } = string.Empty;
    internal bool HasBody { get; private set; }

    /// <summary>
    /// The blob captured when this Request was constructed from a blob: URL
    /// (File API §6.6). Null for non-blob URLs or revoked URLs. The fetch shim
    /// reads this when passed a Request object (patch request S6-P4).
    /// </summary>
    internal JsBlob? BlobRef { get; private set; }

    /// <summary>Captures the blob for a blob: URL, stripping any fragment.</summary>
    private static JsBlob? CaptureBlobRef(string url)
    {
        if (!url.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)) return null;
        var fragmentIdx = url.IndexOf('#');
        var lookupUrl = fragmentIdx >= 0 ? url[..fragmentIdx] : url;
        BlobUrlRegistry.TryResolve(lookupUrl, out var blob);
        return blob;
    }

    /// <summary>An independent copy: a §4.3 Request clone copies the header list, so mutating one
    /// leaves the other alone. There is no body stream to disturb, so the bodyUsed check cannot
    /// fire here.</summary>
    public JsRequest clone() => new(this);

    // ---- Body mixin (Fetch §5.2 of the 2014 snapshot) ----

    private bool _bodyUsed;

    /// <summary>Body mixin: consumes the body and returns a Promise resolving to the
    /// body's text. Marks the body as used.</summary>
    public JsValue text()
    {
        if (_bodyUsed) return RejectedPromise("Body has already been consumed.");
        _bodyUsed = true;
        return ResolvedPromise(BodyText);
    }

    /// <summary>Body mixin: consumes the body and returns a Promise resolving to the
    /// result of parsing the body as JSON.</summary>
    public JsValue json()
    {
        if (_bodyUsed) return RejectedPromise("Body has already been consumed.");
        _bodyUsed = true;
        var engine = JsEngine.Instance?.RawEngine;
        if (engine is null) return JsValue.Undefined;
        try
        {
            var literal = System.Text.Json.JsonSerializer.Serialize(BodyText);
            return engine.Evaluate($"Promise.resolve(JSON.parse({literal}))");
        }
        catch (Exception ex)
        {
            return RejectedPromise(ex.Message);
        }
    }

    /// <summary>Body mixin: consumes the body and returns a Promise resolving to an
    /// ArrayBuffer containing the body's bytes (UTF-8 encoded).</summary>
    public JsValue arrayBuffer()
    {
        if (_bodyUsed) return RejectedPromise("Body has already been consumed.");
        _bodyUsed = true;
        var engine = JsEngine.Instance?.RawEngine;
        if (engine is null) return JsValue.Undefined;
        var bytes = System.Text.Encoding.UTF8.GetBytes(BodyText);
        var literal = System.Text.Json.JsonSerializer.Serialize(bytes);
        return engine.Evaluate($"Promise.resolve(new Uint8Array({literal}).buffer)");
    }

    /// <summary>Body mixin: consumes the body and returns a Promise resolving to a
    /// Blob containing the body, typed by the Content-Type header.</summary>
    public JsValue blob()
    {
        if (_bodyUsed) return RejectedPromise("Body has already been consumed.");
        _bodyUsed = true;
        var engine = JsEngine.Instance?.RawEngine;
        if (engine is null) return JsValue.Undefined;
        var contentType = _headers.get("content-type") ?? "";
        var semicolon = contentType.IndexOf(';');
        var essence = semicolon >= 0 ? contentType[..semicolon].Trim() : contentType.Trim();
        var blob = new JsBlob(BodyText, essence);
        engine.SetValue("__lastBlob", blob);
        return engine.Evaluate("Promise.resolve(__lastBlob)");
    }

    /// <summary>Body mixin: consumes the body and returns a Promise resolving to a
    /// FormData parsed from the body.</summary>
    public JsValue formData()
    {
        if (_bodyUsed) return RejectedPromise("Body has already been consumed.");
        _bodyUsed = true;
        return RejectedPromise("formData() parsing is not yet implemented.");
    }

    private static JsValue ResolvedPromise(string value)
    {
        var engine = JsEngine.Instance?.RawEngine;
        if (engine is null) return JsValue.Undefined;
        var literal = System.Text.Json.JsonSerializer.Serialize(value);
        return engine.Evaluate($"Promise.resolve({literal})");
    }

    private static JsValue RejectedPromise(string message)
    {
        var engine = JsEngine.Instance?.RawEngine;
        if (engine is null) return JsValue.Undefined;
        var literal = System.Text.Json.JsonSerializer.Serialize(message);
        return engine.Evaluate($"Promise.reject(new TypeError({literal}))");
    }
}
