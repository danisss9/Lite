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
    }

    /// <summary>JS signature: __nativeFetch(url, options, callback).</summary>
    internal static void Native(JsEngine engine, string url, JsValue options, JsValue callback)
    {
        var method = "GET";
        var credentials = "same-origin";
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
        }

        var baseUrl = engine.DocumentBaseUrl;
        System.Threading.Tasks.Task.Run(() =>
        {
            var result = Execute(url, method, requestBody, baseUrl, engine.DocumentState.Session,
                engine.DocumentState.Address, credentials);
            // Hop back to the UI thread before touching QuickJS.
            engine.EnqueueMacrotask(() =>
            {
                try { engine.RawEngine.Invoke(callback, JsValue.FromObject(engine.RawEngine, result)); }
                catch (Exception ex) { Console.WriteLine($"[fetch callback] {ex.Message}"); }
            });
        });
    }

    private static FetchResult Execute(string url, string method, string? body, string? baseUrl,
        Lite.Network.BrowserSession? session, string documentUrl, string credentials)
    {
        try
        {
            if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                return FromDataUri(url);

            var resolved = ResolveUrl(url, baseUrl);
            var target = new Uri(resolved);
            var source = new Uri(documentUrl);
            var crossOrigin = target.GetLeftPart(UriPartial.Authority) != source.GetLeftPart(UriPartial.Authority);
            using var request = new HttpRequestMessage(new HttpMethod(method), resolved);
            if (crossOrigin) request.Headers.TryAddWithoutValidation("Origin", source.GetLeftPart(UriPartial.Authority));
            if (body is not null)
                request.Content = new StringContent(body);

            session ??= new Lite.Network.BrowserSession();
            var sendCookies = credentials == "include" || credentials != "omit" && !crossOrigin;
            using var response = (sendCookies ? session.Client : session.NoCookieClient).Send(request);
            if (crossOrigin)
            {
                var origin = source.GetLeftPart(UriPartial.Authority);
                var allowed = response.Headers.TryGetValues("Access-Control-Allow-Origin", out var origins)
                    && origins.Any(value => value == origin || value == "*" && !sendCookies);
                if (!allowed) return new FetchResult { error = "Cross-origin response failed CORS" };
            }
            var text = response.Content.ReadAsStringAsync().Result;
            return new FetchResult
            {
                ok = (int)response.StatusCode is >= 200 and < 300,
                status = (int)response.StatusCode,
                statusText = response.ReasonPhrase ?? "",
                body = text,
            };
        }
        catch (Exception ex)
        {
            return new FetchResult { error = ex.Message, status = 0, ok = false };
        }
    }

    private static FetchResult FromDataUri(string dataUri)
    {
        if (!Lite.Network.DataUri.TryDecodeText(dataUri, out var text, out _))
            return new FetchResult { error = "malformed data URI" };
        return new FetchResult { ok = true, status = 200, statusText = "OK", body = text };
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

    public string type => "default";
    public string url => string.Empty;
    public bool ok => _status is >= 200 and <= 299;
    public int status => _status;
    public string statusText => _statusText;
    public JsHeaders headers => _headers;
    public bool redirected => false;
    public bool bodyUsed => false;

    /// <summary>No <c>ReadableStream</c> in this engine — and null is also the spec's default for
    /// <c>new Response()</c>, which is what the reviewed page asserts.</summary>
    public object? body => null;

    /// <summary>A response over the same status/statusText/headers with the body already read; the
    /// headers are copied, so mutating the clone's list does not touch the original's.</summary>
    public JsResponse clone()
    {
        var copy = new JsResponse(_status, _statusText, _text);
        foreach (var pair in _headers.Pairs) copy._headers.append(pair.Key, pair.Value);
        return copy;
    }

    public string text() => _text;

    public object? json()
    {
        if (JsEngine.Instance?.RawEngine is not { } engine) return null;
        var literal = System.Text.Json.JsonSerializer.Serialize(_text);
        return engine.Evaluate($"JSON.parse({literal})").ToObject();
    }
}
