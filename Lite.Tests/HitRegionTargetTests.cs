using Lite;
using Lite.Extensions;
using Lite.Models;
using Lite.Platform;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// Hit-region geometry: what a client point actually targets.
///
/// A block's hit region was registered from its <em>margin box</em>, so a block's margins
/// answered for the pointer even though CSS 2.1 §8.1 makes a margin transparent and outside the
/// element's box — a click in the gap between two paragraphs reported the paragraph above it.
/// That is `uievents/order-of-events/mouse-events/click-on-body.html`, whose page deliberately
/// exposes a 100px body-blue gap under a paragraph: the click must reach <c>&lt;body&gt;</c>.
///
/// The second defect the same page exposed: a user-agent-generated event carried a
/// <c>new JsElement(...)</c> target instead of the node's canonical wrapper
/// (<c>JsElement.For</c>), so <c>event.target === document.body</c> was false for every trusted
/// click even when the target node was right, and expandos set from script were invisible on it.
/// Both are pinned here.
public static class HitRegionTargetTests
{
    private static JsEngine Load(string html, int width = 800, int height = 600)
    {
        var page = Parser.ParseChildPage("<!doctype html>" + html, isSrcdoc: true, "http://hit.test/",
            width, height);
        var window = new BrowserWindow("http://hit.test/");
        var engine = window.RunHeadless(new HeadlessHost(), page);
        TestDriverBridge.Register(engine!, window);
        _window = window;
        return engine!;
    }

    [ThreadStatic] private static BrowserWindow? _window;

    private static void Drive(JsEngine engine, string opJson) =>
        engine.Execute($"__lite_testdriver(JSON.stringify({opJson}))");

    /// <summary>The WPT page's own markup: a paragraph with a 100px bottom margin over the blue
    /// body, and a second paragraph so the margin cannot collapse away.</summary>
    private const string ExposedBodyGap =
        "<style>html{background-color:white;margin:0}body{background-color:blue;margin:0}" +
        "#guineapig{background-color:white;margin-bottom:100px}#other{background-color:white}</style>" +
        "<p id='guineapig'>Click on the blue area below.</p><p id='other'>&nbsp;</p>";

    [Test]
    public static void ClickInAGapBetweenBlocks_TargetsTheElementBehind()
    {
        var engine = Load(ExposedBodyGap);
        // The gap is the body itself: #guineapig's bottom margin is not part of #guineapig.
        engine.Execute("""
            window.hit = [];
            document.addEventListener('click', function (e) {
              hit.push((e.target.id || e.target.nodeName) + '@' + Math.round(e.clientY));
            });
            var r = document.body.getBoundingClientRect();
            window.__mid = Math.round(r.top + r.height / 2);
            """);
        Drive(engine, "{op: 'refresh'}");
        var mid = engine.RawEngine.GetValue("__mid").ToString();
        Drive(engine, "{op: 'click', x: 400, y: " + mid + "}");
        engine.DrainTree();

        var log = engine.RawEngine.GetValue("hit").ToString();
        Equal("BODY@" + mid, log);
    }

    [Test]
    public static void ClickInsideABlock_StillTargetsThatBlock()
    {
        // The refusal must be about margins only: the paragraph's own box still takes the click.
        var engine = Load(ExposedBodyGap);
        engine.Execute("""
            window.hit = [];
            document.addEventListener('click', function (e) {
              hit.push(e.target.id || e.target.nodeName);
            });
            var r = document.getElementById('guineapig').getBoundingClientRect();
            window.__y = Math.round(r.top + r.height / 2);
            """);
        Drive(engine, "{op: 'refresh'}");
        Drive(engine, "{op: 'click', x: 20, y: " + engine.RawEngine.GetValue("__y") + "}");
        engine.DrainTree();

        Equal("guineapig", engine.RawEngine.GetValue("hit").ToString());
    }

    [Test]
    public static void TrustedClick_CarriesTheNodesCanonicalWrapper()
    {
        // `event.target === document.body` is what the WPT page asserts, and a fresh wrapper per
        // event makes it false even when the node is right. The expando proves it is one object.
        var engine = Load(ExposedBodyGap);
        engine.Execute("""
            window.same = 'unset';
            window.mark = 'unset';
            document.body.__owner = 'body-wrapper';
            document.addEventListener('click', function (e) {
              same = String(e.target === document.body);
              mark = String(e.target.__owner);
            });
            var r = document.body.getBoundingClientRect();
            window.__mid = Math.round(r.top + r.height / 2);
            """);
        Drive(engine, "{op: 'refresh'}");
        Drive(engine, "{op: 'click', x: 400, y: " + engine.RawEngine.GetValue("__mid") + "}");
        engine.DrainTree();

        Equal("true", engine.RawEngine.GetValue("same").ToString());
        Equal("body-wrapper", engine.RawEngine.GetValue("mark").ToString());
    }

