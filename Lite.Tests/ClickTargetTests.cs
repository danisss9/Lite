using Lite;
using Lite.Models;
using Lite.Platform;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// The click target of a completed press. UI Events §3.5 targets <c>click</c> at the nearest common
/// inclusive ancestor of the <c>mousedown</c> and <c>mouseup</c> targets — so a press that starts on
/// one sibling and ends on another clicks their container, and the activation behaviour that follows
/// belongs to that container, not to the element the pointer happened to be over at release.
///
/// The engine used to target the click at whatever was under the pointer at release, and to run the
/// release element's activation: `<a>` pairs navigated (`uievents/click/click_event_target_siblings.html`
/// truncates mid-sequence for exactly that reason), and a press on one button and release on its
/// sibling submitted the sibling's form.
/// </summary>
public static class ClickTargetTests
{
    private static JsEngine Load(string html, int width = 800, int height = 600)
    {
        var page = Parser.ParseChildPage("<!doctype html>" + html, isSrcdoc: true, "http://click.test/",
            width, height);
        var window = new BrowserWindow("http://click.test/");
        var engine = window.RunHeadless(new HeadlessHost(), page);
        TestDriverBridge.Register(engine!, window);
        return engine!;
    }

    private static void Drive(JsEngine engine, string opJson) =>
        engine.Execute($"__lite_testdriver(JSON.stringify({opJson}))");

    private const string Siblings =
        "<style>div{padding:10px;margin:0}</style>" +
        "<div id='container'><div id='red' style='background:red;height:40px'></div>" +
        "<div id='blue' style='background:blue;height:40px'></div></div>" +
        "<div id='links'><a id='link1' href='#gone'>one</a><br><a id='link2' href='#gone'>two</a></div>";

    /// <summary>Logs AT_TARGET mouse events for the ids the assertions care about.</summary>
    private const string Logger = """
        window.seen = [];
        ['container', 'red', 'blue', 'links', 'link1', 'link2', 'body'].forEach(function (id) {
          ['mousedown', 'mouseup', 'click'].forEach(function (type) {
            var node = id === 'body' ? document.body : document.getElementById(id);
            node.addEventListener(type, function (e) {
              if (e.eventPhase === Event.AT_TARGET) seen.push(type + '@' + id);
            });
          });
        });
        """;

    /// <summary>The centre of an element, in client coordinates, as "x,y".</summary>
    private static string CentreOf(string id) =>
        $"(function(){{var r=document.getElementById('{id}').getBoundingClientRect();" +
        $"return Math.round(r.left + r.width/2) + ',' + Math.round(r.top + r.height/2);}})()";

    private static (int X, int Y) Point(JsEngine engine, string name)
    {
        var parts = engine.RawEngine.GetValue(name).ToString()!.Split(',');
        return (int.Parse(parts[0]), int.Parse(parts[1]));
    }

    private static void Cross(JsEngine engine, string fromId, string toId)
    {
        engine.Execute($"window.__from = {CentreOf(fromId)}; window.__to = {CentreOf(toId)};");
        Drive(engine, "{op: 'refresh'}");
        var (fx, fy) = Point(engine, "__from");
        var (tx, ty) = Point(engine, "__to");
        Drive(engine, $"{{op: 'pointer', kind: 'move', x: {fx}, y: {fy}}}");
        Drive(engine, $"{{op: 'pointer', kind: 'down', x: {fx}, y: {fy}}}");
        Drive(engine, $"{{op: 'pointer', kind: 'move', x: {tx}, y: {ty}}}");
        Drive(engine, $"{{op: 'pointer', kind: 'up', x: {tx}, y: {ty}}}");
        engine.DrainTree();
    }

    [Test]
    public static void CrossedPress_TargetsTheNearestCommonAncestor()
    {
        var engine = Load(Siblings);
        engine.Execute(Logger);
        Cross(engine, "red", "blue");

        Equal("mousedown@red,mouseup@blue,click@container",
            engine.RawEngine.GetValue("seen").ToString());
    }

    [Test]
    public static void CrossedPress_DoesNotActivateTheReleaseTarget()
    {
        // link1 → link2: the click belongs to their container, so neither anchor's activation
        // behaviour runs and the fragment navigation must not happen.
        var engine = Load(Siblings);
        engine.Execute(Logger);
        Cross(engine, "link1", "link2");

        var log = engine.RawEngine.GetValue("seen").ToString();
        Equal("mousedown@link1,mouseup@link2,click@links", log);
        engine.Execute("window.__hash = String(location.hash);");
        Equal("", engine.RawEngine.GetValue("__hash").ToString());
    }

    [Test]
    public static void SamePressAndRelease_StillTargetsThatElement()
    {
        // The preservation case: an ordinary click is unchanged, and an anchor's activation
        // behaviour still runs when press and release agree on it.
        var engine = Load(Siblings);
        engine.Execute(Logger);
        Cross(engine, "red", "red");

        Equal("mousedown@red,mouseup@red,click@red",
            engine.RawEngine.GetValue("seen").ToString());
    }

