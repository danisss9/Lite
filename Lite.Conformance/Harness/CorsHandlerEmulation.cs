using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http;

namespace Lite.Conformance.Harness;

/// <summary>
/// Emulation of the WPT python handlers the reviewed cors/ and fetch/ corpus addresses.
/// wptserve executes these as Python; the .NET harness cannot, so each handler is
/// translated here faithfully from its upstream source. A handler this class does not
/// emulate still 404s (the catch-all .py middleware in ConformanceServer), so a case
/// fails on a missing response rather than a wrong one.
///
/// Patch request S6-1: the middleware registration in ConformanceServer.Start is the
/// only edit to an existing shared file; this class is entirely new.
/// </summary>
internal static class CorsHandlerEmulation
{
    /// <summary>
    /// Server-side key/value stash replacing wptserve's <c>request.server.stash</c>.
    /// The preflight handlers use it to record that a preflight occurred and to let the
    /// test later check that record by token.
    /// </summary>
    private static readonly ConcurrentDictionary<string, object?> Stash = new(StringComparer.Ordinal);

    /// <summary>
    /// Attempts to emulate the python handler at the request path. Returns true when the
    /// request was handled (the response is complete); false to fall through to the next
    /// middleware (which 404s any other .py path).
    /// </summary>
    internal static bool TryHandle(HttpContext ctx)
    {
        var path = ctx.Request.Path.Value ?? "";
        if (!path.EndsWith(".py", StringComparison.OrdinalIgnoreCase)) return false;

        if (path.EndsWith("/cors/resources/cors-makeheader.py", StringComparison.OrdinalIgnoreCase))
        { HandleMakeHeader(ctx); return true; }
        if (path.EndsWith("/cors/resources/cors-cookie.py", StringComparison.OrdinalIgnoreCase))
        { HandleCookie(ctx); return true; }
        if (path.EndsWith("/cors/resources/preflight.py", StringComparison.OrdinalIgnoreCase))
        { HandlePreflight(ctx); return true; }
        if (path.EndsWith("/cors/resources/status.py", StringComparison.OrdinalIgnoreCase))
        { HandleStatus(ctx); return true; }
        if (path.EndsWith("/cors/resources/304.py", StringComparison.OrdinalIgnoreCase))
        { Handle304(ctx); return true; }
        if (path.EndsWith("/fetch/http-cache/resources/securedimage.py", StringComparison.OrdinalIgnoreCase))
        { HandleSecuredImage(ctx); return true; }
        return false;
    }

    private static string Query(HttpContext ctx, string key, string fallback = "") =>
        ctx.Request.Query.TryGetValue(key, out var v) && v.Count > 0 ? v[0]! : fallback;

    private static bool HasQuery(HttpContext ctx, string key) =>
        ctx.Request.Query.ContainsKey(key);

    private static string Header(HttpContext ctx, string name, string fallback = "") =>
        ctx.Request.Headers.TryGetValue(name, out var v) && v.Count > 0 ? v[0]! : fallback;