    [Test]
    public static void TrustedKeyDown_CarriesTheNodesCanonicalWrapper()
    {
        // The key path had the same `new JsElement(...)`; without a focused control a key targets
        // the body (HTML §6.6.1), so the same identity assertion holds there.
        var engine = Load("<p id='p'>text</p>");
        engine.Execute("""
            window.same = 'unset';
            document.body.addEventListener('keydown', function (e) {
              same = String(e.target === document.body) + '/' + e.key + '/' + e.isTrusted;
            });
            """);
        Drive(engine, "{op: 'key', key: 'a', kind: 'down'}");
        engine.DrainTree();

        Equal("true/a/true", engine.RawEngine.GetValue("same").ToString());
    }

    [Test]
    public static void PointerOverABlocksMargin_ShowsTheCursorBehindIt()
    {
        // CSS 2.1 §18.1: the cursor belongs to the box the pointer is over. A margin is nobody's
        // box, so the frame's canvas (the root's cursor, default) answers there.
        var engine = Load("<style>body{margin:0}#guineapig{cursor:pointer;margin-bottom:100px}</style>" +
                          "<p id='guineapig'>a</p><p id='other'>b</p>");
        engine.Execute("""
            var g = document.getElementById('guineapig').getBoundingClientRect();
            var b = document.body.getBoundingClientRect();
            window.__inside = Math.round(g.top + g.height / 2);
            window.__gap = Math.round(g.bottom + (b.bottom - g.bottom) / 2);
            """);
        Drive(engine, "{op: 'refresh'}");
        var inside = int.Parse(engine.RawEngine.GetValue("__inside").ToString()!);
        var gap = int.Parse(engine.RawEngine.GetValue("__gap").ToString()!);

        True(_window!.CursorAt(20, inside) == CursorType.Pointer,
            "inside #guineapig: " + _window.CursorAt(20, inside));
        True(_window.CursorAt(20, gap) == CursorType.Default,
            "in #guineapig's bottom margin: " + _window.CursorAt(20, gap));
    }

    [Test]
    public static void RemovingTheHoveredElement_HoversWhatTakesItsPlace()
    {
        // §5.11.3, dom-hover-001/002: a timer removes the element under a pointer that rests. The
        // next element is hovered then, and an ancestor the pointer is no longer in is not.
        const string page = "<style>body{margin:0;font:20px/30px Arial}div:hover{color:blue}</style>" +
            "<div id=outer>\n outer\n <div id=gone onmouseover=\"window.seen=1\"><span>gone,\n gone</span>\n </div>\n </div>\n <div id=next>\n next\n</div>";
        foreach (var (y, outer, next) in new[] { (45, false, true), (10, true, false) })
        {
            var engine = Load(page);
            var root = _window!.RootNode!;
            LayoutNode Find(LayoutNode n, string id) => Walk(n).First(c => c.Id == id);
            IEnumerable<LayoutNode> Walk(LayoutNode n) => n.Children.SelectMany(Walk).Prepend(n);
            bool Blue(string id) => Find(root, id).GetColor() == SkiaSharp.SKColors.Blue;
            _window.OnMouseMove(20, y);
            True(Blue("outer") && !Blue("next"), $"y={y}: before the removal the outer element is hovered");
            // The removal re-resolves its siblings while the element is still hovered.
            engine.Execute("var gone = document.getElementById('gone'); getComputedStyle(gone).color; gone.parentNode.removeChild(gone)");
            _window.RefreshFrame();
            True(Blue("outer") == outer, $"y={y}: outer hovered: {Blue("outer")}");
            True(Blue("next") == next, $"y={y}: next hovered: {Blue("next")}");
            True(Walk(Find(root, "outer")).All(n => (n.GetColor() == SkiaSharp.SKColors.Blue) == outer), $"y={y}: the text of outer follows it");
        }
        Interaction.PseudoClassState.ClearHover();
    }
}
