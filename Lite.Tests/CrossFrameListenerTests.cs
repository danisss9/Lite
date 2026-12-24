using Lite;
using Lite.Models;
using Lite.Platform;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// Event listeners one page adds inside another same-origin page: a parent listening in its frame, and
/// a frame listening in its parent. Every page has its own JavaScript runtime, and a listener has to
/// run, report its errors and settle its promises in the one it was created in (DOM §2.9 inner invoke).
/// </summary>
public static class CrossFrameListenerTests
{
    private const string Html =
        "<!doctype html><body><p id=p>parent</p><iframe id=f style='border:0;width:400px;height:200px' " +
        "srcdoc=\"<!doctype html><body><input type=checkbox id=c>\"></iframe>";

    private sealed record Pages(BrowserWindow Window, JsEngine Parent, JsEngine Child)
    {
        public string Seen => Parent.RawEngine.Evaluate("seen.join()").ToString()!;
    }

    /// <summary>Loads the pages and names the parent's log, the frame's document and its checkbox.
    /// Both windows log the errors reported to them.</summary>
    private static Pages Load(string script)
    {
        var page = Parser.ParseChildPage(Html, isSrcdoc: true, "http://click.test/", 800, 600);
        var window = new BrowserWindow("http://click.test/");
        var parent = window.RunHeadless(new HeadlessHost(), page)!;
        var child = All(page.Root).First(n => n.ChildPage is not null).ChildPage!.Engine;
        child.Execute("globalThis.errors = []; addEventListener('error', e => { errors.push(e.message); e.preventDefault(); });");
        parent.Execute("""
            globalThis.seen = []; globalThis.errors = [];
            addEventListener('error', e => { errors.push(e.message); e.preventDefault(); });
            globalThis.d = f.contentDocument; globalThis.c = d.getElementById('c');
            """);
        parent.Execute(script);
        return new(window, parent, child);
    }

    private static IEnumerable<LayoutNode> All(LayoutNode n) => n.Children.SelectMany(All).Prepend(n);

    private static string Errors(JsEngine engine) => engine.RawEngine.Evaluate("errors.join()").ToString()!;

    private const string ListenEverywhere = """
        d.addEventListener('click', () => seen.push('capture'), true);
        c.addEventListener('click', () => seen.push('element'));
        c.onclick = () => seen.push('onclick');
        d.body.addEventListener('click', { handleEvent(e) { seen.push('body ' + e.type); } });
        d.addEventListener('click', () => seen.push('document'));
        """;

    private const string AllRan = "capture,element,onclick,body click,document";

    [Test]
    public static void ParentListeners_RunForScriptClicksFromEitherPage()
    {
        var pages = Load(ListenEverywhere);
        pages.Parent.Execute("c.click();");
        Equal(AllRan, pages.Seen);
        pages.Parent.Execute("seen = [];");
        pages.Child.Execute("document.getElementById('c').click();");
        Equal(AllRan, pages.Seen);
        Equal("", Errors(pages.Child) + Errors(pages.Parent));
    }

    [Test]
    public static void ParentListeners_RunForARealClick()
    {
        var pages = Load(ListenEverywhere);
        var at = pages.Parent.RawEngine.Evaluate("""
            (() => {
              const o = f.getBoundingClientRect(), r = c.getBoundingClientRect();
              return [o.left + r.left + r.width / 2, o.top + r.top + r.height / 2].map(Math.round).join();
            })()
            """).ToString()!.Split(',').Select(int.Parse).ToArray();
        pages.Window.OnMouseDown(at[0], at[1]);
        pages.Window.OnMouseUp(at[0], at[1]);
        Equal(AllRan, pages.Seen);
    }

    [Test]
    public static void ParentListeners_SeeTheirOwnPagesObjects()
    {
        var pages = Load("""
            c.addEventListener('click', function (e) { seen.push(this === c, e.target === c, e.currentTarget === c, window.event === e); });
            d.addEventListener('click', function (e) {
              const path = e.composedPath();
              seen.push(this === d, e.target === c, e.currentTarget === d, path[0] === c, path.at(-2) === d, path.at(-1) === f.contentWindow);
            });
            f.contentWindow.addEventListener('click', e => seen.push(e.currentTarget === f.contentWindow));
            """);
        pages.Parent.Execute("c.click();");
        Equal(string.Join(",", Enumerable.Repeat("true", 11)), pages.Seen);
        Equal("", Errors(pages.Child) + Errors(pages.Parent));
        Equal("undefined", pages.Parent.RawEngine.Evaluate("String(window.event)").ToString());
    }

    [Test]
    public static void ParentListeners_CanCancelRunOnceAndBeRemoved()
    {
        var pages = Load("""
            const gone = () => seen.push('removed');
            d.addEventListener('click', gone);
            d.removeEventListener('click', gone);
            d.addEventListener('click', () => seen.push('once'), { once: true });
            d.addEventListener('click', e => { seen.push(e.target.checked); e.preventDefault(); });
            """);
        pages.Child.Execute("document.getElementById('c').click(); document.getElementById('c').click();");
        Equal("once,true,true", pages.Seen);
        Equal("false", pages.Child.RawEngine.Evaluate("String(document.getElementById('c').checked)").ToString());
    }

