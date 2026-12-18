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

    internal static string TestUrl(string path)
    {
        var upstream = Environment.GetEnvironmentVariable("LITE_WPT_BASE_URL");
        var local = path.StartsWith("lite/", StringComparison.Ordinal) || path.StartsWith("css21/", StringComparison.Ordinal) ||
            path.StartsWith(OfficialCatalog.UrlPrefix, StringComparison.Ordinal);
        return $"{(local || string.IsNullOrWhiteSpace(upstream) ? BaseUrl : upstream.TrimEnd('/'))}/{path.TrimStart('/')}";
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

        var contentTypes = new FileExtensionContentTypeProvider();
        contentTypes.Mappings[".any.js"] = "text/javascript";
        contentTypes.Mappings[".webm"] = "video/webm";
        contentTypes.Mappings[".ogv"] = "video/ogg";
        contentTypes.Mappings[".ogg"] = "audio/ogg";
        // WPT CSS reftests are frequently XHTML (.xht/.xhtml); serve as HTML so the parser
        // builds a document rather than treating the markup as plain text.
        contentTypes.Mappings[".xht"] = cssRegressionMode ? "text/html" : "application/xhtml+xml";
        contentTypes.Mappings[".xhtml"] = cssRegressionMode ? "text/html" : "application/xhtml+xml";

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
            if (file is null || Path.GetExtension(file).ToLowerInvariant() is not (".html" or ".htm" or ".js" or ".xhtml"))
            {
                await next();
                return;
            }
            string text;
            try
            {
                var info = new FileInfo(file);
                // 1 MiB: templates are small support files and pages; the multi-megabyte
                // corpus pages (the encoding indexes) stay on the static path so this pass cannot
                // add a read per request to the slowest cases in the suite.
                if (info.Length == 0 || info.Length > 1024 * 1024) { await next(); return; }
                text = await File.ReadAllTextAsync(file, ctx.RequestAborted);
            }
            catch (IOException) { await next(); return; }
            if (!text.Contains("{{", StringComparison.Ordinal)) { await next(); return; }

            var port = ctx.Request.Host.Port ?? 80;
            var substituted = WptTemplate.Substitute(text, port, ctx.Request.Query,
                out var replaced);
            if (replaced == 0) { await next(); return; }

            if (!contentTypes.TryGetContentType(file, out var contentType))
                contentType = "text/plain";
            ctx.Response.ContentType = contentType;
            await ctx.Response.WriteAsync(substituted, ctx.RequestAborted);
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
    }
}
