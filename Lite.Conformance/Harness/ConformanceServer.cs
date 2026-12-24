using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Lite.Conformance.Css21;
using Lite.Conformance.Wpt;

namespace Lite.Conformance.Harness;

/// <summary>
/// Kestrel server for vendored test files (adapted from Example\StaticFileServer).
/// Serves <c>overrides\</c> at higher priority than <c>vendor\wpt\</c>, so the custom
/// testharnessreport.js shadows the upstream one. Also generates the standard wrapper
/// page for WPT <c>.any.js</c> tests on the fly.
/// </summary>
internal static class ConformanceServer
{
    private static WebApplication? _app;

    /// <summary>Registers every vendored test font (vendor/wpt/fonts, including the CSSTest
    /// set the official CSS 2.1 suite requires installed) as a persistent typeface keyed by
    /// the family name its name table declares.</summary>
    private static bool _testFontsProvisioned;

    /// <summary>Idempotent test-font registration; called by Start and by isolated workers,
    /// which reuse the parent's server URL and never run Start themselves.</summary>
    internal static void EnsureTestFontsProvisioned()
    {
        if (_testFontsProvisioned) return;
        _testFontsProvisioned = true;
        ProvisionTestFonts();
    }

    private static void ProvisionTestFonts()
    {
        var fontsRoot = Path.Combine(ConformancePaths.Vendor, "wpt", "fonts");
        if (!Directory.Exists(fontsRoot)) return;
        foreach (var file in Directory.EnumerateFiles(fontsRoot, "*.ttf", SearchOption.AllDirectories)
                     .Where(f => !f.EndsWith(".headers", StringComparison.OrdinalIgnoreCase))
                     .OrderBy(f => f, StringComparer.Ordinal))
            Lite.Layout.FontRegistry.RegisterFile(file);
    }
    private static string? _baseUrl;
    public static string BaseUrl => _baseUrl
        ?? throw new InvalidOperationException("The conformance server has not been started.");

    internal static void SetWorkerBaseUrl(string url) => _baseUrl = new Uri(url).GetLeftPart(UriPartial.Authority);

    private const string LocalBaseVariable = "LITE_LOCAL_BASE_URL";

    /// <summary>The server of this repository's own pages. A worker's own base is its test's origin, which
    /// may be the upstream server; the pages only this repository has (the authored references) still
    /// come from the local one it inherits.</summary>
    internal static string LocalBaseUrl =>
        Environment.GetEnvironmentVariable(LocalBaseVariable) is { Length: > 0 } inherited ? inherited : BaseUrl;

    internal static string TestUrl(string path)
    {
        var upstream = Environment.GetEnvironmentVariable("LITE_WPT_BASE_URL");
        var local = path.StartsWith("lite/", StringComparison.Ordinal) || path.StartsWith("css21/", StringComparison.Ordinal) ||
            path.StartsWith(OfficialCatalog.UrlPrefix, StringComparison.Ordinal);
        return $"{(local ? LocalBaseUrl : string.IsNullOrWhiteSpace(upstream) ? BaseUrl : upstream.TrimEnd('/'))}/{path.TrimStart('/')}";
    }

