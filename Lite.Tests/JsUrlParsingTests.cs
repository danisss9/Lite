using Lite;
using Lite.Scripting.Dom;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// JsUrl parsing correctness (WHATWG URL §4.3/§4.4) — the fixes driven by the
/// url/a-element* WPT residual after S2's URLUtils mixin landed. Covers:
/// tab/newline stripping (§4.3 step 1), opaque-path dot-segment normalization,
/// non-special-scheme authority parsing, fragment-only resolution against
/// non-special bases, file: single-slash normalization, and invalid-URL detection.
/// </summary>
public static class JsUrlParsingTests
{
    [Test]
    public static void JsUrl_StripsTabAndNewline()
    {
        // WHATWG URL §4.3 step 1: remove all ASCII tab or newline from input.
        var u = new JsUrl("http://example\t.com/pa\nth");
        Equal("http://example.com/path", u.href);
    }

    [Test]
    public static void JsUrl_StripsCarriageReturn()
    {
        var u = new JsUrl("http://example.com/pa\rth");
        Equal("http://example.com/path", u.href);
    }

    [Test]
    public static void JsUrl_OpaquePathDotDotNormalizesToRoot()
    {
        // a-element.html?include=javascript: "javascript:/../" → "javascript:/"
        var u = new JsUrl("javascript:/../");
        Equal("javascript:/", u.href);
    }

    [Test]
    public static void JsUrl_OpaquePathDotDotMailto()
    {
        // a-element.html?include=mailto: "mailto:/../" → "mailto:/"
        var u = new JsUrl("mailto:/../");
        Equal("mailto:/", u.href);
    }

    [Test]
    public static void JsUrl_AuthorityPathDotDotNormalizes()
    {
        // a-element.html?include=javascript: "javascript://test/a/../b" → "javascript://test/b"
        var u = new JsUrl("javascript://test/a/../b");
        Equal("javascript://test/b", u.href);
    }

    [Test]
    public static void JsUrl_AuthorityPathDotDotMailto()
    {
        var u = new JsUrl("mailto://test/a/../b");
        Equal("mailto://test/b", u.href);
    }

    [Test]
    public static void JsUrl_NonSpecialAuthorityParsesHostAndPort()
    {
        // a-element.html?include=mailto: "mailto://example.com:8080/pathname?search#hash"
        // must round-trip without doubling the "//".
        var u = new JsUrl("mailto://example.com:8080/pathname?search#hash");
        Equal("mailto://example.com:8080/pathname?search#hash", u.href);
        Equal("example.com", u.hostname);
        Equal("8080", u.port);
        Equal("/pathname", u.pathname);
    }

    [Test]
    public static void JsUrl_NonSpecialAuthorityTripleSlash()
    {
        // "mailto:///test" — empty host, path "/test".
        var u = new JsUrl("mailto:///test");
        Equal("mailto:///test", u.href);
    }

    [Test]
    public static void JsUrl_FragmentOnlyAgainstNonSpecialBase()
    {
        // a-element.html?include=mailto: "<#x>" against "mailto:x@x.com"
        // → "mailto:x@x.com#x" (not the document URL).
        var u = new JsUrl("#x", "mailto:x@x.com");
        Equal("mailto:x@x.com#x", u.href);
    }

    [Test]
    public static void JsUrl_FileSingleSlashNormalizes()
    {
        // a-element.html?include=file: "file:/example.com/" → "file:///example.com/"
        var u = new JsUrl("file:/example.com/");
        Equal("file:///example.com/", u.href);
    }

    [Test]
    public static void JsUrl_EmptyInputWithoutBaseThrows()
    {
        // a-element.html: "<>" against about:blank must fail parsing.
        Throws<InvalidOperationException>(() => new JsUrl(""));
    }

    [Test]
    public static void JsUrl_InvalidPortThrows()
    {
        // "javascript://test:test" — non-numeric port.
        Throws<InvalidOperationException>(() => new JsUrl("javascript://test:test"));
    }

    [Test]
    public static void JsUrl_EmptyHostWithPortThrows()
    {
        // "javascript://:443" — empty host with a port.
        Throws<InvalidOperationException>(() => new JsUrl("javascript://:443"));
    }

    [Test]
    public static void JsUrl_InvalidIpv6Throws()
    {
        // "javascript://[:1]" — malformed IPv6 bracket.
        Throws<InvalidOperationException>(() => new JsUrl("javascript://[:1]"));
    }

    [Test]
    public static void JsUrl_FilePortThrows()
    {
        // "file://example:1/" — file: URLs never have a port.
        Throws<InvalidOperationException>(() => new JsUrl("file://example:1/"));
    }

    [Test]
    public static void JsUrl_HostWithPercentThrows()
    {
        // "file://example%/" — percent sign in host.
        Throws<InvalidOperationException>(() => new JsUrl("file://example%/"));
    }

    [Test]
    public static void JsUrl_SpecialSchemeStillWorks()
    {
        // Preservation: special schemes must not regress.
        var u = new JsUrl("https://example.org:8443/path?q=1#frag");
        Equal("https://example.org:8443/path?q=1#frag", u.href);
        Equal("example.org", u.hostname);
        Equal("8443", u.port);
        Equal("/path", u.pathname);
        Equal("?q=1", u.search);
        Equal("#frag", u.hash);
    }

    [Test]
    public static void JsUrl_DataUrlStillWorks()
    {
        // Preservation: the batch-1 fix must not regress.
        var u = new JsUrl("data:text/plain");
        Equal("data:text/plain", u.href);
    }

    [Test]
    public static void JsUrl_MailtoOpaquePathStillWorks()
    {
        // Preservation: the batch-1 fix must not regress.
        var u = new JsUrl("mailto:foo@example.com");
        Equal("mailto:foo@example.com", u.href);
    }

    [Test]
    public static void JsUrl_EmptyInputAgainstOpaquePathBaseResolves()
    {
        // Era ruling (batch 6): POST-TARGET behavior reverted. The 2014 REC does not
        // require empty input against an opaque-path base to throw. 2014-era browsers
        // returned the base (fragment stripped). The WPT urltestdata.json failure case
        // tests the URL constructor with NO base, not the a-element about:blank mapping.
        // Reclassified post-target per §4.6 — this test asserts the 2014-era behavior.
        var u = new JsUrl("", "about:blank");
        Equal("about:blank", u.href);

        var u2 = new JsUrl("", "mailto:x@x.com");
        Equal("mailto:x@x.com", u2.href);
    }

    [Test]
    public static void JsUrl_EmptyInputAgainstHierarchicalBaseResolves()
    {
        // Contrast: empty input against a hierarchical-path base succeeds.
        // urltestdata.json: {"input": "", "base": "http://example.org/foo/bar",
        //   "href": "http://example.org/foo/bar"} — fragment is dropped.
        var u = new JsUrl("", "http://example.org/foo/bar");
        Equal("http://example.org/foo/bar", u.href);

        // Fragment is stripped from the base.
        var u2 = new JsUrl("", "http://example.org/foo/bar#section");
        Equal("http://example.org/foo/bar", u2.href);

        // Query is preserved, fragment is stripped.
        var u3 = new JsUrl("", "file:///test?test#test");
        Equal("file:///test?test", u3.href);
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try
        {
            action();
            True(false, $"Expected {typeof(T).Name} but no exception was thrown");
        }
        catch (T)
        {
            // Expected.
        }
        catch (Exception ex)
        {
            True(false, $"Expected {typeof(T).Name} but got {ex.GetType().Name}: {ex.Message}");
        }
    }
}
