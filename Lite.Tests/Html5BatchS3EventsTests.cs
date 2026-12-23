using Lite;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Pins the S3 batch-2 dom/events dispatch fixes (rulings-batch-s3-2.md):
/// the handleEvent validation at dispatch time (DOM §2.9 inner invoke), composedPath()
/// with its target-first path, the per-interface event constructor subclasses with their
/// IDL defaults and the Window? view check, derived-class constructor splicing
/// (class Sub extends Event / EventTarget), the Event→EventTarget prototype chain, the
/// realm-shared isTrusted getter, and the double-precision wheel deltas.
///
/// Both ways: each positive pin carries the negative assertion that fails when the
/// mechanism is wrong (a silent non-callable handleEvent, an empty or wrongly-ordered
/// path, a missing instanceof link, a per-instance getter).</summary>
public static class Html5BatchS3EventsTests
{
    // ParseChildPage restores the previous JsEngine.Instance when it returns (it must, for
    // iframe child pages); the conformance runner sets the singleton to the page's engine
    // while scripts run, and paths like JsEventTarget.dispatchEvent read it. Mirror that
    // here so the pins exercise the same environment the WPT runs do.
    private static JsEngine Parsed(string html)
    {
        var engine = Parser.ParseChildPage(html, isSrcdoc: true, "http://test/", 800, 600).Engine!;
        JsEngine.Instance = engine;
        return engine;
    }

    private static void Run(JsEngine engine, string js) => engine.RawEngine.Execute(js);

    private static string Eval(JsEngine engine, string expr) => engine.RawEngine.Evaluate(expr).ToString() ?? "";

    private static JsEngine Blank() => Parsed("<!doctype html><body></body></html>");

    // ---- handleEvent validation (DOM §2.9 inner invoke) ----

    [Test]
    public static void HandleEvent_NonCallableThrowsTypeErrorAsUncaughtError()
    {
        var engine = Blank();
        Run(engine, """
            var target = document.createElement('div');
            var seen = [];
            window.addEventListener('error', function (e) {
              seen.push(e.error && e.error.constructor === TypeError && e.error.name === 'TypeError'
                ? 'TypeError' : 'other');
              e.preventDefault();
            });
            target.addEventListener('foo', { handleEvent: 42 });
            target.dispatchEvent(new Event('foo'));
            target.addEventListener('bar', {});
            target.dispatchEvent(new Event('bar'));
            globalThis.out = seen.join('|');
            """);
        // Both the truthy-non-callable and the absent handleEvent raise; a silent
        // no-op (the old behavior) leaves out empty.
        Equal("TypeError|TypeError", Eval(engine, "out"));
    }

    [Test]
    public static void HandleEvent_ThrowingGetterPropagatesExactValue()
    {
        var engine = Blank();
        Run(engine, """
            var target = document.createElement('div');
            var exact = { name: 'test' };
            var seen = null;
            window.addEventListener('error', function (e) { seen = e.error; e.preventDefault(); });
            target.addEventListener('foo', {
              get handleEvent() { throw exact; }
            });
            target.dispatchEvent(new Event('foo'));
            globalThis.out = seen === exact ? 'exact' : 'other';
            """);
        Equal("exact", Eval(engine, "out"));
    }

    [Test]
    public static void HandleEvent_CalledWithListenerAsThis()
    {
        var engine = Blank();
        Run(engine, """
            var target = document.createElement('div');
            var listener = { handleEvent: function (e) { globalThis.out = this === listener && e.type === 'foo' ? 'ok' : 'bad'; } };
            target.addEventListener('foo', listener);
            target.dispatchEvent(new Event('foo'));
            """);
        Equal("ok", Eval(engine, "out"));
    }

    // ---- composedPath (DOM §2.9) ----

    [Test]
    public static void ComposedPath_NodeDispatchIsTargetFirst()
    {
        var engine = Parsed("<!doctype html><body><div id=outer><p id=inner>x</p></div></body></html>");
        Run(engine, """
            var t = document.getElementById('inner');
            var during = null;
            t.addEventListener('x', function (e) {
              during = e.composedPath().map(function (n) {
                return n === window ? 'window'
                  : n === document ? 'document'
                  : n.id || n.tagName;
              }).join('>');
            });
            t.dispatchEvent(new Event('x', { bubbles: true }));
            globalThis.out = during;
            globalThis.after = (function () {
              var e = new Event('z');
              t.dispatchEvent(e);
              return e.composedPath().length;
            })();
            """);
        Equal("inner>outer>BODY>HTML>document>window", Eval(engine, "out"));
        Equal("0", Eval(engine, "after"));
    }

    [Test]
    public static void ComposedPath_StandaloneTargetIsJustItself()
    {
        var engine = Blank();
        Run(engine, """
            var target = new EventTarget();
            var e = new Event('foo');
            var during = null;
            target.addEventListener('foo', function (ev) {
              during = ev.composedPath().length === 1 && ev.composedPath()[0] === target;
            });
            target.dispatchEvent(e);
            globalThis.out = (during ? 'during-ok' : 'during-bad') + '|' + e.composedPath().length;
            """);
        Equal("during-ok|0", Eval(engine, "out"));
    }

    // ---- per-interface event constructors ----

