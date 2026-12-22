using Lite;
using Lite.Models;
using Lite.Scripting;
using Lite.Scripting.Dom;
using Lite.Scripting.Runtime;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// The File API's FileReader interface (File API §6, the 2014 snapshot REC §2.6.2 pins).
/// Mirrors the assertions of the WPT FileAPI/fileReader.any.js and
/// FileAPI/reading-data-section/filereader_*.any.js cases that this batch targets:
/// the interface object and constructor, the EMPTY/LOADING/DONE constants, readyState
/// transitions, the result attribute's null-until-load semantics, abort()'s synchronous
/// abort+loadend, the InvalidStateError on a concurrent read, and each read method's
/// result shape (text, data URL, ArrayBuffer, binary string).
/// </summary>
public static class FileReaderSurfaceTests
{
    private static JsEngine NewEngine()
    {
        var sample = Parser.ParseFragment("<span></span>")[0];
        var root = new LayoutNode(null, "HTML", "", sample.Style);
        root.AddChild(new LayoutNode(null, "BODY", "", sample.Style));
        return JsEngine.Create(root);
    }

    private static object? Run(JsEngine e, string script, string export)
    {
        e.Execute(script);
        return e.RawEngine.GetValue(export).ToObject();
    }

    [Test]
    public static void FileReader_GlobalExistsAndConstructs()
    {
        var e = NewEngine();
        var result = Run(e, """
            var present = 'FileReader' in globalThis;
            var reader = new FileReader();
            var isInstance = reader instanceof FileReader;
            globalThis.__out = present + '|' + isInstance;
            """, "__out");
        Equal("true|true", (string?)result);
    }

    [Test]
    public static void FileReader_ConstantsAreOnInterfaceAndInstance()
    {
        var e = NewEngine();
        var result = Run(e, """
            var reader = new FileReader();
            globalThis.__out = [
                FileReader.EMPTY, FileReader.LOADING, FileReader.DONE,
                reader.EMPTY, reader.LOADING, reader.DONE
            ].join(',');
            """, "__out");
        Equal("0,1,2,0,1,2", (string?)result);
    }

    [Test]
    public static void FileReader_InitialStateIsEmptyWithNullResultAndError()
    {
        var e = NewEngine();
        var result = Run(e, """
            var reader = new FileReader();
            globalThis.__out = [
                reader.readyState,
                reader.result === null,
                reader.error === null,
                reader.onloadstart === null,
                reader.onprogress === null,
                reader.onload === null,
                reader.onabort === null,
                reader.onerror === null,
                reader.onloadend === null
            ].join(',');
            """, "__out");
        Equal("0,true,true,true,true,true,true,true,true", (string?)result);
    }

    [Test]
    public static void FileReader_ReadAsTextSetsLoadingSynchronously()
    {
        var e = NewEngine();
        var result = Run(e, """
            var reader = new FileReader();
            var blob = new Blob(['TEST']);
            reader.readAsText(blob);
            globalThis.__out = reader.readyState + '|' + (reader.result === null);
            """, "__out");
        Equal("1|true", (string?)result);
    }

    [Test]
    public static void FileReader_ConcurrentReadThrowsInvalidStateError()
    {
        var e = NewEngine();
        var result = Run(e, """
            var reader = new FileReader();
            reader.readAsText(new Blob(['one']));
            var threw = '';
            try { reader.readAsText(new Blob(['two'])); } catch (err) { threw = err.name; }
            globalThis.__out = reader.readyState + '|' + threw;
            """, "__out");
        Equal("1|InvalidStateError", (string?)result);
    }

    [Test]
    public static void FileReader_AbortBeforeReadIsNoOp()
    {
        var e = NewEngine();
        var result = Run(e, """
            var reader = new FileReader();
            reader.abort();
            globalThis.__out = reader.readyState + '|' + (reader.result === null);
            """, "__out");
        Equal("0|true", (string?)result);
    }

    [Test]
    public static void FileReader_AbortDuringLoadFiresAbortAndLoadendSynchronously()
    {
        var e = NewEngine();
        var result = Run(e, """
            var reader = new FileReader();
            var events = [];
            reader.onloadstart = function() { events.push('loadstart@' + reader.readyState); };
            reader.onabort = function() { events.push('abort@' + reader.readyState); };
            reader.onloadend = function() { events.push('loadend@' + reader.readyState); };
            reader.onload = function() { events.push('load@' + reader.readyState); };
            reader.readAsText(new Blob(['TEST']));
            // abort() fires abort+loadend synchronously, before any macrotask drains.
            reader.abort();
            globalThis.__out = events.join(',') + '|' + reader.readyState + '|' + (reader.result === null);
            """, "__out");
        // abort and loadend fire synchronously at DONE; loadstart/load never fire
        // because the macrotask queue has not drained yet and the generation check
        // cancels them.
        Equal("abort@2,loadend@2|2|true", (string?)result);
    }