    [Test]
    public static void ParentListeners_ReportErrorsToTheirOwnWindow()
    {
        var pages = Load("""
            c.addEventListener('click', () => { throw new Error('boom'); });
            c.addEventListener('click', () => seen.push('next'));
            """);
        pages.Child.Execute("document.getElementById('c').click();");
        Equal("next", pages.Seen);
        Contains("boom", Errors(pages.Parent));
        Equal("", Errors(pages.Child));
    }

    [Test]
    public static void ParentListeners_SettleTheirPromisesWithTheEvent()
    {
        var pages = Load("c.addEventListener('click', () => { Promise.resolve().then(() => seen.push('then')); });");
        // Only the frame runs a script here, so nothing else would run the parent's promise jobs.
        pages.Child.Execute("document.getElementById('c').click();");
        Equal("then", pages.Seen);
    }

    [Test]
    public static void FrameListeners_RunInTheParentUntilTheFrameIsGone()
    {
        var pages = Load("p.addEventListener('click', () => seen.push('parent'));");
        pages.Child.Execute("""
            globalThis.seen = [];
            const p = parent.document.getElementById('p');
            p.addEventListener('click', e => seen.push(e.target === p, e.currentTarget === p));
            parent.document.addEventListener('click', e => seen.push(e.composedPath().at(-1) === parent));
            """);
        pages.Parent.Execute("p.click();");
        Equal("true,true,true", pages.Child.RawEngine.Evaluate("seen.join()").ToString());
        // A page that is gone runs no script, and its leftover listeners are not the parent's errors.
        pages.Child.Dispose();
        pages.Parent.Execute("seen = []; p.click();");
        Equal("parent", pages.Seen);
        Equal("", Errors(pages.Parent));
    }

    /// <summary>What a parent listener logs about the detail of a custom event the frame sends.</summary>
    private static string LogOfDetail(string detail, string log)
    {
        var pages = Load($"d.addEventListener('note', e => seen.push({log}));");
        pages.Child.Execute($"c.dispatchEvent(new CustomEvent('note', {{ bubbles: true, detail: {detail} }}));");
        Equal("", Errors(pages.Child) + Errors(pages.Parent));
        return pages.Seen;
    }

    [Test]
    public static void Detail_ObjectsAndArraysAreReadable()
    {
        Equal("""{"a":1,"b":[true,null,"x"],"c":{"d":2}}""",
            LogOfDetail("{ a: 1, b: [true, null, 'x'], c: { d: 2 } }", "JSON.stringify(e.detail)"));
        Equal("true,3", LogOfDetail("[1, 2, 3]", "[Array.isArray(e.detail), e.detail.length]"));
        Equal("1970,v,true,true", LogOfDetail("{ when: new Date(0), map: new Map([['k', 'v']]), nan: NaN, inf: -Infinity }",
            "[e.detail.when.getUTCFullYear(), e.detail.map.get('k'), Number.isNaN(e.detail.nan), e.detail.inf === -Infinity]"));
        Equal("true", LogOfDetail("(() => { const o = {}; o.self = o; return o; })()", "e.detail.self === e.detail"));
        Equal("7", LogOfDetail("new (class Point { x = 7; s = Symbol(); })()", "e.detail.x"));
    }

    [Test]
    public static void Detail_KeepsElementsAndWindows() =>
        Equal("true,true,true", LogOfDetail("{ el: c, list: [document], win: window }",
            "[e.detail.el === c, e.detail.list[0] === d, e.detail.win === f.contentWindow]"));

    [Test]
    public static void Detail_FunctionsRunInTheirOwnPage()
    {
        var pages = Load("d.addEventListener('note', e => seen.push(e.detail.add(2, 3), e.detail.tag(c)));");
        pages.Child.Execute("""
            globalThis.calls = 0;
            c.dispatchEvent(new CustomEvent('note', { bubbles: true, detail: { add(a, b) { calls++; return a + b; }, tag: el => el === c } }));
            """);
        Equal("5,true", pages.Seen);
        Equal("1", pages.Child.RawEngine.Evaluate("calls").ToString());
        Equal("9", LogOfDetail("x => x * x", "e.detail(3)"));
    }

    [Test]
    public static void Detail_IsOneCopyPerEvent()
    {
        // The parent's listeners share the copy; the frame keeps its own object.
        var pages = Load("""
            c.addEventListener('note', e => { e.detail.n++; seen.push(e.detail === e.detail); });
            d.addEventListener('note', e => seen.push(e.detail.n));
            """);
        pages.Child.Execute("""
            globalThis.sent = { n: 1 };
            document.addEventListener('note', e => { globalThis.same = e.detail === sent; });
            for (let i = 0; i < 2; i++) { c.dispatchEvent(new CustomEvent('note', { bubbles: true, detail: sent })); sent.n = 10; }
            """);
        Equal("true,2,true,11", pages.Seen);
        Equal("true,10", pages.Child.RawEngine.Evaluate("[same, sent.n].join()").ToString());
    }

    [Test]
    public static void Detail_FromTheParentIsReadableInTheFrame()
    {
        var pages = Load("");
        pages.Child.Execute("globalThis.seen = []; c.addEventListener('note', e => seen.push(e.detail.a.b, e.detail.el === c, e.detail.twice(4)));");
        pages.Parent.Execute("c.dispatchEvent(new CustomEvent('note', { detail: { a: { b: 'deep' }, el: c, twice: n => n * 2 } }));");
        Equal("deep,true,8", pages.Child.RawEngine.Evaluate("seen.join()").ToString());
        Equal("", Errors(pages.Child) + Errors(pages.Parent));
    }
}
