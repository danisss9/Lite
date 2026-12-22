using Lite.Scripting;
using Lite.Scripting.Dom;
using Lite.Scripting.Runtime;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Pins the iterable-host-object projection (the <see cref="IJsIterable"/> seam in
/// QuickJsInterop): a host object with a WebIDL iterable declaration answers
/// <c>Symbol.iterator</c> — on its interface prototype when the wrapper is branded into one,
/// as an own property otherwise — so <c>[...host]</c>, <c>Array.from(host)</c> and
/// <c>for…of</c> enumerate its entries WITHOUT the host type exposing an indexer.
///
/// Both ways, per the truth rules: the positive fixtures assert the entries arrive in order
/// as <c>[name, value]</c> arrays, and the negative fixtures assert what must NOT happen —
/// no indexed property (<c>host[0]</c> stays undefined, the reason this seam exists instead
/// of an indexer), no iterator on a host object that never declared one, no pollution of the
/// shared host prototype (Object.prototype), no script-visible <c>GetIteratorEntries</c>
/// member, and a catchable TypeError when the iterator is called with a foreign receiver.
/// Each negative fixture fails if the projection is implemented as a blanket "every host
/// object is iterable".</summary>
public static class Html5IterableHostObjectTests
{
    /// <summary>A host object with an iterable declaration and no indexer. Implements
    /// <see cref="IJsIterable"/> IMPLICITLY on purpose: the binder must still refuse to
    /// expose <c>GetIteratorEntries</c> as a script member.</summary>
    private sealed class IterableHost : IJsIterable
    {
        private readonly List<object?[]> _entries = [];
        public void Add(string name, string value) => _entries.Add([name, value]);
        public IEnumerable<object?> GetIteratorEntries() => _entries;
    }

    private sealed class PlainHost
    {
        public int value { get; set; }
    }

    /// <summary>Vehicle for the interface-prototype path: <c>WebIdlInterfaces.For</c> answers
    /// "Event" for any <see cref="JsEvent"/>, so exposing this in a page engine brands the
    /// wrapper into <c>Event.prototype</c> — no product TypeMap row needed.</summary>
    private sealed class IterableEvent : JsEvent, IJsIterable
    {
        private readonly List<object?[]> _entries = [];
        public IterableEvent() : base("iter") { }
        public void Add(string name, string value) => _entries.Add([name, value]);
        public IEnumerable<object?> GetIteratorEntries() => _entries;
    }

    private static JsEngine Parsed(string html) =>
        Parser.ParseChildPage(html, isSrcdoc: true, "http://test/", 800, 600).Engine!;

    // ---- own-property path (bare Engine: no interface bootstrap installed) ----

    [Test]
    public static void IterableHost_SpreadYieldsEntriesInOrder()
    {
        using var engine = new Engine();
        var host = new IterableHost();
        host.Add("a", "1");
        host.Add("b", "2");
        host.Add("a", "3"); // a duplicate key is kept, in insertion order
        engine.SetValue("host", host);
        Equal("a=1|b=2|a=3",
            engine.Evaluate("[...host].map(e => e.join('=')).join('|')").ToString());
    }

    [Test]
    public static void IterableHost_ForOfAndArrayFromEnumerate()
    {
        using var engine = new Engine();
        var host = new IterableHost();
        host.Add("k", "v");
        engine.SetValue("host", host);
        Equal("k=v|k=v", engine.Evaluate("""
            (() => {
              const seen = [];
              for (const e of host) seen.push(e.join('='));
              seen.push(Array.from(host).map(e => e.join('=')).join(','));
              return seen.join('|');
            })()
            """).ToString());
    }

    [Test]
    public static void IterableHost_IteratorProtocolShape()
    {
        using var engine = new Engine();
        var host = new IterableHost();
        host.Add("a", "1");
        host.Add("b", "2");
        engine.SetValue("host", host);
        Equal("false|true|a,1|false|true|b,2|true", engine.Evaluate("""
            (() => {
              const it = host[Symbol.iterator]();
              const r1 = it.next(), r2 = it.next(), r3 = it.next();
              return [r1.done, it[Symbol.iterator]() === it, r1.value.join(','),
                      r2.done, r3.done, r2.value.join(','), r3.value === undefined].join('|');
            })()
            """).ToString());
    }

    [Test]
    public static void IterableHost_ExposesNoIndexer()
    {
        // The spec guard this seam exists for: iteration must not come from an indexed
        // property — in a browser formData[0] is undefined. An indexer-based "fix"
        // fails this fixture.
        using var engine = new Engine();
        var host = new IterableHost();
        host.Add("a", "1");
        engine.SetValue("host", host);
        Equal("undefined|undefined|false", engine.Evaluate("""
            [typeof host[0], typeof host['0'], '0' in host].join('|')
            """).ToString());
    }

    [Test]
    public static void IterableHost_IteratorMethodIsNotBoundByName()
    {
        // Both-ways guard for the binder exclusion: even an IMPLICIT IJsIterable
        // implementation must not surface GetIteratorEntries as a script member.
        using var engine = new Engine();
        var host = new IterableHost();
        engine.SetValue("host", host);
        Equal("undefined|undefined", engine.Evaluate("""
            [typeof host.GetIteratorEntries, typeof host.getIteratorEntries].join('|')
            """).ToString());
    }

    [Test]
    public static void NonIterableHost_GainsNoIterator()
    {
        // Negative way: expose the iterable host FIRST — its installation must not leak
        // onto the shared host prototype — then confirm a plain host answers nothing.
        using var engine = new Engine();
        var host = new IterableHost();
        host.Add("a", "1");
        engine.SetValue("iterable", host);
        engine.SetValue("plain", new PlainHost());
        Equal("undefined|false", engine.Evaluate("""
            [typeof plain[Symbol.iterator],
             Object.prototype.hasOwnProperty.call(Object.prototype, Symbol.iterator)].join('|')
            """).ToString());
        Equal("TypeError", engine.Evaluate("""
            (() => { try { [...plain]; return 'no-throw'; }
                     catch (e) { return e instanceof TypeError ? 'TypeError' : 'other'; } })()
            """).ToString());
    }

    [Test]
    public static void IterableHost_IteratorThrowsOnForeignReceiver()
    {
        using var engine = new Engine();
        var host = new IterableHost();
        host.Add("a", "1");
        engine.SetValue("host", host);
        engine.SetValue("plain", new PlainHost());
        Equal("TypeError|TypeError", engine.Evaluate("""
            (() => {
              const f = host[Symbol.iterator];
              // testharness's assert_throws_js compares e.constructor === TypeError and
              // e.name — the shape JsErrors.Native builds — never instanceof.
              const attempt = (recv) => {
                try { f.call(recv); return 'no-throw'; }
                catch (e) {
                  return e && e.constructor === TypeError && e.name === 'TypeError'
                    ? 'TypeError' : 'other';
                }
              };
              return [attempt({}), attempt(plain)].join('|');
            })()
            """).ToString());
    }

    // ---- interface-prototype path (page engine: the bootstrap is installed) ----

    [Test]
    public static void IterableHost_ProjectsOntoInterfacePrototype()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        var host = new IterableEvent();
        host.Add("a", "1");
        host.Add("b", "2");
        engine.RawEngine.SetValue("iterEvt", host);
        engine.RawEngine.Execute("""
            globalThis.out = [
              Object.getPrototypeOf(iterEvt) === Event.prototype,
              iterEvt instanceof Event,
              Object.prototype.hasOwnProperty.call(Event.prototype, Symbol.iterator),
              [...iterEvt].map(e => e.join('=')).join('|'),
              typeof iterEvt[0],
            ].join('~');
            """);
        Equal("true~true~true~a=1|b=2~undefined", engine.RawEngine.Evaluate("out").ToString());
    }

    [Test]
    public static void IterablePrototype_RejectsNonIterableReceiver()
    {
        // Negative way on the shared prototype: a plain Event chains into the same
        // Event.prototype that now carries Symbol.iterator, but the receiver check must
        // still refuse it — the projection must not become "every host object iterates".
        var engine = Parsed("<!doctype html><body></body></html>");
        var host = new IterableEvent();
        host.Add("a", "1");
        engine.RawEngine.SetValue("iterEvt", host);
        engine.RawEngine.Execute("""
            globalThis.out = (() => {
              const plain = new Event('x');
              const attempt = (fn) => {
                try { fn(); return 'no-throw'; }
                catch (e) {
                  return e && e.constructor === TypeError && e.name === 'TypeError'
                    ? 'TypeError' : 'other';
                }
              };
              return [
                attempt(() => { [...plain]; }),
                attempt(() => Event.prototype[Symbol.iterator].call(plain)),
                plain instanceof Event,
              ].join('~');
            })();
            """);
        Equal("TypeError~TypeError~true", engine.RawEngine.Evaluate("out").ToString());
    }

    [Test]
    public static void UnbrandedHostInPageEngine_GetsOwnIteratorOnly()
    {
        // A host type with no interface name cannot project onto a class prototype; it
        // gets an own-property iterator, and Object.prototype must stay clean.
        var engine = Parsed("<!doctype html><body></body></html>");
        var host = new IterableHost();
        host.Add("a", "1");
        engine.RawEngine.SetValue("host", host);
        engine.RawEngine.Execute("""
            globalThis.out = [
              Object.prototype.hasOwnProperty.call(host, Symbol.iterator),
              [...host].map(e => e.join('=')).join('|'),
              Object.prototype.hasOwnProperty.call(Object.prototype, Symbol.iterator),
            ].join('~');
            """);
        Equal("true~a=1~false", engine.RawEngine.Evaluate("out").ToString());
    }
}