    public static void Start(bool cssRegressionMode = true)
    {
        if (_app is not null) return;

        // Provision the vendored test fonts (Ahem, the CSSTest family set) persistently: the
        // official CSS 2.1 suite references them by family name without @font-face, and the
        // registry is cleared on every document load.
        EnsureTestFontsProvisioned();

#if NET8_0_OR_GREATER
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore();
        builder.Services.AddRoutingCore();
#else
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
#endif
        // Port zero asks Kestrel for an unused loopback port, allowing shards to run in parallel.
        // A fixed port remains available for diagnostics through LITE_CONFORMANCE_PORT.
        var configuredPort = Environment.GetEnvironmentVariable("LITE_CONFORMANCE_PORT");
        var port = int.TryParse(configuredPort, out var parsedPort) && parsedPort is > 0 and <= 65535
            ? parsedPort
            : 0;
        builder.WebHost.UseUrls($"http://127.0.0.1:{port}");

        var app = builder.Build();

        // An outside site two CSS 2.1 cases depend on; by host, so it shadows no test path.
        app.Use(async (ctx, next) =>
        {
            if (!await DelayedFile.TryHandleAsync(ctx)) await next();
        });

        var contentTypes = new FileExtensionContentTypeProvider();
        contentTypes.Mappings[".any.js"] = "text/javascript";
        contentTypes.Mappings[".webm"] = "video/webm";
        contentTypes.Mappings[".ogv"] = "video/ogg";
        contentTypes.Mappings[".ogg"] = "audio/ogg";
        // WPT CSS reftests are frequently XHTML (.xht/.xhtml); serve as HTML so the parser
        // builds a document rather than treating the markup as plain text.
        contentTypes.Mappings[".xht"] = cssRegressionMode ? "text/html" : "application/xhtml+xml";
        contentTypes.Mappings[".xhtml"] = cssRegressionMode ? "text/html" : "application/xhtml+xml";

        // One implementation of "serve this file with wptserve's tokens answered", used by both the
        // plain path below and the .headers path above it. Returns false when the file is not a
        // template this pass can speak for, so every caller falls through to the ordinary static
        // path -- which is what keeps the CSS 2.1 and official suites byte-identical.
        async Task<bool> TryServeTemplateAsync(HttpContext ctx, string file, long? byteLimit)
        {
            if (Path.GetExtension(file).ToLowerInvariant() is not (".html" or ".htm" or ".js" or ".xhtml"))
                return false;
            byte[] source;
            try
            {
                var info = new FileInfo(file);
                // 1 MiB: templates are small support files and pages; the multi-megabyte corpus
                // pages (the encoding indexes) stay on the static path so this pass cannot add a
                // read per request to the slowest cases in the suite.
                if (info.Length == 0 || info.Length > 1024 * 1024) return false;
                source = await File.ReadAllBytesAsync(file, ctx.RequestAborted);
            }
            catch (IOException) { return false; }

            var port = ctx.Request.Host.Port ?? 80;
            if (!WptTemplate.TrySubstitute(source, port,
                    name => ctx.Request.Query.TryGetValue(name, out var values) && values.Count > 0
                        ? values[0]
                        : null,
                    out var body, out _))
                return false;

            // A .headers Content-Length that undershoots the file is a truncation test; apply it to
            // the substituted bytes and let the length header describe what is actually sent.
            if (byteLimit is long limit && limit < body.Length) body = body[..(int)limit];

            if (string.IsNullOrEmpty(ctx.Response.ContentType))
                ctx.Response.ContentType = contentTypes.TryGetContentType(file, out var mapped) ? mapped : "text/plain";
            ctx.Response.ContentLength = body.Length;
            await ctx.Response.Body.WriteAsync(body, ctx.RequestAborted);
            return true;
        }

        // WPT convention: a sibling "<file>.headers" supplies the response headers for <file>.
        // Several CSS 2.1 encoding tests declare the stylesheet's charset only that way, so
        // without this the engine never sees the header it is being tested on.
        app.Use(async (ctx, next) =>
        {
            var path = ctx.Request.Path.Value ?? "";
            var file = ResolveFile(path);
            if (file is not null && File.Exists(file + ".headers"))
            {
                bool hasContentType = false;
                long? declaredContentLength = null;
                foreach (var line in await File.ReadAllLinesAsync(file + ".headers"))
                {
                    var colon = line.IndexOf(':');
                    if (colon <= 0) continue;
                    var name = line[..colon].Trim();
                    var value = line[(colon + 1)..].Trim();
                    if (name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
                    {
                        ctx.Response.ContentType = value;
                        hasContentType = true;
                    }
                    else if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase) &&
                             long.TryParse(value, out var parsedLen) && parsedLen >= 0)
                    {
                        declaredContentLength = parsedLen;
                        ctx.Response.ContentLength = parsedLen;
                    }
                    else
                    {
                        ctx.Response.Headers[name] = value;
                    }
                }
                if (!hasContentType && contentTypes.TryGetContentType(file, out var mappedType))
                    ctx.Response.ContentType = mappedType;
                // A .headers sibling must not take the file off the template pass: 519 files in the
                // corpus are shadowed by one, and 50 of them carry tokens -- including
                // common/get-host-info.sub.js, the support file that builds every cross-origin URL
                // in WPT. Serving it byte-for-byte is what left lane B reading a raw
                // //www1.{{host}}:{{ports[http][0]}} out of a *substituted* run.
                if (await TryServeTemplateAsync(ctx, file, declaredContentLength)) return;
                var fileLength = new FileInfo(file).Length;
                if (declaredContentLength is long limit && limit < fileLength)
                    await ctx.Response.SendFileAsync(file, 0, limit);
                else
                    await ctx.Response.SendFileAsync(file);
                return;
            }
            await next();
        });

        // WPT .any.js tests are addressed as <name>.any.html — generate the standard wrapper.
        app.Use(async (ctx, next) =>
        {
            var path = ctx.Request.Path.Value ?? "";
            if (path.EndsWith(".any.html", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".window.html", StringComparison.OrdinalIgnoreCase))
            {
                var jsPath = path[..^".html".Length] + ".js";
                var file = ResolveFile(jsPath);
                if (file is not null)
                {
                    ctx.Response.ContentType = "text/html";
                    var metadata = WptMetadata.Parse(await File.ReadAllTextAsync(file));
                    if (!metadata.Window) { ctx.Response.StatusCode = 404; return; }
                    await ctx.Response.WriteAsync(metadata.Wrapper(jsPath));
                    return;
                }
            }
            await next();
        });

