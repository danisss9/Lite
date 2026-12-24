using System.Net;
using Lite;
using Lite.Interaction;
using Lite.Models;
using Lite.Network;
using Lite.Platform;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// Real mouse input on the content of an <c>&lt;iframe&gt;</c>: the events go to the frame's own
/// document with coordinates relative to the frame, and the control's activation, focus, links and
/// form submission work there as they do in the top page.
/// </summary>
public static class FrameClickTests
{
    private sealed record Loaded(BrowserWindow Window, JsEngine Engine)
    {
        internal void Click(int x, int y)
        {
            Window.OnMouseDown(x, y);
            Window.OnMouseUp(x, y);
        }

        internal string Eval(string script) => Engine.RawEngine.Evaluate(script).ToString()!;

        internal void Pump() => WindowOpenTests.DrainAll(Engine);

        /// <summary>The engine of the frame reached through these iframe ids, outermost first.</summary>
        internal Page Frame(params string[] ids)
        {
            var root = Window.RootNode!;
            Page? page = null;
            foreach (var id in ids) root = (page = Find(root, id)!.ChildPage!).Root;
            return page!;
        }
    }

    private static LayoutNode? Find(LayoutNode node, string id) =>
        node.Id == id ? node : node.Children.Select(c => Find(c, id)).FirstOrDefault(n => n is not null);

    private static Loaded Load(string body, string address = "http://click.test/")
    {
        var page = Parser.ParseChildPage("<!doctype html><body style='margin:0'>" + body, isSrcdoc: true, address,
            800, 600, new BrowserSession());
        var window = new BrowserWindow(address);
        return new(window, window.RunHeadless(new HeadlessHost(), page)!);
    }

    /// <summary>A borderless 300x200 frame whose document has no margin.</summary>
    private static string Frame(string id, string content, string style = "", string attributes = "") =>
        $"<iframe id={id} {attributes} style='display:block;border:0;width:300px;height:200px;{style}' srcdoc=\"" +
        WebUtility.HtmlEncode("<!doctype html><body style='margin:0'>" + content) + "\"></iframe>";

    private const string Box = "style='margin:0;width:40px;height:40px;display:block'";

    private static string Eval(Page frame, string script) => frame.Engine.RawEngine.Evaluate(script).ToString()!;

    [Test]
    public static void Checkbox_TogglesAndSeesItsNewState()
    {
        var page = Load(Frame("f", $"<input type=checkbox id=c {Box}>"));
        const string state = "f.contentDocument.getElementById('c').checked";
        page.Click(20, 20);
        Equal("true", page.Eval(state));
        var frame = page.Frame("f").Engine;
        frame.Execute("var seen = []; c.addEventListener('click', e => seen.push(c.checked + ':' + e.isTrusted));");
        page.Click(20, 20);
        Equal("false", page.Eval(state));
        page.Click(20, 20);
        Equal("false:true,true:true", Eval(page.Frame("f"), "seen.join()"));
        frame.Execute("c.addEventListener('click', e => e.preventDefault());");
        page.Click(20, 20);
        Same("true", page.Eval(state), "a canceled click");
    }

    [Test]
    public static void Radio_UnchecksItsGroupInTheFrameOnly()
    {
        var page = Load(Frame("f", $"<input type=radio name=g id=a checked {Box}><input type=radio name=g id=b {Box}>") +
            "<input type=radio name=g id=top checked>");
        page.Click(20, 60);
        Equal("false,true,true", page.Eval(
            "(d => [d.getElementById('a').checked, d.getElementById('b').checked, document.getElementById('top').checked].join())(f.contentDocument)"));
    }

    [Test]
    public static void ClickListener_GetsCoordinatesRelativeToTheFrame()
    {
        // The frame is moved by its container, by position:relative and by the scrolled page, and
        // its own document is scrolled as well.
        var page = Load("<div style='height:100px'></div><div style='position:relative;left:50px;top:30px'>" +
            Frame("f", "<div id=d style='height:1000px'></div>", "position:relative;left:7px;top:5px") +
            "</div><div style='height:2000px'></div>");
        page.Frame("f").Engine.Execute("""
            var seen = [];
            for (const type of ['mousedown', 'mouseup', 'click'])
              document.addEventListener(type, e => seen.push([type, e.target.id, e.clientX, e.clientY, e.pageX, e.pageY].join()));
            """);
        page.Engine.ScrollTo(60);
        page.Frame("f").Viewport.ContentHeight = 1000;
        page.Frame("f").Viewport.ScrollTo(25);
        page.Window.RefreshFrame();
        // Client (77, 95) is (20, 20) inside the frame: 50 + 7 across, 100 + 30 + 5 - 60 down.
        page.Click(77, 95);
        Equal("mousedown,d,20,20,20,45 mouseup,d,20,20,20,45 click,d,20,20,20,45", Eval(page.Frame("f"), "seen.join(' ')"));
    }

