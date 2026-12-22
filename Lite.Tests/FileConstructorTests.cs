using Lite;
using Lite.Models;
using Lite.Scripting;
using Lite.Scripting.Dom;
using Lite.Scripting.Runtime;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// The File API's File constructor (File API §5.3): new File(fileBits, fileName, options).
/// Mirrors the assertions of FileAPI/file/File-constructor.any.js and
/// File-constructor-endings.any.js: required arguments, fileBits assembly (delegated
/// to JsBlob), USVString name conversion, endings validation, lastModified default.
/// </summary>
public static class FileConstructorTests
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
    public static void File_GlobalExistsAndConstructs()
    {
        var e = NewEngine();
        var result = Run(e, """
            var present = 'File' in globalThis;
            var f = new File(['bits'], 'name.txt');
            globalThis.__out = present + '|' + (f instanceof File) + '|' + f.name + '|' + f.size;
            """, "__out");
        Equal("true|true|name.txt|4", (string?)result);
    }

    [Test]
    public static void File_RequiredArguments()
    {
        var e = NewEngine();
        var result = Run(e, """
            var out = [];
            try { new File(); out.push('no-throw'); } catch (e) { out.push(e.name); }
            try { new File([]); out.push('no-throw'); } catch (e) { out.push(e.name); }
            globalThis.__out = out.join('|');
            """, "__out");
        Equal("TypeError|TypeError", (string?)result);
    }

    [Test]
    public static void File_NameIsUsvStringConverted()
    {
        var e = NewEngine();
        var result = Run(e, """
            var f = new File([], 'a\uD800b');
            globalThis.__out = f.name;
            """, "__out");
        Equal("a\uFFFD b".Replace(" ", ""), (string?)result);
    }

    [Test]
    public static void File_DefaultTypeIsEmpty()
    {
        var e = NewEngine();
        var result = Run(e, """
            var f = new File(['bits'], 'name');
            globalThis.__out = f.type + '|' + (f.lastModified > 0);
            """, "__out");
        Equal("|true", (string?)result);
    }

    [Test]
    public static void File_TypeFromOptions()
    {
        var e = NewEngine();
        var result = Run(e, """
            var f = new File(['bits'], 'name', { type: 'text/plain' });
            globalThis.__out = f.type;
            """, "__out");
        Equal("text/plain", (string?)result);
    }

    [Test]
    public static void File_LastModifiedFromOptions()
    {
        var e = NewEngine();
        var result = Run(e, """
            var f = new File([], 'name', { lastModified: 12345 });
            globalThis.__out = String(f.lastModified);
            """, "__out");
        Equal("12345", (string?)result);
    }

    [Test]
    public static void File_ValidEndingsAccepted()
    {
        var e = NewEngine();
        var result = Run(e, """
            var out = [];
            try { new File([], 'n', { endings: 'transparent' }); out.push('ok'); } catch (e) { out.push(e.name); }
            try { new File([], 'n', { endings: 'native' }); out.push('ok'); } catch (e) { out.push(e.name); }
            globalThis.__out = out.join('|');
            """, "__out");
        Equal("ok|ok", (string?)result);
    }

    [Test]
    public static void File_InvalidEndingsRejected()
    {
        var e = NewEngine();
        var result = Run(e, """
            var out = [];
            for (const v of ['invalid', 'Transparent', 'NATIVE', '', 0]) {
                try { new File([], 'n', { endings: v }); out.push('no-throw'); }
                catch (e) { out.push(e.name); }
            }
            globalThis.__out = out.join('|');
            """, "__out");
        Equal("TypeError|TypeError|TypeError|TypeError|TypeError", (string?)result);
    }

    [Test]
    public static void File_BlobPartsAssembled()
    {
        var e = NewEngine();
        var result = Run(e, """
            var f = new File(['ab', new Blob(['cd'])], 'name');
            globalThis.__out = f.size + '|' + f.text();
            """, "__out");
        Equal("4|abcd", (string?)result);
    }

    [Test]
    public static void File_FileAsBlobPart()
    {
        var e = NewEngine();
        var result = Run(e, """
            var inner = new File(['xy'], 'inner.txt');
            var outer = new File([inner], 'outer.txt');
            globalThis.__out = outer.size + '|' + outer.text();
            """, "__out");
        Equal("2|xy", (string?)result);
    }

    [Test]
    public static void File_NativeEndingsNormalizesNewlines()
    {
        var e = NewEngine();
        var result = Run(e, """
            var f = new File(['a\nb\rc\r\nd'], 'name', { endings: 'native' });
            globalThis.__out = JSON.stringify(f.text());
            """, "__out");
        // On Windows, Environment.NewLine is "\r\n"; all line endings become CRLF.
        var expected = System.Text.Json.JsonSerializer.Serialize(
            "a" + Environment.NewLine + "b" + Environment.NewLine + "c" + Environment.NewLine + "d");
        Equal(expected, (string?)result);
    }

    [Test]
    public static void File_TransparentEndingsPreservesNewlines()
    {
        var e = NewEngine();
        var result = Run(e, """
            var f = new File(['a\nb\rc\r\nd'], 'name', { endings: 'transparent' });
            globalThis.__out = JSON.stringify(f.text());
            """, "__out");
        Equal("\"a\\nb\\rc\\r\\nd\"", (string?)result);
    }
}