    [Test]
    public static void CrossedPress_WhoseAncestorIsALink_ActivatesThatLink()
    {
        // The other way the retargeting must come out: press on one child of a link, release on its
        // sibling — the shared ancestor *is* the link, so the link's activation behaviour runs
        // (HTML §4.8: activating an <a href> follows the hyperlink), even though the pointer
        // never landed on the anchor itself at release.
        var engine = Load("<a id='a' href='#target' style='display:block;padding:10px'>" +
                          "<div id='c1' style='height:30px;background:#eee'>one</div>" +
                          "<div id='c2' style='height:30px;background:#ddd'>two</div></a>");
        engine.Execute("""
            window.seen = [];
            ['a', 'c1', 'c2'].forEach(function (id) {
              ['mousedown', 'mouseup', 'click'].forEach(function (type) {
                document.getElementById(id).addEventListener(type, function (e) {
                  if (e.eventPhase === Event.AT_TARGET) seen.push(type + '@' + id);
                });
              });
            });
            """);
        Cross(engine, "c1", "c2");

        // The link follows, and the release target (a plain div) does not become the click target.
        // A same-document link activation in this engine reaches the anchor's own activation branch,
        // which navigates without dispatching a separate `click` event — a pre-existing gap this
        // batch does not change, so the navigation is what pins the retargeting here.
        engine.Execute("window.__hash = String(location.hash);");
        Equal("#target", engine.RawEngine.GetValue("__hash").ToString());
        True(!engine.RawEngine.GetValue("seen").ToString()!.Contains("click@c2"),
            "the release target must not activate: " + engine.RawEngine.GetValue("seen"));
    }

    [Test]
    public static void PressTargetRemovedBeforeRelease_NeverClicksTheRemovedNode()
    {
        // The DOM's own answer: only mouseup survives on the release target, and click goes to the
        // ancestor the two still share — never to the element that is gone.
        var engine = Load("<div id='host' style='height:120px;background:green'>" +
                          "<div id='gone' style='height:40px;background:red'></div></div>");
        engine.Execute("""
            window.seen = [];
            ['gone', 'host', 'body'].forEach(function (id) {
              ['mousedown', 'mouseup', 'click'].forEach(function (type) {
                var node = id === 'body' ? document.body : document.getElementById(id);
                node.addEventListener(type, function (e) {
                  if (e.eventPhase === Event.AT_TARGET) seen.push(type + '@' + id);
                });
              });
            });
            var r = document.getElementById('gone').getBoundingClientRect();
            window.__pt = Math.round(r.left + r.width/2) + ',' + Math.round(r.top + r.height/2);
            """);
        Drive(engine, "{op: 'refresh'}");
        var (px, py) = Point(engine, "__pt");
        Drive(engine, $"{{op: 'pointer', kind: 'move', x: {px}, y: {py}}}");
        Drive(engine, $"{{op: 'pointer', kind: 'down', x: {px}, y: {py}}}");
        engine.Execute("document.getElementById('gone').remove();");
        Drive(engine, "{op: 'refresh'}");
        Drive(engine, $"{{op: 'pointer', kind: 'up', x: {px}, y: {py}}}");
        engine.DrainTree();

        var log = engine.RawEngine.GetValue("seen").ToString()!;
        Contains("mousedown@gone", log);
        True(!log.Contains("click@gone"), "click must not target the removed element: " + log);
        True(!log.Contains("click@body") || log.Contains("click@host"),
            "a removed press target must not retarget to the root: " + log);
    }

    [Test]
    public static void PressAbandonedOutsideTheFrame_DoesNotHijackTheNextRelease()
    {
        // The pointer left the window mid-press: there is no mouseup target, so nothing is clicked —
        // and the abandoned press must not become the ancestor of the *next* release (UI Events
        // §3.5 makes click the common ancestor of a press and its own release, not of two presses).
        var engine = Load(Siblings);
        engine.Execute(Logger);
        var (rx, ry) = (0, 0);
        engine.Execute("window.__red = " + CentreOf("red") + "; window.__blue = " + CentreOf("blue") + ";");
        Drive(engine, "{op: 'refresh'}");
        (rx, ry) = Point(engine, "__red");
        var (bx, by) = Point(engine, "__blue");
        Drive(engine, $"{{op: 'pointer', kind: 'move', x: {rx}, y: {ry}}}");
        Drive(engine, $"{{op: 'pointer', kind: 'down', x: {rx}, y: {ry}}}");
        Drive(engine, "{op: 'pointer', kind: 'move', x: -5, y: -5}");
        Drive(engine, $"{{op: 'pointer', kind: 'move', x: {bx}, y: {by}}}");
        Drive(engine, $"{{op: 'pointer', kind: 'up', x: {bx}, y: {by}}}");
        engine.DrainTree();

        Equal("mousedown@red,mouseup@blue,click@blue",
            engine.RawEngine.GetValue("seen").ToString());
    }

    [Test]
    public static void SamePressAndRelease_OnALink_StillNavigates()
    {
        var engine = Load(Siblings);
        Cross(engine, "link1", "link1");

        engine.Execute("window.__hash = String(location.hash);");
        Equal("#gone", engine.RawEngine.GetValue("__hash").ToString());
    }
}
