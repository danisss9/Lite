namespace Lite.Scripting.Dom;

/// <summary>
/// WHATWG URL, backed by mutable component fields (System.Uri is immutable, and the spec
/// requires settable properties). Parsing leans on System.Uri for the authority form; a
/// non-special scheme without "//" (data:, mailto:, javascript:) is an opaque path and is
/// split directly from the input string, because System.Uri would mistake the path for an
/// authority. <see cref="searchParams"/> is live-linked back to <see cref="search"/>.
/// </summary>
public class JsUrl
{
    private string _scheme = "";
    private string _username = "";
    private string _password = "";
    private string _host = "";
    private int? _port;
    private string _path = "";
    private string _query = "";     // without leading '?'
    private string _fragment = "";  // without leading '#'
    private bool _hasAuthority;

    private JsUrlSearchParams? _searchParams;

    public JsUrl(string url) : this(url, null) { }

    public JsUrl(string url, string? @base)
    {
        string resolved;
        if (@base is not null)
        {
            if (!Uri.TryCreate(new Uri(@base, UriKind.Absolute), url, out var uri))
                throw new InvalidOperationException($"Invalid URL: {url}");
            resolved = uri.ToString();
        }
        else
        {
            resolved = url;
        }
        ParseFromString(resolved);
    }

    /// <summary>
    /// WHATWG URL §4.2: the special schemes always parse with an authority. A non-special
    /// scheme parses an authority only when "//" follows the scheme colon; without it the
    /// remainder is an opaque path (cannot-be-a-base-URL) and System.Uri must not be
    /// consulted — it would read "mailto:foo@example.com" as host "foo@example.com".
    /// </summary>
    private static bool IsSpecialScheme(string scheme) =>
        scheme is "ftp" or "file" or "http" or "https" or "ws" or "wss";

    private void ParseFromString(string url)
    {
        var colon = url.IndexOf(':');
        if (colon <= 0)
            throw new InvalidOperationException($"Invalid URL: {url}");
        _scheme = url[..colon].ToLowerInvariant();
        var rest = url[(colon + 1)..];

        if (IsSpecialScheme(_scheme) || rest.StartsWith("//", StringComparison.Ordinal))
        {
            // Authority form: System.Uri parses host/port/userinfo correctly here.
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
                throw new InvalidOperationException($"Invalid URL: {url}");
            LoadFrom(uri);
            _hasAuthority = true;
            return;
        }

        // Opaque path: split the remainder into path, query, fragment directly.
        _hasAuthority = false;
        _username = ""; _password = ""; _host = ""; _port = null;

        var fragmentIdx = rest.IndexOf('#');
        var withoutFragment = fragmentIdx >= 0 ? rest[..fragmentIdx] : rest;
        _fragment = fragmentIdx >= 0 ? rest[(fragmentIdx + 1)..] : "";

        var queryIdx = withoutFragment.IndexOf('?');
        _path = queryIdx >= 0 ? withoutFragment[..queryIdx] : withoutFragment;
        _query = queryIdx >= 0 ? withoutFragment[(queryIdx + 1)..] : "";
    }

    private void LoadFrom(Uri uri)
    {
        _scheme = uri.Scheme;
        _host = uri.Host;
        _port = uri.IsDefaultPort || uri.Port < 0 ? null : uri.Port;
        var path = string.IsNullOrEmpty(uri.AbsolutePath) ? "" : uri.AbsolutePath;
        // System.Uri on Windows returns "C:/path" (no leading slash) for file:///C:/path;
        // the authority form always serialises the path with its leading slash.
        if (path.Length > 0 && !path.StartsWith('/')) path = "/" + path;
        _path = path;
        _query = uri.Query.StartsWith('?') ? uri.Query[1..] : uri.Query;
        _fragment = uri.Fragment.StartsWith('#') ? uri.Fragment[1..] : uri.Fragment;
        var userInfo = uri.UserInfo;
        if (!string.IsNullOrEmpty(userInfo))
        {
            var colon = userInfo.IndexOf(':');
            if (colon < 0) { _username = userInfo; _password = ""; }
            else { _username = userInfo[..colon]; _password = userInfo[(colon + 1)..]; }
        }
    }

    // ---- components ----
    public string protocol
    {
        get => _scheme + ":";
        set => _scheme = value.TrimEnd(':');
    }

    public string username { get => _username; set => _username = value; }
    public string password { get => _password; set => _password = value; }

    public string hostname { get => _host; set => _host = value; }

    public string host
    {
        get => _port is { } p ? $"{_host}:{p}" : _host;
        set
        {
            var colon = value.LastIndexOf(':');
            if (colon >= 0 && int.TryParse(value[(colon + 1)..], out var p))
            {
                _host = value[..colon];
                _port = p;
            }
            else { _host = value; _port = null; }
        }
    }

    public string port
    {
        get => _port?.ToString() ?? "";
        set => _port = int.TryParse(value, out var p) ? p : null;
    }

    public string pathname
    {
        get => _path;
        set => _path = value.StartsWith('/') || value.Length == 0 ? value : "/" + value;
    }

    public string search
    {
        get => string.IsNullOrEmpty(_query) ? "" : "?" + _query;
        set
        {
            _query = value.StartsWith('?') ? value[1..] : value;
            _searchParams?.Parse(_query);
        }
    }

    public string hash
    {
        get => string.IsNullOrEmpty(_fragment) ? "" : "#" + _fragment;
        set => _fragment = value.StartsWith('#') ? value[1..] : value;
    }

    public string origin
    {
        get
        {
            if (string.IsNullOrEmpty(_host)) return "null";
            return _port is { } p ? $"{_scheme}://{_host}:{p}" : $"{_scheme}://{_host}";
        }
    }

    public string href
    {
        get => BuildHref();
        set => ParseFromString(value);
    }

    /// <summary>Live URLSearchParams view of the query; mutating it updates <see cref="search"/>.</summary>
    public JsUrlSearchParams searchParams
    {
        get
        {
            if (_searchParams is null)
            {
                _searchParams = new JsUrlSearchParams(_query);
                _searchParams.OnChange = sp => _query = sp.ToString();
            }
            return _searchParams;
        }
    }

    /// <summary>
    /// WHATWG URL §4.4 serialisation. The "//" authority introducer is emitted only when
    /// the URL has an authority component — tracked at parse time in
    /// <see cref="_hasAuthority"/>, not inferred from the host field, because System.Uri
    /// fills Host for inputs WHATWG treats as opaque paths.
    /// </summary>
    private string BuildHref()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(_scheme).Append(':');
        if (_hasAuthority)
        {
            sb.Append("//");
            if (!string.IsNullOrEmpty(_username))
            {
                sb.Append(_username);
                if (!string.IsNullOrEmpty(_password)) sb.Append(':').Append(_password);
                sb.Append('@');
            }
            sb.Append(_host);
            if (_port is { } p) sb.Append(':').Append(p);
            sb.Append(_path.Length == 0 ? "/" : _path);
        }
        else
        {
            // Opaque path: emit verbatim, no leading slash added.
            sb.Append(_path);
        }
        sb.Append(search);
        sb.Append(hash);
        return sb.ToString();
    }

    public override string ToString() => BuildHref();
    public string toString() => BuildHref();
    public string toJSON() => BuildHref();
}