    // ---- cors-makeheader.py ----
    private static void HandleMakeHeader(HttpContext ctx)
    {
        var origin = HasQuery(ctx, "origin") ? Query(ctx, "origin") : Header(ctx, "Origin", "none");

        // Token check: the test stashed a value earlier and now reads it back.
        if (HasQuery(ctx, "check"))
        {
            var token = Query(ctx, "token");
            var value = Stash.TryRemove(token, out var v) ? v : null;
            if (value is not null && Query(ctx, "check") == "keep")
                Stash[token] = value;
            ctx.Response.ContentType = "text/plain";
            ctx.Response.WriteAsync(value is not null ? "1" : "0");
            return;
        }

        if (origin != "none")
            ctx.Response.Headers["Access-Control-Allow-Origin"] = origin;
        if (HasQuery(ctx, "origin2"))
            ctx.Response.Headers.Append("Access-Control-Allow-Origin", Query(ctx, "origin2"));
        if (HasQuery(ctx, "headers"))
            ctx.Response.Headers["Access-Control-Allow-Headers"] = Query(ctx, "headers");
        if (HasQuery(ctx, "credentials"))
            ctx.Response.Headers["Access-Control-Allow-Credentials"] = Query(ctx, "credentials");
        if (HasQuery(ctx, "methods"))
            ctx.Response.Headers["Access-Control-Allow-Methods"] = Query(ctx, "methods");

        int? code = int.TryParse(Query(ctx, "code"), out var c) ? c : null;
        if (ctx.Request.Method == "OPTIONS")
        {
            if (HasQuery(ctx, "preflight") && int.TryParse(Query(ctx, "preflight"), out var pf))
                code = pf;
            if (HasQuery(ctx, "token"))
                Stash[Query(ctx, "token")] = true;
        }

        if (HasQuery(ctx, "location"))
        {
            ctx.Response.Headers["Location"] = Query(ctx, "location");
            code ??= 302;
        }

        if (code is { } statusCode)
            ctx.Response.StatusCode = statusCode;
        ctx.Response.ContentType = "text/plain";
        ctx.Response.WriteAsync(Query(ctx, "body", "(" + origin + ")"));
    }

    // ---- cors-cookie.py ----
    private static void HandleCookie(HttpContext ctx)
    {
        var origin = HasQuery(ctx, "origin") ? Query(ctx, "origin") : Header(ctx, "Origin");
        var credentials = Query(ctx, "credentials", "true");

        ctx.Response.ContentType = "text/plain";
        if (origin != "none")
            ctx.Response.Headers["Access-Control-Allow-Origin"] = origin;
        if (credentials != "none")
            ctx.Response.Headers["Access-Control-Allow-Credentials"] = credentials;

        var ident = Query(ctx, "ident", "test");
        if (ctx.Request.Cookies.TryGetValue(ident, out var cookieValue))
        {
            ctx.Response.Cookies.Delete(ident);
            ctx.Response.WriteAsync(cookieValue);
        }
        else
        {
            ctx.Response.Cookies.Append(ident, "COOKIE");
            ctx.Response.WriteAsync("NO_COOKIE");
        }
    }

    // ---- preflight.py ----
    private static void HandlePreflight(HttpContext ctx)
    {
        ctx.Response.ContentType = "text/plain";

        if (HasQuery(ctx, "check"))
        {
            var token = Query(ctx, "token");
            var value = Stash.TryRemove(token, out var v) ? v : null;
            if (value is not null && Query(ctx, "check") == "keep")
                Stash[token] = value;
            ctx.Response.WriteAsync(value is not null ? "1" : "0");
            return;
        }

        if (ctx.Request.Method == "OPTIONS")
        {
            var acrm = Header(ctx, "Access-Control-Request-Method");
            if (string.IsNullOrEmpty(acrm))
            {
                ctx.Response.StatusCode = 400;
                ctx.Response.WriteAsync("ERROR: No access-control-request-method in preflight!");
                return;
            }
            ctx.Response.Headers["Access-Control-Allow-Methods"] = acrm;
            if (HasQuery(ctx, "max_age"))
                ctx.Response.Headers["Access-Control-Max-Age"] = Query(ctx, "max_age");
            if (HasQuery(ctx, "token"))
                Stash[Query(ctx, "token")] = 1;
        }

        ctx.Response.Headers["Access-Control-Allow-Origin"] = "*";
        ctx.Response.Headers["Access-Control-Allow-Headers"] = "x-print";
        ctx.Response.WriteAsync(Header(ctx, "x-print", "NO"));
    }