        // WPT .py handlers cannot execute under the .NET harness. The handful the reviewed
        // corpus actually addresses are emulated here: dom/nodes/encoding.py serves the
        // meta-charset probe document (§encoding.py upstream returns exactly this markup
        // with no charset in the response header, so the prescan decides).
        app.Use(async (ctx, next) =>
        {
            var path = ctx.Request.Path.Value ?? "";
            if (path.EndsWith("/dom/nodes/encoding.py", StringComparison.OrdinalIgnoreCase))
            {
                var label = ctx.Request.Query["label"].ToString();
                ctx.Response.ContentType = "text/html";
                await ctx.Response.WriteAsync(
                    $"<!doctype html><meta charset=\"{System.Net.WebUtility.HtmlEncode(label)}\">\n");
                return;
            }
            await next();
        });

        // S6-P2: emulated WPT python handlers (cors/*, fetch/http-cache/securedimage).
        // Handlers not emulated here still fall through to the .py 404 below.
        app.Use(async (ctx, next) =>
        {
            if (CorsHandlerEmulation.TryHandle(ctx)) return;
            await next();
        });

        // A .py file is a wptserve handler, not an asset: the static middleware would serve its
        // source with a 200, and a test then compares its response body against Python. With the
        // template pass in place that stopped being invisible -- cors/preflight-cache.htm reports
        // `expected "1" but got "def main(request, response):..."`. Every handler this harness does
        // not emulate 404s, so the case fails on a missing response instead of a wrong one.
        app.Use(async (ctx, next) =>
        {
            if (Path.GetExtension(ctx.Request.Path.Value ?? "").Equals(".py", StringComparison.OrdinalIgnoreCase))
            {
                ctx.Response.StatusCode = 404;
                return;
            }
            await next();
        });

        // wptserve substitutes these when it serves a page; without the pass, the tokens reach
        // the engine raw and the page dies on its first line. That is the single largest source of
        // false "empty" outcomes in the queue: lane B triaged 26 of 37 to exactly this
        // (SyntaxError: invalid property name from a raw {{ports[http][1]}}, Invalid URL:
        // //www1.{{host}}...). Only tokens this harness can answer are replaced; anything else is
        // left exactly as written, because a page that needs real wptserve must fail rather than be
        // silently mis-served -- and every file without a token never enters this branch, which
        // keeps the CSS 2.1 and official suites on the plain static path.
        app.Use(async (ctx, next) =>
        {
            if (!HttpMethods.IsGet(ctx.Request.Method))
            {
                await next();
                return;
            }
            var urlPath = ctx.Request.Path.Value ?? "";
            var file = ResolveFile(urlPath);
            if (file is null || !await TryServeTemplateAsync(ctx, file, null)) await next();
        });

        // overrides\ first (custom testharnessreport.js, local smoke tests), then vendor\wpt\.
        foreach (var root in new[] { ConformancePaths.Overrides, Path.Combine(ConformancePaths.Vendor, "wpt"), ConformancePaths.Vendor })
        {
            if (!Directory.Exists(root)) continue;
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = new PhysicalFileProvider(root),
                ContentTypeProvider = contentTypes,
                ServeUnknownFileTypes = true,
                DefaultContentType = "text/plain",
            });
        }

        // The official CSS 2.1 suite lives under vendor\css21-official-20110323\ but is
        // addressed by its suite prefix (css21-official/...), which also keeps the URL
        // independent of the pinned snapshot date.
        var officialRoot = Path.Combine(ConformancePaths.Vendor, "css21-official-20110323");
        if (Directory.Exists(officialRoot))
        {
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = new PhysicalFileProvider(officialRoot),
                RequestPath = "/" + OfficialCatalog.UrlPrefix.TrimEnd('/'),
                ContentTypeProvider = contentTypes,
                ServeUnknownFileTypes = true,
                DefaultContentType = "text/plain",
            });
        }

        app.Start();
        _baseUrl = app.Urls.Single();
        Environment.SetEnvironmentVariable(LocalBaseVariable, _baseUrl);
        _app = app;
    }

    /// <summary>Maps a URL path to a file under overrides\ or vendor\, or null.</summary>
    public static string? ResolveFile(string urlPath)
    {
        var rel = urlPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
        foreach (var root in new[] { ConformancePaths.Overrides, Path.Combine(ConformancePaths.Vendor, "wpt"), ConformancePaths.Vendor })
        {
            var candidate = Path.GetFullPath(Path.Combine(root, rel));
            if (!candidate.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
            if (File.Exists(candidate)) return candidate;
        }
        // css21-official/... addresses vendor\css21-official-20110323\...
        var officialRoot = Path.Combine(ConformancePaths.Vendor, "css21-official-20110323");
        if (urlPath.StartsWith("/" + OfficialCatalog.UrlPrefix, StringComparison.Ordinal))
        {
            var candidate = Path.GetFullPath(Path.Combine(officialRoot,
                urlPath[("/" + OfficialCatalog.UrlPrefix).Length..].Replace('/', Path.DirectorySeparatorChar)));
            if (candidate.StartsWith(Path.GetFullPath(officialRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                File.Exists(candidate)) return candidate;
        }
        return null;
    }

    public static void Stop()
    {
        _app?.StopAsync().GetAwaiter().GetResult();
        _app = null;
        _baseUrl = null;
        Environment.SetEnvironmentVariable(LocalBaseVariable, null);
    }
}
