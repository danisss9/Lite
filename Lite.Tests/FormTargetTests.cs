using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Lite;
using Lite.Conformance.Harness;
using Lite.Models;
using Lite.Network;
using Lite.Platform;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>A form's <c>target</c> and its submitter's <c>formtarget</c> choose the browsing
/// context the submission navigates (HTML §4.10.22.3); forms without one navigate their own page.</summary>
public static class FormTargetTests
{
    private const string TwoFrames = "<iframe id=one name=one></iframe><iframe id=two name=two></iframe>";

    [Test]
    public static void Target_GetLoadsTheNamedIframeAndFiresLoad()
    {
        using var server = new EchoServer();
        var (page, self) = Load(server, TwoFrames + "<form id=f action=/get target=two><input name=q value=1></form>");
        page.Engine.RawEngine.Execute("""
            var log = [];
            var frame = document.getElementById('two');
            document.getElementById('f').submit();
            // The encoding pages assign the handler after submitting: the navigation is a task.
            frame.onload = function () { log.push(frame.contentWindow.location.pathname + frame.contentWindow.location.search); };
            log.push('sync');
            """);
        Pump(page.Engine);
        Equal("sync|/get?q=1", Eval(page.Engine, "log.join('|')"));
        Equal("GET /get?q=1", Eval(page.Engine, "frame.contentDocument.getElementById('request').textContent"));
        Equal("about:blank", Eval(page.Engine, "document.getElementById('one').contentWindow.location.href"));
        Same(0, self.Count, "the submitting page stays");
    }

    [Test]
    public static void Target_PostSendsTheBodyToTheNamedIframe()
    {
        using var server = new EchoServer();
        var (page, self) = Load(server, TwoFrames +
            "<form id=f method=post action=/post target=one><input name=q value='a b'></form>" +
            "<form id=m method=post enctype=multipart/form-data action=/multi target=one><input name=q value=z></form>");
        page.Engine.RawEngine.Execute("""
            var loads = 0;
            document.getElementById('one').onload = function () { loads++; };
            document.getElementById('f').submit();
            """);
        Pump(page.Engine);
        Equal("1", Eval(page.Engine, "String(loads)"));
        var post = server.Requests.Single();
        Equal("POST /post", post.Line);
        Equal("q=a+b", post.Body);
        Equal("application/x-www-form-urlencoded", post.ContentType);

        page.Engine.RawEngine.Execute("document.getElementById('m').submit();");
        Pump(page.Engine);
        Equal("2", Eval(page.Engine, "String(loads)"));
        var multipart = server.Requests.Last();
        Equal("POST /multi", multipart.Line);
        True(multipart.ContentType!.StartsWith("multipart/form-data; boundary=", StringComparison.Ordinal), multipart.ContentType);
        True(multipart.Body.Contains("name=\"q\"\r\n\r\nz\r\n", StringComparison.Ordinal), multipart.Body);
        Same(0, self.Count, "the submitting page stays");
    }

    [Test]
    public static void FormTarget_OfTheSubmitterWinsOverTheFormsTarget()
    {
        using var server = new EchoServer();
        foreach (var method in new[] { "get", "post" })
        {
            var (page, self) = Load(server, TwoFrames + $"<form id=f method={method} action=/{method} target=one>" +
                "<button id=b formtarget=two></button><button id=own formtarget=_self></button></form>");
            page.Engine.RawEngine.Execute("""
                var log = [];
                for (const id of ['one', 'two'])
                  document.getElementById(id).onload = function () { log.push(id + ' ' + this.contentWindow.location.pathname); };
                document.getElementById('f').requestSubmit(document.getElementById('b'));
                """);
            Pump(page.Engine);
            Equal("two /" + method, Eval(page.Engine, "log.join('|')"));
            Same(0, self.Count, "the submitting page stays");

            page.Engine.RawEngine.Execute("document.getElementById('f').requestSubmit(document.getElementById('own'));");
            Pump(page.Engine);
            Same("two /" + method, Eval(page.Engine, "log.join('|')"), "formtarget=_self overrides the form's target");
            Equal(1, self.Count);
        }
    }