    // ---- status.py ----
    private static void HandleStatus(HttpContext ctx)
    {
        ctx.Response.Headers["Access-Control-Allow-Origin"] = Header(ctx, "Origin");
        ctx.Response.Headers["Access-Control-Expose-Headers"] = "X-Request-Method";

        if (ctx.Request.Method == "OPTIONS")
            ctx.Response.Headers["Access-Control-Allow-Methods"] = "GET, CHICKEN, HEAD, POST, PUT";
        if (HasQuery(ctx, "headers"))
            ctx.Response.Headers["Access-Control-Allow-Headers"] = Query(ctx, "headers");

        ctx.Response.Headers["X-Request-Method"] = ctx.Request.Method;
        ctx.Response.Headers["X-A-C-Request-Method"] = Header(ctx, "Access-Control-Request-Method");

        var code = int.TryParse(Query(ctx, "code"), out var c) ? c : 200;
        if (ctx.Request.Method == "OPTIONS" && HasQuery(ctx, "preflight") &&
            int.TryParse(Query(ctx, "preflight"), out var pf))
            code = pf;

        ctx.Response.StatusCode = code;
        ctx.Response.ContentType = "text/plain";
        ctx.Response.WriteAsync(Query(ctx, "text", "OMG"));
    }

    // ---- 304.py ----
    private const string Etag304 = "abcdef";
    private const string StateHeader = "content-language";

    private static void Handle304(HttpContext ctx)
    {
        var rawReqNum = Header(ctx, StateHeader);
        if (string.IsNullOrEmpty(rawReqNum) || !int.TryParse(rawReqNum, out var reqNum) || reqNum > 8)
        {
            ctx.Response.StatusCode = 299;
            ctx.Response.ContentType = "text/plain";
            ctx.Response.Headers["Access-Control-Allow-Origin"] = "*";
            ctx.Response.Headers["Access-Control-Expose-Headers"] = StateHeader;
            ctx.Response.Headers["Cache-Control"] = "no-store";
            ctx.Response.WriteAsync(string.IsNullOrEmpty(rawReqNum)
                ? "no req_num header in request"
                : $"req_num {rawReqNum} out of range");
            return;
        }

        ctx.Response.Headers["Access-Control-Expose-Headers"] = StateHeader;
        ctx.Response.Headers[StateHeader] = reqNum.ToString();
        ctx.Response.Headers["A"] = reqNum.ToString();
        ctx.Response.Headers["B"] = reqNum.ToString();
        ctx.Response.Headers["Access-Control-Allow-Origin"] = "*";
        ctx.Response.Headers["ETag"] = Etag304;

        var inm = Header(ctx, "If-None-Match");
        if (inm.Contains(Etag304, StringComparison.Ordinal))
        {
            ctx.Response.StatusCode = 304;
            return;
        }
        ctx.Response.ContentType = "text/plain";
        ctx.Response.WriteAsync($"request {reqNum}");
    }

    // ---- fetch/http-cache/resources/securedimage.py ----
    private static void HandleSecuredImage(HttpContext ctx)
    {
        var expectedUser = Query(ctx, "username", "blue");
        var expectedPass = Query(ctx, "password", "bold");
        var auth = Header(ctx, "Authorization");

        var expected = "Basic " + Convert.ToBase64String(
            System.Text.Encoding.UTF8.GetBytes($"{expectedUser}:{expectedPass}"));
        if (!string.Equals(auth, expected, StringComparison.Ordinal))
        {
            ctx.Response.StatusCode = 401;
            ctx.Response.Headers["WWW-Authenticate"] = "Basic realm=\"securedimage\"";
            return;
        }
        // Serve the sibling image asset (the Python handler returns the image bytes).
        ctx.Response.ContentType = "image/png";
        var imagePath = System.IO.Path.Combine(
            ConformancePaths.Vendor, "wpt", "fetch", "http-cache", "resources", "securedimage.png");
        if (System.IO.File.Exists(imagePath))
            ctx.Response.SendFileAsync(imagePath);
        else
            ctx.Response.StatusCode = 404;
    }
}