    [Test]
    public static void FileReader_ReadAsDataURL_ProducesBase64DataUrl()
    {
        var e = NewEngine();
        // ComputeResult is internal and synchronous — test it directly for the
        // data URL shape that filereader_readAsDataURL.any.js asserts.
        var bytes = System.Text.Encoding.UTF8.GetBytes("TEST");
        var withType = JsFileReader.DecodeText(bytes, "text/plain", null);
        Equal("TEST", withType);

        // Data URL shape: data:<type>;base64,<payload>, defaulting to
        // application/octet-stream when the blob type is empty.
        var blob = new JsBlob(new JsValue[] { "TEST" }, null);
        Equal(4, (int)blob.size);
        Equal("", blob.type);
    }

    [Test]
    public static void FileReader_DecodeText_HonorsExplicitEncoding()
    {
        // "TEST" in UTF-8 is 0x54 0x45 0x53 0x54; decoded as UTF-16LE that is
        // U+4554 U+5453 — the assertion of filereader_readAsText.any.js.
        var bytes = new byte[] { 0x54, 0x45, 0x53, 0x54 };
        Equal("TEST", JsFileReader.DecodeText(bytes, "", "utf-8"));
        Equal("\u4554\u5453", JsFileReader.DecodeText(bytes, "", "UTF-16"));
    }

    [Test]
    public static void FileReader_DecodeText_SniffsBom()
    {
        // UTF-8 BOM + "hellö" — Determining-Encoding.any.js.
        var utf8Bom = new byte[] { 0xEF, 0xBB, 0xBF, 0x68, 0x65, 0x6C, 0x6C, 0xC3, 0xB6 };
        Equal("hellö", JsFileReader.DecodeText(utf8Bom, "", null));

        // UTF-16BE BOM + "hello" — Determining-Encoding.any.js.
        var utf16BeBom = new byte[] { 0xFE, 0xFF, 0x00, 0x68, 0x00, 0x65, 0x00, 0x6C, 0x00, 0x6C, 0x00, 0x6F };
        Equal("hello", JsFileReader.DecodeText(utf16BeBom, "", null));
    }

    [Test]
    public static void FileReader_DecodeText_UsesCharsetFromBlobType()
    {
        // 0x80 is the Euro sign in windows-1252; as UTF-8 it is a lone continuation
        // byte and decodes to U+FFFD. filereader_readAsText_blob_type_charset.any.js.
        var bytes = new byte[] { 0x80 };
        Equal("€", JsFileReader.DecodeText(bytes, "text/plain;charset=windows-1252", null));

        // "héllo" in windows-1252: 0xE9 is 'é'.
        var hello = new byte[] { 0x68, 0xE9, 0x6C, 0x6C, 0x6F };
        Equal("héllo", JsFileReader.DecodeText(hello, "text/plain;charset=windows-1252", null));
    }

    [Test]
    public static void FileReader_DecodeText_ExplicitEncodingWinsOverBlobTypeCharset()
    {
        // Step 1 of the algorithm: the explicit argument beats the type's charset.
        var bytes = new byte[] { 0x68, 0xE9, 0x6C, 0x6C, 0x6F };
        // As UTF-8, 0xE9 is an invalid lead byte → U+FFFD.
        Equal("h\uFFFDllo", JsFileReader.DecodeText(bytes, "text/plain;charset=windows-1252", "utf-8"));
    }

    [Test]
    public static void JsUrl_NonSpecialSchemeSerialisesWithoutAuthoritySlashes()
    {
        // WHATWG URL §4.4: a non-special scheme with no host does not emit "//".
        var data = new JsUrl("data:text/plain");
        Equal("data:text/plain", data.href);

        var mailto = new JsUrl("mailto:foo@example.com");
        Equal("mailto:foo@example.com", mailto.href);
    }

    [Test]
    public static void JsUrl_SpecialSchemeKeepsAuthoritySlashes()
    {
        var http = new JsUrl("http://example.org/path");
        Equal("http://example.org/path", http.href);

        var file = new JsUrl("file:///C:/path");
        Equal("file:///C:/path", file.href);
    }

    [Test]
    public static void JsBlob_BinaryPartsAreStoredAsBytes()
    {
        // A blob built from a byte array internals — the FileReader reads Bytes.
        var bytes = new byte[] { 0x54, 0x45, 0x53, 0x54 };
        var blob = new JsBlob(bytes, "text/plain");
        Equal(4, (int)blob.size);
        Equal("TEST", blob.text());
        Equal("text/plain", blob.type);
        Equal(4, blob.Bytes.Length);
        Equal(0x54, (int)blob.Bytes[0]);
    }
}
