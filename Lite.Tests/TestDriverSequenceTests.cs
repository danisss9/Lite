using Lite;
using Lite.Models;
using Lite.Platform;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// Multi-step pointer sequences through the testdriver bridge — the shape
/// <c>new test_driver.Actions().pointerMove(...).send()</c> produces, and what
/// <c>uievents/order-of-events/mouse-events/{mouseover-out,mouseevents-mousemove,
/// mousemove-across,mousemove-between}.html</c> assert against. Those four pages hang at the
/// harness kill budget rather than failing, so the question this file answers is whether the
/// bridge dispatches a sequence (<c>mouseover</c>/<c>mouseout</c> as the hit target changes, plus
/// <c>mousemove</c> at each point) or whether nothing arrives and the page waits forever.
/// </summary>
public static class TestDriverSequenceTests
{
    private static JsEngine Load(string html)
    {
        var page = Parser.ParseChildPage(html, isSrcdoc: true, "http://driver.test/", 500, 300);
        var window = new BrowserWindow("http://driver.test/");
        var engine = window.RunHeadless(new HeadlessHost(), page);
        TestDriverBridge.Register(engine!, window);
        return engine!;
    }

    private static void Drive(JsEngine engine, string opJson) =>
        engine.Execute($"__lite_testdriver(JSON.stringify({opJson}))");

    private const string TwoBoxes =
        "<div id='outer' style='position:absolute;left:0;top:0;width:200px;height:200px'>" +
        "<div id='inner' style='position:absolute;left:50px;top:50px;width:100px;height:100px'></div>" +
        "</div>";

    [Test]
    public static void PointerSequence_DispatchesMoveAndBoundaryEventsToChangingTargets()
    {
        var engine = Load(TwoBoxes);
        engine.Execute("""
            window.seen = [];
            ['mouseover', 'mouseout', 'mousemove'].forEach(function (type) {
              document.addEventListener(type, function (e) {
                var id = e.target && e.target.id ? e.target.id : (e.target === document ? 'document' : '?');
                seen.push(type + ':' + id + '@' + Math.round(e.clientX) + ',' + Math.round(e.clientY));
              });
            });
            """);

        // The vendor shim refreshes hit regions before a gesture, exactly like the real one.
        Drive(engine, "{op: 'refresh'}");
        // inner centre → inner edge (still inner) → outer (leaving inner) → back into inner.
        Drive(engine, "{op: 'pointer', kind: 'move', x: 100, y: 100}");
        Drive(engine, "{op: 'pointer', kind: 'move', x: 60, y: 60}");
        Drive(engine, "{op: 'pointer', kind: 'move', x: 20, y: 20}");
        Drive(engine, "{op: 'pointer', kind: 'move', x: 100, y: 100}");
        engine.DrainTree();

        var log = engine.RawEngine.GetValue("seen").ToString();
        // The first move makes inner the target; each later move is a mousemove at the new point,
        // with mouseout/mouseover only when the hit target changes (2 → 3, 3 → 4).
        Contains("mouseover:inner@100,100", log);
        Contains("mousemove:inner@60,60", log);
        Contains("mouseout:inner", log);
        Contains("mouseover:outer@20,20", log);
        Contains("mouseover:inner@100,100", log);
    }

    [Test]
    public static void PointerSequence_CarriesClientCoordinatesAndIsTrusted()
    {
        // A page that scrolled, or a listener reading pageX, would confuse a target-only
        // assertion; the coordinate and the trusted flag are part of what the four pages above
        // assert, so pin them separately (one listener on one element, so no bubbling noise).
        var engine = Load(TwoBoxes);
        engine.Execute("""
            window.moves = [];
            document.getElementById('outer').addEventListener('mousemove', function (e) {
              moves.push(Math.round(e.clientX) + ',' + Math.round(e.clientY) + ',' + e.isTrusted);
            });
            """);
        Drive(engine, "{op: 'refresh'}");
        Drive(engine, "{op: 'pointer', kind: 'move', x: 7, y: 9}");
        Drive(engine, "{op: 'pointer', kind: 'move', x: 0, y: 0}");
        engine.DrainTree();
        Equal("7,9,true,0,0,true", engine.RawEngine.GetValue("moves").ToString());
    }

