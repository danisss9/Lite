using Lite;
using Lite.QuickJs;
using Lite.Scripting;
using Lite.Scripting.Dom;
using Lite.Scripting.Runtime;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Pins the cross-agent patch requests S3 applied in batch 4
/// (rulings-batch-s3-4.md): S4's P-S4-1 auxiliary-engine pumping and P-S4-2 dynamic-member
/// set trap, S5's PR-S5-1 Option constructor global and PR-S5-3 JS Date interop.
///
/// Both ways per the truth rules: each positive pin carries the negative assertion that
/// fails when the mechanism is wrong (a set that never reaches the host, an auxiliary
/// engine drained twice or never, an Option that grows default attributes, a Date that
/// is not a real Date instance).</summary>
public static class Html5BatchS3InteropPatchTests
{
    private static JsEngine Parsed(string html)
    {
        var engine = Parser.ParseChildPage(html, isSrcdoc: true, "http://test/", 800, 600).Engine!;
        JsEngine.Instance = engine;
        return engine;
    }

    private static void Run(JsEngine engine, string js) => engine.RawEngine.Execute(js);

    private static string Eval(JsEngine engine, string expr) => engine.RawEngine.Evaluate(expr).ToString() ?? "";

    // ---- PR-S5-1: Option constructor global ----

    [Test]
    public static void Option_NoArgumentsGrowsNothing()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            var o = new Option();
            globalThis.out = [o instanceof HTMLOptionElement, o.hasChildNodes(),
              o.hasAttribute('value'), o.hasAttribute('selected'),
              o.textContent, o.value, Object.getPrototypeOf(o) === HTMLOptionElement.prototype,
              Option.prototype === HTMLOptionElement.prototype].join('|');
            """);
        Equal("true|false|false|false|||true|true", Eval(engine, "out"));
    }

    [Test]
    public static void Option_TextValueAndFalsyArguments()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            var a = new Option('text', 'value');
            var b = new Option(false, false);
            var c = new Option(undefined, undefined);
            var d = new Option('', '');
            globalThis.out = [
              a.childNodes.length + ':' + a.childNodes[0].data + ':' + a.getAttribute('value'),
              b.childNodes.length + ':' + b.childNodes[0].data + ':' + b.getAttribute('value'),
              c.hasChildNodes() + ':' + c.hasAttribute('value'),
              d.hasChildNodes() + ':' + d.hasAttribute('value') + ':' + d.getAttribute('value'),
            ].join('|');
            """);
        // false stringifies to "false" (WebIDL DOMString); undefined skips both;
        // an empty value still sets the attribute (negative: no spurious text node).
        Equal("1:text:value|1:false:false|false:false|false:true:", Eval(engine, "out"));
    }

    [Test]
    public static void Option_DefaultSelectedSetsAttributeOnly()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            var a = new Option('t', 'v', true);
            var b = new Option('t', 'v', 0);
            var c = new Option('t', 'v', {});
            globalThis.out = [a.hasAttribute('selected'), a.getAttribute('selected'),
              b.hasAttribute('selected'), c.hasAttribute('selected')].join('|');
            """);
        // JS truthiness is WebIDL ToBoolean: 0 falsy, {} truthy. Selectedness itself
        // (the `selected` IDL) is S2's element state — pinned when that lands.
        Equal("true||false|true", Eval(engine, "out"));
    }

    // ---- PR-S5-3: JS Date interop ----

    private sealed class DateHost
    {
        public object? When => new DateTimeOffset(2026, 12, 22, 0, 0, 0, TimeSpan.Zero);
    }

    [Test]
    public static void CreateDate_ReturnsRealDateInstance()
    {
        using var engine = new Engine();
        var host = new DateHost();
        engine.SetValue("host", host);
        // The DateTimeOffset property converts natively (PR-S5-3); the explicit
        // CreateDate seam is exercised through the same realm.
        Equal("true|true|0", engine.Evaluate("""
            (() => {
              const d = host.When;
              return [d instanceof Date, typeof d.getTime === 'function',
                d.getTime() === Date.UTC(2026, 11, 22) ? 0 : 1].join('|');
            })()
            """).ToString());
    }

    [Test]
    public static void CreateDate_SeamRoundTripsEpochMilliseconds()
    {
        using var engine = new Engine();
        var jsValue = engine.CreateDate(1766880000000);
        engine.SetValue("d", jsValue);
        Equal("1766880000000|true",
            engine.Evaluate("d.getTime() + '|' + (d instanceof Date)").ToString());
    }

    // ---- P-S4-2: dynamic-member set trap ----

    private sealed class DynamicHost : IJsDynamicMembers
    {
        public readonly Dictionary<string, string> Sets = new();
        public QuickJsValue GetMember(QuickJsRealm requesting, string name) =>
            requesting.String("get:" + name);
        public bool TrySetMember(QuickJsRealm requesting, string name, QuickJsValue value)
        {
            Sets[name] = value.AsString();
            return true;
        }
    }

    private sealed class PassiveDynamicHost : IJsDynamicMembers
    {
        public QuickJsValue GetMember(QuickJsRealm requesting, string name) =>
            requesting.String("get:" + name);
        // No TrySetMember override: the interface default returns false and the set
        // must fall through to an ordinary wrapper expando.
    }

    [Test]
    public static void DynamicMembers_SetTrapRoutesToHost()
    {
        using var engine = new Engine();
        var host = new DynamicHost();
        engine.SetValue("h", host);
        var read = engine.Evaluate("""
            (() => {
              const before = h.foo;   // get trap answers undeclared names
              h.onload = 'bar';       // set trap routes to TrySetMember
              return before + '|' + h.onload;
            })()
            """).ToString();
        // The set reached the host (C#-side assertion)...
        True(host.Sets.TryGetValue("onload", out var set) && set == "bar",
            "the set must reach the host through TrySetMember");
        // ...and created NO wrapper expando: the read-back answers through the get
        // trap, not the stored value (negative way: a fall-through set would read 'bar').
        Equal("get:foo|get:onload", read);
    }

    [Test]
    public static void DynamicMembers_DefaultSetFallsThroughToExpando()
    {
        using var engine = new Engine();
        engine.SetValue("h", new PassiveDynamicHost());
        // Negative way: a host that does not implement TrySetMember keeps the old
        // behavior — the set lands as a wrapper expando, readable back, and the get
        // trap still answers undeclared names.
        Equal("get:foo|expando|get:bar", engine.Evaluate("""
            (() => {
              const before = h.foo;
              h.onload = 'expando';
              return [before, h.onload, h.bar].join('|');
            })()
            """).ToString());
    }

    // ---- P-S4-1: auxiliary engines join NestedEngines ----

    [Test]
    public static void NestedEngines_YieldsAuxiliaryEnginesFromTopLevelOnly()
    {
        var pageA = Parser.ParseChildPage("<!doctype html><body></body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        var pageB = Parser.ParseChildPage("<!doctype html><body></body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        var top = pageA.Engine!;
        var aux = pageB.Engine!;
        JsEngine.Instance = top;

        // No auxiliary registered: the walk answers empty (negative way).
        Equal(0, top.NestedEngines().Count());

        AuxiliaryBrowsingContexts.Register(top, aux, pageB, "popup", top);

        // The top-level engine yields the auxiliary exactly once...
        Equal(1, top.NestedEngines().Count());
        True(ReferenceEquals(top.NestedEngines().First(), aux));
        // ...and the auxiliary itself yields nothing back (no double-drain per member).
        Equal(0, aux.NestedEngines().Count());
    }
}