    [Test]
    public static void UntargetedForms_NavigateTheirOwnPage()
    {
        using var server = new EchoServer();
        // No context is called "missing"; creating one for it (or for _blank) is not supported.
        foreach (var target in new[] { "", "target=''", "target=_self", "target=_SELF", "target=_top", "target=_parent", "target=_blank", "target=missing" })
        {
            var (page, self) = Load(server, TwoFrames + $"<form id=f action=/own {target}><input name=q value=1></form>");
            page.Engine.RawEngine.Execute("""
                var loads = 0;
                for (const id of ['one', 'two']) document.getElementById(id).onload = function () { loads++; };
                document.getElementById('f').submit();
                """);
            Same(0, self.Count, "the navigation is a task");
            Pump(page.Engine);
            Same(server.Origin + "/own?q=1", self.Single().Url, target);
            Same("0", Eval(page.Engine, "String(loads)"), target);
        }
        Same(0, server.Requests.Count, "nothing was loaded into a frame");
    }

    [Test]
    public static void ScriptSetAttributes_DriveTheSubmission()
    {
        // The shape of WPT's encode-form-common.js: everything is built and configured from script.
        using var server = new EchoServer();
        var (page, _) = Load(server, "<p id=host></p>");
        page.Engine.RawEngine.Execute("""
            var frame = document.createElement('iframe');
            frame.id = frame.name = 'frame-0';
            document.body.appendChild(frame);
            var form = document.createElement('form');
            form.method = 'GET';
            form.action = '/made';
            form.acceptCharset = 'windows-1252';
            form.target = frame.id;
            var input = document.createElement('input');
            input.name = 'q';
            form.appendChild(input);
            document.body.appendChild(form);
            var seen = [], left = ['\u00e9', 'b', 'c'];
            function next() {
              input.value = left.shift();
              form.submit();
              frame.onload = function () { seen.push(frame.contentWindow.location.search); if (left.length) next(); };
            }
            next();
            """);
        Pump(page.Engine);
        Equal("?q=%E9|?q=b|?q=c", Eval(page.Engine, "seen.join('|')"));
        Equal("get|windows-1252|frame-0", Eval(page.Engine, "[form.method, form.acceptCharset, form.target].join('|')"));
        Equal(server.Origin + "/made", Eval(page.Engine, "form.action"));
        // The attributes belong to forms; other elements keep them as ordinary properties.
        Equal("undefined|x", Eval(page.Engine, "var d = document.createElement('div'); var r = typeof d.action; d.action = 'x'; r + '|' + d.action"));
    }

    [Test]
    public static void ReplacedFrameDocument_IsDisposedAndItsWindowProxyFollows()
    {
        using var server = new EchoServer();
        var (page, _) = Load(server, TwoFrames + "<form id=f action=/go target=one><input id=i name=n></form>");
        page.Engine.RawEngine.Execute("var frame = document.getElementById('one'); var win = frame.contentWindow;");
        var node = Find(page.Root, "one");
        var replaced = new List<JsEngine>();
        for (var i = 0; i < 4; i++)
        {
            replaced.Add(node.ChildPage!.Engine);
            page.Engine.RawEngine.Execute($"document.getElementById('i').value = '{i}'; document.getElementById('f').submit();");
            Pump(page.Engine);
            Equal($"true|?n={i}|one", Eval(page.Engine, "[win === frame.contentWindow, win.location.search, win.name].join('|')"));
        }
        True(replaced.All(e => e.IsDisposed), "every replaced document's engine is disposed");
        True(!node.ChildPage!.Engine.IsDisposed, "the current document stays alive");
        Equal(5, replaced.Append(node.ChildPage.Engine).Distinct().Count());
    }