    [Test]
    public static void UiEvent_DetailDefaultsToZeroAndViewIsWindowChecked()
    {
        var engine = Blank();
        Run(engine, """
            var a = new UIEvent('t');
            var b = new UIEvent('t', {});
            var c = new UIEvent('t', { detail: 7, view: window });
            var threw = '';
            try { new UIEvent('t', { view: 7 }); } catch (e) {
              threw = e && e.constructor === TypeError ? 'TypeError' : 'other';
            }
            globalThis.out = [a.detail, b.detail, c.detail, c.view === window, threw,
              a instanceof UIEvent, a instanceof Event, a instanceof EventTarget].join('|');
            """);
        Equal("0|0|7|true|TypeError|true|true|false", Eval(engine, "out"));
    }

    [Test]
    public static void MouseEvent_ChainsThroughUiEventAndCarriesCoordinates()
    {
        var engine = Blank();
        Run(engine, """
            var e = new MouseEvent('t', { screenX: 40, buttons: 2, clientX: 5, detail: 3 });
            globalThis.out = [e.screenX, e.buttons, e.clientX, e.detail,
              e instanceof MouseEvent, e instanceof UIEvent, e instanceof Event,
              Object.prototype.toString.call(e)].join('|');
            """);
        Equal("40|2|5|3|true|true|true|[object MouseEvent]", Eval(engine, "out"));
    }

    [Test]
    public static void KeyboardEvent_CarriesTheFullInitSurface()
    {
        var engine = Blank();
        Run(engine, """
            var e = new KeyboardEvent('t', { key: 'a', code: 'KeyA', location: 1, repeat: true,
              isComposing: true, charCode: 97, keyCode: 65, which: 65 });
            var d = new KeyboardEvent('t');
            globalThis.out = [e.key, e.code, e.location, e.repeat, e.isComposing, e.charCode,
              e.keyCode, e.which, d.location, d.repeat, d.which].join('|');
            """);
        Equal("a|KeyA|1|true|true|97|65|65|0|false|0", Eval(engine, "out"));
    }

    [Test]
    public static void WheelEvent_DeltasRoundTripAsDoubles()
    {
        var engine = Blank();
        Run(engine, """
            var e = new WheelEvent('t', { deltaX: 3.1, deltaY: -2.5, deltaMode: 1 });
            globalThis.out = [e.deltaX, e.deltaY, e.deltaMode, e instanceof WheelEvent,
              e instanceof MouseEvent].join('|');
            """);
        Equal("3.1|-2.5|1|true|true", Eval(engine, "out"));
    }

    [Test]
    public static void CompositionEvent_CarriesData()
    {
        var engine = Blank();
        Run(engine, """
            var e = new CompositionEvent('t', { data: 'x' });
            globalThis.out = [e.data, new CompositionEvent('t').data, e instanceof CompositionEvent,
              e instanceof UIEvent].join('|');
            """);
        Equal("x||true|true", Eval(engine, "out"));
    }

    // ---- derived-class constructor splicing ----

    [Test]
    public static void SubclassedEvent_ExtendsEventWithOwnMembers()
    {
        var engine = Blank();
        Run(engine, """
            class Sub extends Event {
              constructor(name, props) {
                super(name, props);
                this.customProp = props && 'customProp' in props ? props.customProp : 5;
              }
              get fixedProp() { return 17; }
            }
            var a = new Sub('t');
            var b = new Sub('t', { bubbles: true, customProp: 8 });
            globalThis.out = [a instanceof Sub, a instanceof Event, a.customProp, a.fixedProp,
              b.customProp, b.bubbles, b instanceof Sub].join('|');
            """);
        Equal("true|true|5|17|8|true|true", Eval(engine, "out"));
    }

    [Test]
    public static void SubclassedEventTarget_WorksThroughInheritedMethods()
    {
        var engine = Blank();
        Run(engine, """
            class Nicer extends EventTarget {
              on(...args) { this.addEventListener(...args); }
              dispatch(type) { this.dispatchEvent(new Event(type)); }
            }
            var t = new Nicer();
            var calls = 0;
            t.on('foo', function () { calls++; });
            t.dispatch('foo');
            t.dispatch('foo');
            globalThis.out = calls + '|' + (t instanceof Nicer) + '|' + (t instanceof EventTarget);
            """);
        Equal("2|true|true", Eval(engine, "out"));
    }

    // ---- interface hierarchy and shared accessors ----

    [Test]
    public static void Event_IsNotAnEventTarget()
    {
        // DOM §2.2 declares `interface Event` with no parent, so events have no addEventListener.
        var engine = Blank();
        Run(engine, """
            var e = new Event('t');
            globalThis.out = [e instanceof Event, e instanceof EventTarget,
              EventTarget.prototype.isPrototypeOf(Event.prototype), 'addEventListener' in e].join('|');
            """);
        Equal("true|false|false|false", Eval(engine, "out"));
    }

    [Test]
    public static void IsTrusted_UsesOneSharedGetterPerRealm()
    {
        var engine = Blank();
        Run(engine, """
            var d1 = Object.getOwnPropertyDescriptor(new Event('x'), 'isTrusted');
            var d2 = Object.getOwnPropertyDescriptor(new Event('x'), 'isTrusted');
            globalThis.out = [typeof d1.get, d1.get === d2.get, new Event('x').isTrusted,
              d1.set === undefined].join('|');
            """);
        Equal("function|true|false|true", Eval(engine, "out"));
    }
}
