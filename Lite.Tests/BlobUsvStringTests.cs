using Lite;
using Lite.Scripting.Dom;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// The File API's "convert to a USVString" step that the Blob constructor applies to every
/// DOMString part (File API §5.1 step 2; HTML 5.0 §2.6 references the resulting Blob). A lone
/// surrogate has no encoding, so it becomes U+FFFD; surrogate pairs and every other code point
/// pass through untouched, because the File API does not normalise. WPT observer:
/// FileAPI/unicode.any.js ("Test that unpaired surrogates are replaced by Blob constructor").
/// </summary>
public static class BlobUsvStringTests
{
    [Test]
    public static void ToUsvString_ReplacesLoneSurrogatesWithReplacementChar()
    {
        Equal("abc\uFFFDdef\uFFFDghi", JsBlob.ToUsvString("abc\uDC00def\uD800ghi"));
    }

    [Test]
    public static void ToUsvString_KeepsSurrogatePairsVerbatim()
    {
        // U+1F600 (an astral code point, one surrogate pair) must not be split or replaced.
        Equal("a\uD83D\uDE00b", JsBlob.ToUsvString("a\uD83D\uDE00b"));
    }

    [Test]
    public static void ToUsvString_IsNotNormalisation()
    {
        // U+1F79 (GREEK SMALL LETTER OMICRON WITH OXIA) NFC-normalises to U+03CC; the File API
        // keeps the caller's code point, so the string is returned unchanged.
        Equal("\u1F79", JsBlob.ToUsvString("\u1F79"));
    }

    [Test]
    public static void ToUsvString_ReturnsReplacementForEveryLoneSurrogate()
    {
        Equal("\uFFFD", JsBlob.ToUsvString("\uD800"));
        Equal("\uFFFD", JsBlob.ToUsvString("\uDC00"));
        // A high surrogate followed by a non-low-surrogate replaces the high one only.
        Equal("\uFFFDa", JsBlob.ToUsvString("\uD800a"));
    }

    [Test]
    public static void BlobConstructor_ReplacesLoneSurrogatesInScript()
    {
        // The script builds the string itself (\uDC00 inside the JS source), so the lone
        // surrogate reaches the constructor through the engine rather than through C#.
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><body><script>" +
            "var __blob = new Blob(['abc\\uDC00def\\uD800ghi']);" +
            "window.__blobText = __blob.text();" +
            "window.__blobSize = __blob.size;" +
            "</script></body></html>",
            isSrcdoc: true, "http://test/", 800, 600);

        Equal("abc\uFFFDdef\uFFFDghi", page.Engine.RawEngine.GetValue("__blobText").AsString());
        // 'abc' + U+FFFD (three UTF-8 bytes) + 'def' + U+FFFD + 'ghi' = 15 bytes; the two
        // surrogate code units are gone, not encoded.
        Equal(15, (int)page.Engine.RawEngine.GetValue("__blobSize").AsNumber());
    }

    [Test]
    public static void BlobConstructor_KeepsAstralCodePointsIntact()
    {
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><body><script>" +
            "var __blob = new Blob(['a\\uD83D\\uDE00b']);" +
            "window.__blobText = __blob.text();" +
            "window.__blobSize = __blob.size;" +
            "</script></body></html>",
            isSrcdoc: true, "http://test/", 800, 600);

        Equal("a\uD83D\uDE00b", page.Engine.RawEngine.GetValue("__blobText").AsString());
        // 'a' + U+1F600 (four UTF-8 bytes) + 'b'.
        Equal(6, (int)page.Engine.RawEngine.GetValue("__blobSize").AsNumber());
    }
}