    [Test]
    public static void NestedFrame_IsClickedInItsOwnDocument()
    {
        var page = Load("<div style='height:30px'></div>" + Frame("outer", "<div style='height:20px'></div>" +
            Frame("inner", $"<input type=checkbox id=c {Box}>", "margin-left:10px;width:100px;height:100px")));
        var inner = page.Frame("outer", "inner");
        inner.Engine.Execute("var seen = []; document.addEventListener('click', e => seen.push([e.target.id, e.clientX, e.clientY].join()));");
        page.Frame("outer").Engine.Execute("var seen = []; document.addEventListener('click', e => seen.push(e.target.id));");
        page.Click(10 + 15, 30 + 20 + 25);
        Equal("true", Eval(inner, "document.getElementById('c').checked"));
        Equal("c,15,25", Eval(inner, "seen.join(' ')"));
        Same("", Eval(page.Frame("outer"), "seen.join()"), "a frame's click does not leave its document");
    }

    [Test]
    public static void TextInput_TakesFocusAndTyping()
    {
        const string input = "style='display:block;width:200px;height:30px;margin:0;padding:0;border:0'";
        var page = Load(Frame("outer", Frame("f", $"<form id=form><input id=i {input}></form>")) + $"<input id=top {input}>");
        var frame = page.Frame("outer", "f");
        page.Engine.Execute("""
            var log = [], top_ = document.getElementById('top');
            for (const type of ['focus', 'blur', 'change', 'keydown', 'input'])
              top_.addEventListener(type, e => log.push(type));
            """);
        frame.Engine.Execute("""
            var log = [], i = document.getElementById('i');
            for (const type of ['focus', 'blur', 'change', 'keydown', 'input'])
              i.addEventListener(type, e => log.push(type));
            document.getElementById('form').addEventListener('submit', e => { log.push('submit'); e.preventDefault(); });
            """);
        page.Click(20, 215);
        Equal("top", page.Eval("document.activeElement.id"));
        page.Click(20, 15);
        Equal("focus,blur", page.Eval("log.join()"));
        Equal("outer", page.Eval("document.activeElement.id"));
        Equal("f", Eval(page.Frame("outer"), "document.activeElement.id"));
        Equal("i", Eval(frame, "document.activeElement.id"));

        page.Window.SendKey("x", down: true);
        page.Window.OnChar('x');
        page.Window.OnKey(down: true, 0x0D, default);
        Equal("x", Eval(frame, "i.value"));
        Equal("focus,keydown,input,keydown,submit", Eval(frame, "log.join()"));

        page.Click(20, 215);
        Equal("focus,keydown,input,keydown,submit,blur,change", Eval(frame, "log.join()"));
        Equal("top", page.Eval("document.activeElement.id"));
        Equal("BODY", Eval(frame, "document.activeElement.tagName"));
        Equal("focus,blur,focus", page.Eval("log.join()"));
    }

    [Test]
    public static void Focus_LeavesTheFrameWhenThePageIsClicked()
    {
        var page = Load(Frame("f", "<input id=i style='display:block;width:200px;height:30px'>") + "<p>text</p>");
        page.Click(20, 15);
        Equal("f", page.Eval("document.activeElement.id"));
        page.Click(400, 400);
        Equal("BODY", page.Eval("document.activeElement.tagName"));
        Equal("BODY", Eval(page.Frame("f"), "document.activeElement.tagName"));
        True(FormState.FocusedInput is null, "no control keeps the typing focus");

        // Focused by the frame's own script, which the page around it does not see.
        page.Frame("f").Engine.Execute("var log = []; i.addEventListener('blur', () => log.push('blur')); i.focus();");
        page.Click(400, 400);
        Equal("blur,BODY", Eval(page.Frame("f"), "[...log, document.activeElement.tagName].join()"));
    }

    [Test]
    public static void SelectDropdown_OpensAndChooses()
    {
        var page = Load(Frame("f", "<select id=s style='display:block;width:100px;height:24px;margin:0'>" +
            "<option value=a>a<option value=b>b<option value=c>c</select>"));
        page.Click(20, 12);
        var box = Find(page.Frame("f").Root, "s")!.Box.ContentBox;
        page.Click(20, (int)box.Bottom + 24 + 12);
        Equal("b", Eval(page.Frame("f"), "document.getElementById('s').value"));
    }