    [Test]
    public static void ReplacedFrameDocument_LeavesTheParentUsable()
    {
        // A function the old document handed to its parent outlives the document's runtime.
        using var server = new EchoServer();
        var (page, _) = Load(server, "<iframe id=one name=one srcdoc=\"<script>function hello() { return 'hi'; }</script>\"></iframe>" +
            "<form id=f action=/go target=one></form>");
        Pump(page.Engine);
        page.Engine.RawEngine.Execute("var hello = document.getElementById('one').contentWindow.hello; var before = hello();" +
            "document.getElementById('f').submit();");
        Pump(page.Engine);
        Equal("hi|threw|/go", Eval(page.Engine, "var after; try { hello(); after = 'ran'; } catch (e) { after = 'threw'; }" +
            "[before, after, document.getElementById('one').contentWindow.location.pathname].join('|')"));
    }

    [Test]
    public static void Submit_WhileThePageIsStillParsingFindsItsIframe()
    {
        using var server = new EchoServer();
        var (page, self) = Load(server, TwoFrames + "<form id=f action=/early target=two></form>" +
            "<script>document.getElementById('f').submit();</script><p>more</p>");
        Pump(page.Engine);
        Equal("/early", Eval(page.Engine, "document.getElementById('two').contentWindow.location.pathname"));
        Same(0, self.Count, "the submitting page stays");
    }

    [Test]
    public static void Submit_TwiceBeforeTheTaskRunsKeepsTheLastNavigation()
    {
        using var server = new EchoServer();
        var (page, _) = Load(server, TwoFrames + "<form id=f action=/go target=one><input id=i name=n></form>");
        page.Engine.RawEngine.Execute("""
            var loads = 0;
            document.getElementById('one').onload = function () { loads++; };
            for (const n of ['first', 'second']) { document.getElementById('i').value = n; document.getElementById('f').submit(); }
            """);
        Pump(page.Engine);
        Equal("GET /go?n=second", server.Requests.Single().Line);
        Equal("1", Eval(page.Engine, "String(loads)"));
    }

    [Test]
    public static void Submit_FromAFrameReachesItsSiblingItselfAndItsParent()
    {
        using var server = new EchoServer();
        var (page, self) = Load(server, "<iframe id=one name=one srcdoc=\"<form id=f action=/from></form>\"></iframe><iframe id=two name=two></iframe>");
        Pump(page.Engine);
        void SubmitTo(string target)
        {
            Find(page.Root, "one").ChildPage!.Engine.RawEngine.Execute(
                $"var f = document.getElementById('f'); f.target = '{target}'; f.submit();");
            Pump(page.Engine);
        }
        SubmitTo("two");
        Equal("/from", Eval(page.Engine, "document.getElementById('two').contentWindow.location.pathname"));
        SubmitTo("_parent");
        Equal(server.Origin + "/from", self.Single().Url);
        SubmitTo("one");
        Equal("/from", Eval(page.Engine, "document.getElementById('one').contentWindow.location.pathname"));
    }

    [Test]
    public static void Submit_FromASandboxedFrameCannotNavigateItsParent()
    {
        using var server = new EchoServer();
        foreach (var (flags, allowed) in new[]
                 {
                     ("allow-scripts allow-forms", false), ("allow-scripts allow-top-navigation", false),
                     ("allow-scripts allow-forms allow-top-navigation", true),
                 })
        {
            var (page, self) = Load(server, $"<iframe sandbox='{flags}' srcdoc=\"<form id=f action=/out target=_top></form>" +
                "<form id=s action=/out target=two></form><script>document.getElementById('f').submit();document.getElementById('s').submit();</script>\"></iframe>" +
                "<iframe id=two name=two></iframe>");
            Pump(page.Engine);
            Same(allowed ? 1 : 0, self.Count, flags);
            Same("about:blank", Eval(page.Engine, "document.getElementById('two').contentWindow.location.href"), flags);
        }
    }

