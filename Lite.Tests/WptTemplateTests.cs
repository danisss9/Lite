using System.Text;
using Lite.Conformance.Harness;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// wptserve's answerable template tokens, as served. The pass is byte-level on purpose: a page is
/// served in its own encoding, and the corpus holds shift_jis/big5/euc-kr bodies whose bytes a
/// UTF-8 round trip would mangle. It must also be reachable through the .headers path, because
/// common/get-host-info.sub.js -- the support file that builds every cross-origin URL in WPT --
/// has a .headers sibling, and while that path returned early the tokens reached every page raw.
/// </summary>
public static class WptTemplateTests
{
    private static string Serve(string body, int port = 8080, Func<string, string?>? get = null, int? replaced = null)
    {
        var ok = WptTemplate.TrySubstitute(Encoding.UTF8.GetBytes(body), port, get, out var result, out var count);
        True(ok, "the page carries an answerable token");
        if (replaced is int expected) Equal(expected, count);
        return Encoding.UTF8.GetString(result);
    }

    [Test]
    public static void AnswersTheTokensACrossOriginPageIsBuiltFrom()
    {
        // The exact shape lane B read out of a substituted run: get-host-info builds
        // 'www1.' + ORIGINAL_HOST, and the port comes from a second token.
        Equal("const REMOTE = `//www1.127.0.0.1:8080/`;",
            Serve("const REMOTE = `//www1.{{host}}:{{ports[http][0]}}/`;", 8080, null, 2));

        // Every port token answers with the port that served the request; one origin means
        // ports[http][1] is not a second server, and a page needing one must fail rather than
        // be handed a plausible wrong origin.
        Equal("a=8080 b=8080 c=8080", Serve("a={{ports[http][0]}} b={{ports[http][1]}} c={{ports[https][0]}}", 8080, null, 3));
        Equal("127.0.0.1:8080 http 8080", Serve("{{location[server]}} {{location[scheme]}} {{location[port]}}", 8080, null, 3));
        Equal("127.0.0.1", Serve("{{domains[www2]}}", 8080, null, 1));
    }

    [Test]
    public static void LeavesEveryTokenItCannotAnswerExactlyAsWritten()
    {
        // A page that needs real wptserve (a second hostname, a pyscript handler, TLS) must fail
        // honestly rather than be served something plausible and wrong.
        const string page = "a='{{hosts[alt][]}}' b='{{$id}}' c='{{var-name}}' d='{{}}' e='{{ host }}'";
        var served = Serve(page, 8080);
        True(served.Contains("{{hosts[alt][]}}"), "an unknown token is verbatim");
        True(served.Contains("{{$id}}"), "a templating token with no scheme answer is verbatim");
        True(served.Contains("{{var-name}}"), "a variable token is verbatim");
        Equal(1, served.Contains("'127.0.0.1'") ? 1 : 0);
        True(served.Contains("'{{}}'"), "an empty name is not a token");

        var bytes = Encoding.UTF8.GetBytes("no tokens here at all");
        True(!WptTemplate.TrySubstitute(bytes, 8080, null, out var untouched, out var count), "a plain file is not touched");
        Equal(0, count);
        True(ReferenceEquals(bytes, untouched), "and the caller's buffer is handed back, so the static path serves it");
    }

    [Test]
    public static void DoesNotReencodeALegacyCharsetBody()
    {
        // 0x81 0x40 is a valid shift_jis character and invalid UTF-8: reading the page as text and
        // writing it back would replace it with U+FFFD, which is the very byte the encoding tests
        // compare. The token sits between two such sequences, so a decode/re-encode is detectable.
        var source = new byte[] { 0x81, 0x40, (byte)'{', (byte)'{', (byte)'h', (byte)'o', (byte)'s', (byte)'t', (byte)'}', (byte)'}', 0x81, 0x41 };
        True(WptTemplate.TrySubstitute(source, 8080, null, out var result, out var replaced));
        Equal(1, replaced);
        Equal(2 + "127.0.0.1".Length + 2, result.Length);
        Equal((byte)0x81, result[0]);
        Equal((byte)0x40, result[1]);
        Equal("127.0.0.1", Encoding.ASCII.GetString(result, 2, 9));
        Equal((byte)0x81, result[^2]);
        Equal((byte)0x41, result[^1]);

        // A BOM is content for the prescan, not a header to be normalised away.
        var bom = new byte[] { 0xEF, 0xBB, 0xBF, (byte)'{', (byte)'{', (byte)'h', (byte)'o', (byte)'s', (byte)'t', (byte)'}', (byte)'}' };
        True(WptTemplate.TrySubstitute(bom, 1, null, out var withBom, out _));
        Equal((byte)0xEF, withBom[0]);
        Equal((byte)0xBB, withBom[1]);
        Equal((byte)0xBF, withBom[2]);
    }

    [Test]
    public static void GetTokensTakeTheQueryValueThenTheDefault()
    {
        // uievents/textInput/sub.html passes {{GET[selectionStart]}} and expects the parameter; a
        // page that names a default gets it when the parameter is absent, as wptserve does.
        Equal("x=42", Serve("x={{GET[selectionStart:42]}}", 8080, _ => null, 1));
        Equal("x=7", Serve("x={{GET[selectionStart:42]}}", 8080, _ => "7", 1));
        Equal("x=", Serve("x={{GET[selectionStart]}}", 8080, _ => null, 1));
        Equal("x=", Serve("x={{GET[selectionStart:42]}}", 8080, _ => "", 1));
    }

    [Test]
    public static void BracesInsideANameAreNotAToken()
    {
        // An object literal or a CSS rule next to a real token must not swallow it.
        Equal("var o={a:{b:1}}; h=127.0.0.1",
            Serve("var o={a:{b:1}}; h={{host}}", 8080, null, 1));
        Equal("{ h=127.0.0.1 }", Serve("{ h={{host}} }", 8080, null, 1));
        // A stray unclosed pair is left alone and does not stop the scan.
        Equal("{{ oops h=127.0.0.1", Serve("{{ oops h={{host}}", 8080, null, 1));
    }

    [Test]
    public static void TheRealSupportFileLosesItsTokens()
    {
        // The regression that motivated the byte pass: if this file is served unsubstituted, every
        // cross-origin page in the corpus builds a URL from a raw {{host}}.
        var file = Path.Combine(ConformancePaths.Vendor, "wpt", "common", "get-host-info.sub.js");
        if (!File.Exists(file)) { True(true, "the vendored corpus is not provisioned here"); return; }
        True(WptTemplate.TrySubstitute(File.ReadAllBytes(file), 8080, null, out var served, out var replaced),
            "get-host-info.sub.js carries answerable tokens");
        var text = Encoding.ASCII.GetString(served);
        True(!text.Contains("{{host}}"), "no raw host token survives");
        True(!text.Contains("{{ports["), "no raw port token survives");
        True(text.Contains("'127.0.0.1'"), "ORIGINAL_HOST is answered");
        True(replaced >= 6, $"the whole file's answerable token set is replaced ({replaced})");
        // Deliberately still raw: {{hosts[alt][]}} / {{hosts[alt][www2]}} name a host this build
        // cannot resolve, and answering them with the page's own host would turn a cross-site test
        // into a same-site one -- so they stay verbatim and the page fails honestly instead.
        True(text.Contains("{{hosts[alt][]}}"), "the alternative-host tokens are left for a real wptserve");
        // A .headers sibling exists for this file; that is what used to bypass the pass entirely.
        True(File.Exists(file + ".headers"), "the file is shadowed by a .headers sibling");
    }
}
