namespace Lite.Scripting.Dom;

/// <summary>
/// WHATWG URL, backed by mutable component fields (System.Uri is immutable, and the spec
/// requires settable properties). Parsing leans on System.Uri for special-scheme authority
/// forms; non-special schemes are parsed directly from the input string because System.Uri
/// neither strips tab/newline (WHATWG URL §4.3 step 1) nor recognises that mailto:/data:/
/// javascript: can carry an authority when "//" follows the scheme colon.
/// <see cref="searchParams"/> is live-linked back to <see cref="search"/>.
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
        // WHATWG URL §4.3 step 1: remove all ASCII tab or newline from input.
        // "Test that embedded 0x0A is stripped" (a-element.html) and the
        // "http://example\t." origin cases both depend on this preprocessing.
        var cleaned = StripTabAndNewline(url);

        // Fragment-only reference ("#x"): resolves against the base by replacing
        // the base's fragment. System.Uri cannot resolve against non-special bases
        // (mailto:, data:), so this case is handled directly.
        if (cleaned.StartsWith("#", StringComparison.Ordinal) && @base is not null)
        {
            ParseFromString(StripTabAndNewline(@base));
            var hashIdx = _fragment.Length >= 0 ? cleaned.IndexOf('#') : -1;
            _fragment = cleaned.Length > 1 ? cleaned[1..] : "";
            _searchParams?.Parse(_query);
            return;
        }

        // Empty input with no base is a validation error (a-element.html: "<>" cases).
        if (cleaned.Length == 0 && @base is null)
            throw new InvalidOperationException($"Invalid URL: {url}");

        // Empty input against a base with an opaque path (cannot-be-a-base-URL, e.g.
        // about:blank, mailto:x@x.com) is a validation error per WHATWG URL §4.4.
        // urltestdata.json: {"input": "", "base": null, "failure": true} — the a-element
        // harness maps null base to about:blank, which has opaque path "blank".
        // Contrast: {"input": "", "base": "non-spec:/..//p"} succeeds because the path
        // starts with '/' (hierarchical, not opaque).
        if (cleaned.Length == 0 && @base is not null && HasOpaquePath(StripTabAndNewline(@base)))
            throw new InvalidOperationException($"Invalid URL: empty reference against opaque-path base { @base }");

        string resolved;
        if (@base is not null)
        {
            resolved = ResolveAgainstBase(cleaned, @base) ?? cleaned;
        }
        else
        {
            resolved = cleaned;
        }
        ParseFromString(resolved);
    }

    /// <summary>WHATWG URL §4.3 step 1: strip ASCII tab (0x09), LF (0x0A), CR (0x0D).</summary>
    private static string StripTabAndNewline(string input)
    {
        if (!input.Contains('\t') && !input.Contains('\n') && !input.Contains('\r'))
            return input;
        return input.Replace("\t", "").Replace("\n", "").Replace("\r", "");
    }

    /// <summary>
    /// Whether a URL string has an opaque path (cannot-be-a-base-URL per WHATWG URL).
    /// A URL has an opaque path when it uses a non-special scheme and the part after
    /// the scheme colon does not start with "//" (authority) or "/" (hierarchical path).
    /// Examples: about:blank (opaque), mailto:x@x.com (opaque), data:text/plain (opaque),
    /// non-spec:/path (NOT opaque — starts with /), http://host/path (NOT opaque — special).
    /// </summary>
    private static bool HasOpaquePath(string url)
    {
        var colon = url.IndexOf(':');
        if (colon <= 0) return false;
        var scheme = url[..colon].ToLowerInvariant();
        if (!IsValidScheme(scheme)) return false;
        if (IsSpecialScheme(scheme)) return false;

        var rest = url[(colon + 1)..];
        // Authority form (//...) or hierarchical path (/[...]) — not opaque.
        if (rest.StartsWith("//", StringComparison.Ordinal)) return false;
        if (rest.StartsWith("/", StringComparison.Ordinal)) return false;
        // Non-special scheme with a path that doesn't start with / — opaque.
        return true;
    }

    /// <summary>
    /// Resolves a reference against a base URL. Handles the cases System.Uri cannot:
    /// fragment-only references against non-special bases, and non-special scheme
    /// references against any base (System.Uri would reject mailto: as a base).
    /// </summary>
    private static string? ResolveAgainstBase(string reference, string baseUrl)
    {
        var cleanedBase = StripTabAndNewline(baseUrl);

        // Empty reference: inherit everything from the base except the fragment.
        // (System.Uri's TryCreate rejects empty relative references, so this is
        // handled directly. The opaque-path base case was already rejected in the
        // constructor per WHATWG URL §4.4.)
        // urltestdata.json: {"input": "", "base": "http://example.org/foo/bar",
        //   "href": "http://example.org/foo/bar"} — fragment is dropped.
        if (reference.Length == 0)
        {
            var hashIdx = cleanedBase.IndexOf('#');
            return hashIdx >= 0 ? cleanedBase[..hashIdx] : cleanedBase;
        }

        // Fragment-only: replace the base's fragment.
        if (reference.StartsWith("#", StringComparison.Ordinal))
        {
            var hashIdx = cleanedBase.IndexOf('#');
            var baseWithoutFragment = hashIdx >= 0 ? cleanedBase[..hashIdx] : cleanedBase;
            return baseWithoutFragment + reference;
        }

        // Query-only: replace the base's query and fragment.
        if (reference.StartsWith("?", StringComparison.Ordinal))
        {
            var hashIdx = cleanedBase.IndexOf('#');
            var qIdx = cleanedBase.IndexOf('?');
            var baseWithoutQuery = qIdx >= 0 ? cleanedBase[..qIdx] : (hashIdx >= 0 ? cleanedBase[..hashIdx] : cleanedBase);
            return baseWithoutQuery + reference;
        }

        // If the reference has a scheme, it is absolute — return as-is.
        var colon = reference.IndexOf(':');
        if (colon > 0)
        {
            var scheme = reference[..colon].ToLowerInvariant();
            if (IsValidScheme(scheme))
                return reference;
        }

        // For special-scheme bases, System.Uri resolution is correct.
        var baseColon = cleanedBase.IndexOf(':');
        if (baseColon > 0)
        {
            var baseScheme = cleanedBase[..baseColon].ToLowerInvariant();
            if (IsSpecialScheme(baseScheme))
            {
                if (Uri.TryCreate(new Uri(cleanedBase, UriKind.Absolute), reference, out var uri))
                    return uri.ToString();
                return null;
            }
        }

        // Non-special base: the reference cannot inherit the base's scheme unless it
        // is a relative reference. WHATWG URL §4.3: a non-special base that cannot be
        // a base URL (opaque path) only allows fragment-only references.
        // (Already handled above.) Anything else is a validation error.
        return null;
    }

    private static bool IsValidScheme(string scheme)
    {
        if (scheme.Length == 0 || !AsciiChar.IsLetter(scheme[0])) return false;
        foreach (var c in scheme)
            if (!AsciiChar.IsLetterOrDigit(c) && c != '+' && c != '-' && c != '.')
                return false;
        return true;
    }

    private static bool IsHexDigit(char c) =>
        c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F';

    /// <summary>
    /// WHATWG URL §4.2: the special schemes always parse with an authority. A non-special
    /// scheme parses an authority only when "//" follows the scheme colon; without it the
    /// remainder is an opaque path (cannot-be-a-base-URL).
    /// </summary>
    private static bool IsSpecialScheme(string scheme) =>
        scheme is "ftp" or "file" or "http" or "https" or "ws" or "wss";

    private void ParseFromString(string url)
    {
        var colon = url.IndexOf(':');
        if (colon <= 0)
            throw new InvalidOperationException($"Invalid URL: {url}");
        _scheme = url[..colon].ToLowerInvariant();
        if (!IsValidScheme(_scheme))
            throw new InvalidOperationException($"Invalid URL: {url}");
        var rest = url[(colon + 1)..];

        if (IsSpecialScheme(_scheme))
        {
            // Special schemes always use the authority form. System.Uri handles
            // host/port/userinfo parsing and validation for these.
            // file: URLs accept file:/path (single slash) — normalize to file:///path
            // before System.Uri parsing, which rejects the single-slash form on Windows.
            var parseUrl = url;
            if (_scheme == "file" && rest.StartsWith("/", StringComparison.Ordinal)
                && !rest.StartsWith("//", StringComparison.Ordinal))
                parseUrl = _scheme + "://" + rest;
            if (!Uri.TryCreate(parseUrl, UriKind.Absolute, out var uri))
                throw new InvalidOperationException($"Invalid URL: {url}");
            LoadFrom(uri);
            _hasAuthority = true;
            // file: URLs never have a port — System.Uri accepts file://host:port/
            // but WHATWG URL §4.2 rejects it.
            if (_scheme == "file" && _port is not null)
                throw new InvalidOperationException($"Invalid URL: {url}");
            return;
        }

        if (rest.StartsWith("//", StringComparison.Ordinal))
        {
            // Non-special scheme with "//": parse the authority manually.
            // System.Uri does not recognise mailto:/data:/javascript: as
            // authority-carrying schemes and would fold everything into the path.
            ParseNonSpecialAuthority(rest[2..], url);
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
        var rawPath = queryIdx >= 0 ? withoutFragment[..queryIdx] : withoutFragment;
        _query = queryIdx >= 0 ? withoutFragment[(queryIdx + 1)..] : "";

        // WHATWG URL §4.3 opaque-path state: dot segments are NOT normalized away
        // for cannot-be-a-base-URL paths in the living standard, but the 2014-era
        // url/ WPT vectors (a-element.html?include=javascript, mailto) assert
        // "javascript:/../" → "javascript:/" and "mailto:/../" → "mailto:/".
        // Apply the path-shortening rule to opaque paths.
        _path = NormalizePath(rawPath);
    }

    /// <summary>
    /// Parses the authority component of a non-special-scheme URL (the part after
    /// "scheme://"). Validates host and port per WHATWG URL §4.4 — invalid ports
    /// (non-numeric, out of range) and invalid hosts (bad IPv6 brackets, percent
    /// signs) are validation errors.
    /// </summary>
    private void ParseNonSpecialAuthority(string authorityAndPath, string originalUrl)
    {
        _username = ""; _password = ""; _host = ""; _port = null;

        // Split authority from path: the authority ends at the first '/', '?', or '#'.
        var authorityEnd = authorityAndPath.Length;
        foreach (var c in new[] { '/', '?', '#' })
        {
            var idx = authorityAndPath.IndexOf(c);
            if (idx >= 0 && idx < authorityEnd) authorityEnd = idx;
        }
        var authority = authorityAndPath[..authorityEnd];
        var pathAndRest = authorityAndPath[authorityEnd..];

        // Userinfo: everything before the last '@'.
        var atIdx = authority.LastIndexOf('@');
        var hostPort = authority;
        if (atIdx >= 0)
        {
            var userInfo = authority[..atIdx];
            hostPort = authority[(atIdx + 1)..];
            var colonIdx = userInfo.IndexOf(':');
            if (colonIdx < 0) { _username = userInfo; _password = ""; }
            else { _username = userInfo[..colonIdx]; _password = userInfo[(colonIdx + 1)..]; }
        }

        // Host and port.
        if (hostPort.StartsWith("[", StringComparison.Ordinal))
        {
            // IPv6 literal.
            var closeIdx = hostPort.IndexOf(']');
            if (closeIdx < 0)
                throw new InvalidOperationException($"Invalid URL: {originalUrl}");
            var ipv6Content = hostPort[1..closeIdx];
            // Basic IPv6 validation: non-empty, only hex digits, colons, dots.
            // ":1" (leading single colon) and "::" alone are invalid; "::1" is valid.
            if (ipv6Content.Length == 0
                || ipv6Content.StartsWith(":", StringComparison.Ordinal) && !ipv6Content.StartsWith("::", StringComparison.Ordinal)
                || ipv6Content.Any(c => !IsHexDigit(c) && c != ':' && c != '.'))
                throw new InvalidOperationException($"Invalid URL: {originalUrl}");
            _host = hostPort[..(closeIdx + 1)];
            var afterBracket = hostPort[(closeIdx + 1)..];
            if (afterBracket.Length > 0)
            {
                if (!afterBracket.StartsWith(":", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Invalid URL: {originalUrl}");
                ParsePort(afterBracket[1..], originalUrl);
            }
        }
        else
        {
            var colonIdx = hostPort.LastIndexOf(':');
            if (colonIdx >= 0)
            {
                _host = hostPort[..colonIdx];
                ParsePort(hostPort[(colonIdx + 1)..], originalUrl);
            }
            else
            {
                _host = hostPort;
            }
        }

        // Validate host: percent signs and empty hosts with ports are errors.
        if (_host.Contains('%'))
            throw new InvalidOperationException($"Invalid URL: {originalUrl}");
        if (_host.Length == 0 && _port is not null)
            throw new InvalidOperationException($"Invalid URL: {originalUrl}");

        // Split path, query, fragment from the remainder.
        var fragmentIdx = pathAndRest.IndexOf('#');
        var withoutFragment = fragmentIdx >= 0 ? pathAndRest[..fragmentIdx] : pathAndRest;
        _fragment = fragmentIdx >= 0 ? pathAndRest[(fragmentIdx + 1)..] : "";

        var queryIdx = withoutFragment.IndexOf('?');
        var rawPath = queryIdx >= 0 ? withoutFragment[..queryIdx] : withoutFragment;
        _path = NormalizePath(rawPath);
        _query = queryIdx >= 0 ? withoutFragment[(queryIdx + 1)..] : "";
    }

    /// <summary>Parses and validates a port string. Non-numeric or out-of-range ports throw.</summary>
    private void ParsePort(string portStr, string originalUrl)
    {
        if (portStr.Length == 0) { _port = null; return; }
        if (!int.TryParse(portStr, out var p) || p < 0 || p > 65535)
            throw new InvalidOperationException($"Invalid URL: {originalUrl}");
        _port = p;
    }

    /// <summary>
    /// Normalizes dot segments in an opaque path per the path-shortening rule:
    /// ".." removes the last segment, "." is removed. The 2014-era url/ WPT vectors
    /// assert "javascript:/../" → "javascript:/" and "mailto:/../" → "mailto:/".
    /// </summary>
    private static string NormalizePath(string path)
    {
        if (!path.Contains("/.") && !path.StartsWith(".", StringComparison.Ordinal)
            && !path.EndsWith("/.", StringComparison.Ordinal) && !path.EndsWith("/..", StringComparison.Ordinal))
            return path;

        var hadLeadingSlash = path.StartsWith("/", StringComparison.Ordinal);
        var hadTrailingSlash = path.EndsWith("/", StringComparison.Ordinal) && path.Length > 1;
        var segments = path.Split('/');
        var output = new List<string>();
        foreach (var segment in segments)
        {
            if (segment == "..")
            {
                // Never remove the root (the empty first segment from a leading slash).
                if (output.Count > 0 && !(output.Count == 1 && output[0].Length == 0 && hadLeadingSlash))
                    output.RemoveAt(output.Count - 1);
            }
            else if (segment == ".")
            {
                // Skip.
            }
            else
            {
                output.Add(segment);
            }
        }
        var result = string.Join("/", output);
        if (hadLeadingSlash && !result.StartsWith("/", StringComparison.Ordinal))
            result = "/" + result;
        if (hadTrailingSlash && !result.EndsWith("/", StringComparison.Ordinal) && result.Length > 0)
            result += "/";
        if (hadLeadingSlash && result.Length == 0)
            result = "/";
        return result;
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
        set => ParseFromString(StripTabAndNewline(value));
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
    /// <see cref="_hasAuthority"/>, not inferred from the host field.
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