    [Test]
    public static void ClickedSubmitButton_HonoursTheTarget()
    {
        using var server = new EchoServer();
        var (page, _) = Load(server, "<style>body{margin:0} button{display:block;width:200px;height:40px}</style>" +
            "<form action=/click method=post target=one><input type=hidden name=q value=1><button id=b type=submit>go</button>" +
            "<button id=c type=submit formtarget=two>go</button></form>" + TwoFrames);
        var window = new BrowserWindow(server.Origin + "/page");
        var engine = window.RunHeadless(new HeadlessHost(), page)!;
        TestDriverBridge.Register(engine, window);
        void Click(int y)
        {
            foreach (var kind in new[] { "move", "down", "up" })
                engine.Execute($"__lite_testdriver(JSON.stringify({{op: 'pointer', kind: '{kind}', x: 20, y: {y}}}))");
            Pump(engine);
        }
        Click(20);
        Equal("POST /click", server.Requests.Single().Line);
        Equal("/click|about:blank", Eval(engine, "['one','two'].map(i => { const l = document.getElementById(i).contentWindow.location; return l.href === 'about:blank' ? l.href : l.pathname; }).join('|')"));
        Click(60);
        Equal(2, server.Requests.Count);
        Equal("/click", Eval(engine, "document.getElementById('two').contentWindow.location.pathname"));
        True(ReferenceEquals(engine, JsEngine.Instance), "the window keeps its page");
    }

    [Test]
    public static void Target_NamesAWindowOpenContext()
    {
        using var server = new EchoServer();
        var (page, self) = Load(server, "<form id=f method=post action=/popup target=pop><input name=q value=1></form>");
        page.Engine.RawEngine.Execute("var w = window.open('', 'pop'); document.getElementById('f').submit();");
        Pump(page.Engine);
        Equal("/popup", Eval(page.Engine, "w.location.pathname"));
        Equal("q=1", server.Requests.Single().Body);
        Same(0, self.Count, "the submitting page stays");
    }

    // ---- helpers ----

    private static (Page Page, List<NavigationRequest> Self) Load(EchoServer server, string body)
    {
        var page = Parser.ParseChildPage("<!doctype html><meta charset=utf-8><body>" + body, isSrcdoc: true,
            server.Origin + "/page", 800, 600, new BrowserSession());
        JsEngine.Instance = page.Engine;
        var self = new List<NavigationRequest>();
        page.Engine.OnNavigate = self.Add;
        return (page, self);
    }

    private static void Same<T>(T expected, T actual, string why) =>
        True(EqualityComparer<T>.Default.Equals(expected, actual), $"{why}: expected '{expected}', got '{actual}'");

    private static void Pump(JsEngine engine) => WindowOpenTests.DrainAll(engine);

    private static string Eval(JsEngine engine, string expr) => engine.RawEngine.Evaluate(expr).ToString() ?? "";

    private static LayoutNode Find(LayoutNode node, string id) =>
        TryFind(node, id) ?? throw new InvalidOperationException($"no #{id}");

    private static LayoutNode? TryFind(LayoutNode node, string id) =>
        node.Id == id ? node : node.Children.Select(c => TryFind(c, id)).FirstOrDefault(n => n is not null);

    internal sealed record EchoRequest(string Line, string Body, string? ContentType);

    /// <summary>Answers every request with a page that shows its request line, and records it.</summary>
    internal sealed class EchoServer : IDisposable
    {
        private readonly HttpListener _listener = new();
        internal string Origin { get; }
        internal ConcurrentQueue<EchoRequest> Requests { get; } = new();

        internal EchoServer()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            Origin = $"http://127.0.0.1:{port}";
            _listener.Prefixes.Add(Origin + "/");
            _listener.Start();
            _ = Task.Run(Serve);
        }

        private async Task Serve()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;
                try { context = await _listener.GetContextAsync(); }
                catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; }
                using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
                var line = context.Request.HttpMethod + " " + context.Request.RawUrl;
                Requests.Enqueue(new(line, await reader.ReadToEndAsync(), context.Request.ContentType));
                var html = Encoding.UTF8.GetBytes($"<!doctype html><title>t</title><p id=request>{WebUtility.HtmlEncode(line)}</p>");
                context.Response.ContentType = "text/html; charset=utf-8";
                context.Response.ContentLength64 = html.Length;
                await context.Response.OutputStream.WriteAsync(html);
                context.Response.Close();
            }
        }

        public void Dispose() => _listener.Close();
    }
}