    [Test]
    public static void Link_NavigatesItsFrameAfterAnUncanceledClick()
    {
        using var server = new FormTargetTests.EchoServer();
        const string link = "style='display:block;height:40px'";
        var page = Load(Frame("f", $"<a href=/go {link}>go</a><a href=/two target=two {link}>two</a><a href='#here' {link}>here</a>" +
            $"<a href=/other target=missing {link}>x</a>") + Frame("two", "", attributes: "name=two"), server.Origin + "/page");
        var frame = page.Frame("f");
        frame.Engine.Execute("""
            var stop = true, log = [];
            document.addEventListener('click', e => { log.push('click'); if (stop) e.preventDefault(); });
            addEventListener('hashchange', () => log.push(location.hash));
            """);
        page.Click(5, 10);
        page.Click(5, 90);
        page.Pump();
        Same(0, server.Requests.Count, "a canceled click follows no link");
        frame.Engine.Execute("stop = false; log = [];");
        page.Click(5, 90);
        Equal("click,#here", Eval(frame, "log.join()"));
        page.Click(5, 50);
        page.Pump();
        Equal("/two", page.Eval("document.getElementById('two').contentWindow.location.pathname"));
        True(ReferenceEquals(frame, page.Frame("f")), "the frame with the link stays");
        page.Click(5, 10);
        page.Pump();
        Equal("/go", page.Eval("f.contentWindow.location.pathname"));
        Equal("GET /two,GET /go", string.Join(',', server.Requests.Select(r => r.Line)));
        Same(server.Origin + "/page", page.Eval("location.href"), "the page that holds the frame stays");
    }

    [Test]
    public static void Link_ToTheTopNavigatesTheWindowUnlessSandboxed()
    {
        using var server = new FormTargetTests.EchoServer();
        foreach (var (attributes, path) in new[]
                 {
                     ("sandbox=allow-scripts", "/page"), ("sandbox='allow-scripts allow-top-navigation'", "/top"), ("", "/top"),
                 })
        {
            var page = Load(Frame("f", "<a href=/top target=_top style='display:block;height:40px'>top</a>", attributes: attributes),
                server.Origin + "/page");
            page.Click(5, 10);
            page.Pump();
            Same(server.Origin + path, page.Window.RootNode!.DocumentState!.Address, attributes);
        }
    }

    [Test]
    public static void SubmitButton_SubmitsInItsFrame()
    {
        using var server = new FormTargetTests.EchoServer();
        const string form = "<form action=/send method=post><input type=hidden name=q value=1>" +
            "<button id=b name=n value=v type=submit style='display:block;width:100px;height:40px'>go</button></form>";
        var page = Load(Frame("f", form), server.Origin + "/page");
        page.Frame("f").Engine.Execute("var stop = true, log = [];" +
            "document.addEventListener('click', e => { log.push('click'); if (stop) e.preventDefault(); });" +
            "document.addEventListener('submit', e => log.push('submit'));");
        page.Click(20, 20);
        page.Pump();
        Equal("click", Eval(page.Frame("f"), "log.join()"));
        page.Frame("f").Engine.Execute("stop = false;");
        page.Click(20, 20);
        Equal("click,click,submit", Eval(page.Frame("f"), "log.join()"));
        page.Pump();
        var post = server.Requests.Single();
        Equal("POST /send", post.Line);
        Equal("q=1&n=v", post.Body);
        Equal("/send", page.Eval("f.contentWindow.location.pathname"));
        Same(server.Origin + "/page", page.Eval("location.href"), "the page that holds the frame stays");

        var sandboxed = Load(Frame("f", form, attributes: "sandbox=allow-scripts"), server.Origin + "/page");
        sandboxed.Click(20, 20);
        sandboxed.Pump();
        Same(1, server.Requests.Count, "a sandboxed frame needs allow-forms");
    }

    [Test]
    public static void Press_ClicksOnlyWithinOneDocument()
    {
        var page = Load(Frame("f", $"<div id=p><input type=checkbox id=a {Box}><input type=checkbox id=b {Box}></div>") +
            "<div id=below style='height:40px'></div>");
        const string logger = "var seen = []; document.addEventListener('click', e => seen.push(e.target.id));";
        page.Engine.Execute(logger);
        page.Frame("f").Engine.Execute(logger);
        page.Window.OnMouseDown(20, 20);
        page.Window.OnMouseUp(20, 60);
        Equal("p", Eval(page.Frame("f"), "seen.join()"));
        page.Window.OnMouseDown(20, 20);
        page.Window.OnMouseUp(20, 220);
        page.Window.OnMouseDown(20, 220);
        page.Window.OnMouseUp(20, 20);
        Same("p", Eval(page.Frame("f"), "seen.join()"), "a press that crosses the frame's edge");
        Equal("", page.Eval("seen.join()"));
        Equal("false,false", Eval(page.Frame("f"), "[a.checked, b.checked].join()"));
    }

    [Test]
    public static void ElementOverTheFrame_TakesTheClick()
    {
        var page = Load(Frame("f", $"<input type=checkbox id=c {Box}>") +
            "<div id=over style='position:absolute;left:0;top:0;width:100px;height:100px;background:red'></div>");
        page.Engine.Execute("var seen = []; document.addEventListener('click', e => seen.push(e.target.id));");
        page.Click(20, 20);
        Equal("over", page.Eval("seen.join()"));
        Equal("false", page.Eval("f.contentDocument.getElementById('c').checked"));
    }

    private static void Same<T>(T expected, T actual, string why) =>
        True(EqualityComparer<T>.Default.Equals(expected, actual), $"{why}: expected '{expected}', got '{actual}'");
}