    [Test]
    public static void BoundaryEvents_CarryTheRelatedTarget()
    {
        // UI Events §3.5: mouseout's relatedTarget is the element entered, mouseover's is the one
        // left, mouseleave/mouseenter carry the same counterpart, and a pointer that leaves the page
        // altogether reports null. A page asserting the pair could not pass before this.
        var engine = Load(TwoBoxes);
        engine.Execute("""
            window.pairs = [];
            function id(e) { return e.relatedTarget === null ? 'null' : (e.relatedTarget.id || '?'); }
            ['mouseover', 'mouseout', 'mouseenter', 'mouseleave'].forEach(function (type) {
              document.getElementById('outer').addEventListener(type, function (e) {
                pairs.push(type + ':' + (e.target.id || '?') + '>' + id(e));
              });
            });
            """);
        Drive(engine, "{op: 'refresh'}");
        Drive(engine, "{op: 'pointer', kind: 'move', x: 100, y: 100}");   // into inner
        Drive(engine, "{op: 'pointer', kind: 'move', x: 20, y: 20}");     // inner -> outer
        Drive(engine, "{op: 'pointer', kind: 'move', x: 2000, y: 2000}"); // out of the window
        engine.DrainTree();
        var log = engine.RawEngine.GetValue("pairs").ToString();
        // Entering inner from outside: over/inner>null, and the enter chain reaches outer.
        Contains("mouseover:inner>null", log);
        Contains("mouseenter:outer>null", log);
        // inner -> outer: out/inner>outer, over/outer>inner.
        Contains("mouseout:inner>outer", log);
        Contains("mouseover:outer>inner", log);
        // Leaving the page: out/outer>null.
        Contains("mouseout:outer>null", log);
    }

    [Test]
    public static void Wheel_DispatchesACancelableWheelEventAndScrolls()
    {
        // The op the bridge was missing: wheel-basic.html and wheel-scrolling.html wait for a
        // "wheel" event under setup({explicit_timeout: true}), so without this they hang.
        var engine = Load("<div id='box' style='position:absolute;left:0;top:0;width:200px;height:100px'></div>" +
                          "<div style='height:2000px'></div>");
        engine.Execute("""
            window.seen = [];
            window.scrolled = 0;
            document.addEventListener('wheel', function (e) {
              seen.push(e.deltaY + ':' + e.isTrusted + ':' + Math.round(e.clientX) + ',' + Math.round(e.clientY));
              if (window.preventDefaultToo) e.preventDefault();
            });
            window.addEventListener('scroll', function () { scrolled++; });
            """);
        Drive(engine, "{op: 'refresh'}");
        Drive(engine, "{op: 'wheel', x: 50, y: 40, delta: -120}");
        engine.DrainTree();
        var log = engine.RawEngine.GetValue("seen").ToString();
        Contains("60:true:50,40", log);   // scrolled 60px per notch, trusted, with the client point

        // And the scroll really happened, then a prevented wheel does not scroll again.
        var before = Convert.ToDouble(engine.RawEngine.Evaluate("window.scrollY").ToObject());
        True(before > 0, $"a wheel notch should scroll the page, scrollY = {before}");
        engine.Execute("window.preventDefaultToo = true;");
        Drive(engine, "{op: 'wheel', x: 50, y: 40, delta: -120}");
        engine.DrainTree();
        var after = Convert.ToDouble(engine.RawEngine.Evaluate("window.scrollY").ToObject());
        True(Math.Abs(after - before) < 0.5, $"a prevented wheel must not scroll: {before} -> {after}");
    }
}
