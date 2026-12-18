using Lite;
using Lite.Models;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// The Fetch dependency's constructible interfaces, as the 2014 snapshot defines them: <c>Headers</c>
/// (a list with lowercase names, trimmed values, duplicates combined with <c>", "</c>, exposed
/// sorted) and <c>Response</c> (status/statusText validation, [SameObject] headers, derived
/// <c>ok</c>, <c>clone()</c>). These are the two globals the reviewed queue's
/// <c>fetch/api/headers/headers-structure.any.js</c> and <c>fetch/api/response/response-init-001.any.js</c>
/// were blocked on, so the assertions below mirror what those pages check.
/// </summary>
public static class FetchSurfaceTests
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
    public static void Headers_HasTheInterfaceMembersAndIsAConstructor()
    {
        var e = NewEngine();
        var result = Run(e, """
            var h = new Headers();
            var methods = ['append', 'delete', 'get', 'has', 'set', 'entries', 'keys', 'values'];
            var present = methods.every(function (name) { return name in h; });
            globalThis.__out = present + '|' + (h instanceof Headers) + '|' + (new Headers() instanceof Object);
            """, "__out");
        Equal("true|true|true", (string?)result);
    }

    [Test]
    public static void Headers_NormalizesAppendsCombinesAndSorts()
    {
        var e = NewEngine();
        var result = Run(e, """
            var h = new Headers([['X-B', ' b '], ['x-a', 'a']]);
            h.append('X-B', 'c');
            h.append('X-C', 'z');
            h.set('X-A', 'A2');
            h.delete('x-c');
            globalThis.__out = [
              h.get('x-b'), h.get('X-A'), h.get('missing'),
              h.has('x-a'), h.has('x-c'),
              h.keys().join(','), h.values().join(','), h.entries().length
            ].join('|');
            """, "__out");
        // Names lowercase, values trimmed, duplicates combined with ", ", list sorted by name.
        Equal("b, c|A2||true|false|x-a,x-b|A2,b, c|2", (string?)result);
    }

    [Test]
    public static void Headers_InitFromRecordAndFromHeaders()
    {
        var e = NewEngine();
        var result = Run(e, """
            var fromRecord = new Headers({'X-Foo': 'bar'});
            var copy = new Headers(fromRecord);
            copy.append('X-Foo', 'baz');
            globalThis.__out = fromRecord.get('x-foo') + '|' + copy.get('x-foo');
            """, "__out");
        // The copy is independent: appending to it leaves the source alone.
        Equal("bar|bar, baz", (string?)result);
    }

    [Test]
    public static void Response_DefaultsMatchTheReviewedExpectations()
    {
        var e = NewEngine();
        var result = Run(e, """
            var r = new Response();
            globalThis.__out = [r.type, r.url, r.ok, r.status, r.statusText, String(r.body)].join('|');
            """, "__out");
        Equal("default||true|200||null", (string?)result);
    }

    [Test]
    public static void Response_AppliesStatusAndStatusTextInit()
    {
        var e = NewEngine();
        var result = Run(e, """
            var parts = [];
            [200, 300, 400, 500, 599].forEach(function (status) {
              var r = new Response('', {status: status});
              parts.push(r.status + ':' + r.ok);
            });
            var withText = new Response('', {statusText: 'with space'});
            var byte = new Response('', {statusText: String.fromCharCode(0x80)});
            globalThis.__out = parts.join(',') + '|' + withText.statusText + '|' + byte.statusText.charCodeAt(0);
            """, "__out");
        Equal("200:true,300:false,400:false,500:false,599:false|with space|128", (string?)result);
    }

    [Test]
    public static void Response_RejectsAStatusOutsideTheAllowedRange()
    {
        var e = NewEngine();
        var result = Run(e, """
            var out = [];
            [199, 600, 0, 99].forEach(function (status) {
              try { new Response('', {status: status}); out.push('no-throw'); }
              catch (e) { out.push(e.name || 'threw'); }
            });
            globalThis.__out = out.join(',');
            """, "__out");
        // Every one of them throws; the name is the engine's mapping of the argument check.
        True((string?)result is var s && s is not null && !s.Contains("no-throw"), $"199/600/0/99 must all throw, got {result}");
    }

    [Test]
    public static void Response_HeadersIsSameObjectAndCloneIsIndependent()
    {
        var e = NewEngine();
        var result = Run(e, """
            var r = new Response('', {headers: {'X-Foo': 'bar'}});
            var same = r.headers === r.headers;
            r.headers.set('X-Foo', 'quux');
            var after = r.headers.get('x-foo');
            var clone = r.clone();
            clone.headers.set('X-Foo', 'clone-only');
            globalThis.__out = [same, after, r.headers.get('x-foo'), clone.headers.get('x-foo'),
                                r.status === clone.status, r.text()].join('|');
            """, "__out");
        Equal("true|quux|quux|clone-only|true|", (string?)result);
    }
}
