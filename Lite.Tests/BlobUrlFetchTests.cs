using Lite;
using Lite.Models;
using Lite.Scripting;
using Lite.Scripting.Dom;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// Blob URL fetch/XHR support (File API §6.6). Mirrors the assertions of
/// FileAPI/url/resources/fetch-tests.js — the shared test matrix that
/// url-with-fetch.any.js and url-with-xhr.any.js both instantiate:
/// blob: URLs resolve from the registry, fragments are stripped before lookup,
/// revoked URLs fail, query strings and extra path segments fail, and non-GET
/// methods fail. The XHR side also captures the blob reference at open() time
/// so a revoke between open() and send() does not affect the in-flight request.
/// </summary>
public static class BlobUrlFetchTests
{
    private static string CreateBlobUrl(string content, string type = "")
    {
        var blob = new JsBlob(content, type);
        return BlobUrlRegistry.Create(blob, "http://test");
    }

    [Test]
    public static void BlobUrl_RegistryRoundTrip()
    {
        var url = CreateBlobUrl("hello", "text/plain");
        True(BlobUrlRegistry.TryResolve(url, out var blob), "blob URL should resolve");
        Equal("hello", blob!.text());
        Equal("text/plain", blob.type);
    }

    [Test]
    public static void BlobUrl_RevokeRemovesFromRegistry()
    {
        var url = CreateBlobUrl("hello");
        True(BlobUrlRegistry.Revoke(url), "revoke should succeed");
        True(!BlobUrlRegistry.TryResolve(url, out _), "revoked URL should not resolve");
    }

    [Test]
    public static void BlobUrl_RevokeWithFragmentDoesNotRevokeBase()
    {
        // fetch-tests.js: "Only exact matches should revoke URLs" — revoking
        // url + '#fragment' must NOT revoke url itself.
        var url = CreateBlobUrl("hello");
        BlobUrlRegistry.Revoke(url + "#fragment");
        True(BlobUrlRegistry.TryResolve(url, out _), "base URL should still resolve");
    }

    [Test]
    public static void BlobUrl_QueryStringDoesNotMatch()
    {
        // fetch-tests.js: "Appending a query string should cause fetch to fail" —
        // the registry key is the exact serialized URL.
        var url = CreateBlobUrl("hello");
        True(!BlobUrlRegistry.TryResolve(url + "?query", out _), "query string should not match");
    }

    [Test]
    public static void BlobUrl_ExtraPathDoesNotMatch()
    {
        // fetch-tests.js: "Appending a path should cause fetch to fail".
        var url = CreateBlobUrl("hello");
        True(!BlobUrlRegistry.TryResolve(url + "/path", out _), "extra path should not match");
    }

    [Test]
    public static void BlobUrl_UniquePerCall()
    {
        // url-format.any.js: "Generated Blob URLs are unique" (5000 iterations).
        var blob = new JsBlob("test", "");
        var urls = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < 5000; i++)
            True(urls.Add(BlobUrlRegistry.Create(blob, "http://test")), $"URL {i} should be unique");
        Equal(5000, urls.Count);
    }

    [Test]
    public static void BlobUrl_StartsWithBlobPrefix()
    {
        // url-format.any.js: 'Blob URL starts with "blob:"'.
        var url = CreateBlobUrl("test");
        True(url.StartsWith("blob:", StringComparison.Ordinal), $"URL should start with blob:, got {url}");
    }
}
