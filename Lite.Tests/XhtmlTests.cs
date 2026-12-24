using Lite;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using Lite.Network;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Documents served as XML (application/xhtml+xml) must be parsed with the XML
/// parser and their author styles must cascade. Known gap: AngleSharp matches type
/// selectors case-insensitively in every document language, so CSS 2.1 §5.1's
/// case-sensitive XML type matching is enforced on Lite's own selector engine
/// (script-side queries), not yet through the cascade matcher.</summary>
public static class XhtmlTests
{
    [Test]
    public static void XhtmlDocument_ParsesWithXmlCaseSensitivity()
    {
        using var server = new XmlTestServer();
        using var session = new BrowserSession();
        var page = Parser.TraversePage(new NavigationRequest(server.BaseUrl + "/doc.xhtml"), 800, 600, session);
        // XML DOM tells: no special body element, source tag case preserved, and the
        // parsed-in author <style> cascades onto the element.
        True(Parser.Document?.Body is null, "an XML document must not expose an HTML body element");
        True(Parser.IsXmlDocument, "the document mode must be XML");
        var p = Find(page.Root, "P");
        True(p != null, "expected the p element in the layout tree");
        Equal("p", p!.SourceTagName ?? "<null>");
        Equal(new SKColor(0, 128, 0).ToString(), p.GetColor().ToString());
    }

    [Test]
    public static void XhtmlAttrFunction_MatchesAttributeNamesCaseSensitively()
    {
        // CSS 2.1 12.2 attr(X) takes the attribute's name as the document language defines it:
        // XML names are case-sensitive, so in XHTML 'attr(Title)' does not find 'title'
        // (content-attr-case-002), while HTML's case-insensitive names do (content-attr-case-001).
        using var server = new XmlTestServer();
        using var session = new BrowserSession();
        var page = Parser.TraversePage(new NavigationRequest(server.BaseUrl + "/attr-case.xht"), 800, 600, session);
        True(Parser.IsXmlDocument, "the document mode must be XML");
        var before = Find(page.Root, "#pseudo-before");
        True(before is null || before.DisplayText == "", $"attr(Title) leaked '{before?.DisplayText}'");
    }

    [Test]
    public static void XmlElement_KeepsItsInheritedNamespaceWhenRemoved()
    {
        // DOM §4.9: the namespace is fixed when the element is created, not looked up in 'xmlns'
        // of whatever its ancestors are now (innerHTML-setter-default-namespace.xhtml).
        using var server = new XmlTestServer();
        using var session = new BrowserSession();
        var engine = Parser.TraversePage(new NavigationRequest(server.BaseUrl + "/doc.xhtml"), 800, 600, session).Engine!;
        engine.RawEngine.Execute("""
            var p = document.getElementsByTagName('p')[0];
            p.innerHTML = '<x xmlns="urn:x"><y/></x>';
            var x = p.firstChild, y = x.firstChild, before = y.namespaceURI;
            y.remove();
            x.innerHTML = '<z/>';
            var z = x.firstChild;
            z.outerHTML = '<w/>';
            globalThis.out = [before, y.namespaceURI, z.namespaceURI, x.firstChild.localName].join('|');
            """);
        Equal("urn:x|urn:x|urn:x|w", engine.RawEngine.Evaluate("out").ToString() ?? "");
    }

    [Test]
    public static void XhtmlInlineStyleAttribute_Cascades()
    {
        // XML parsing builds generic elements, but an element in the XHTML namespace is an HTML
        // element: its style attribute cascades (only font-size used to, via Lite's own lookup —
        // ~250 table-anonymous-objects reftests drew uncoloured, unpositioned text).
        using var server = new XmlTestServer();
        using var session = new BrowserSession();
        var page = Parser.TraversePage(new NavigationRequest(server.BaseUrl + "/inline.xht"), 800, 600, session);
        var p = Find(page.Root, "P");
        True(p != null, "expected the p element in the layout tree");
        Equal(new SKColor(0, 128, 0).ToString(), p!.GetColor().ToString());
        True(p.GetPosition() == PositionType.Relative, "the inline position must cascade");
    }

    [Test]
    public static void XhtmlDirAttribute_SetsDirectionAndUnicodeBidi()
    {
        // CSS 2.1 Appendix D / §9.10: the UA sheet maps 'dir' to 'direction' plus 'unicode-bidi'
        // (embed, and bidi-override on <bdo>). XML parsing keeps names case-sensitive, so the
        // sheet's upper-case BDO[DIR=..] / *[DIR=..] never matched an XHTML document's
        // lower-case 'dir' (bidi-border-collapse-001..004 and white-space-bidirectionality-001
        // in their .xht form laid out ltr). HTML parsing is case-insensitive either way.
        using var server = new XmlTestServer();
        using var session = new BrowserSession();
        var page = Parser.TraversePage(new NavigationRequest(server.BaseUrl + "/dir.xht"), 800, 600, session);
        var p = Find(page.Root, "P");
        var bdo = Find(page.Root, "BDO");
        True(p != null && bdo != null, "expected the p and bdo elements in the layout tree");
        Equal("rtl", p!.GetDirection());
        Equal("embed", p.GetUnicodeBidi());
        Equal("ltr", bdo!.GetDirection());
        Equal("bidi-override", bdo.GetUnicodeBidi());

        var html = Parser.ParseChildPage(
            "<!DOCTYPE html><html><body><P DIR='rtl'>x <BDO DIR='ltr'>y</BDO></P></body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        Equal("rtl", Find(html.Root, "P")!.GetDirection());
        Equal("bidi-override", Find(html.Root, "BDO")!.GetUnicodeBidi());
    }

    [Test]
    public static void XhtmlDoctype_ResolvesHtmlNamedCharacterReferences()
    {
        // HTML5 REC 9.2: an XHTML public identifier makes the XML parser act as if the DTD
        // declared the named character references. Without it &nbsp; was a fatal
        // undefined-entity error and the whole load faulted.
        using var server = new XmlTestServer();
        using var session = new BrowserSession();
        var page = Parser.TraversePage(new NavigationRequest(server.BaseUrl + "/entities.xht"), 800, 600, session);
        var p = Find(page.Root, "P");
        True(p != null, "expected the p element in the layout tree");
        Equal("a\u00A0b\u00D7c", p!.DisplayText);
    }

    [Test]
    public static void XhtmlNamedEntities_SkipCdataCommentsAndRequireListedDoctype()
    {
        static string Rewrite(string xml) => System.Text.Encoding.Latin1.GetString(
            XhtmlNamedEntities.Apply(System.Text.Encoding.Latin1.GetBytes(xml)));
        const string doctype = "<!DOCTYPE html PUBLIC \"-//W3C//DTD XHTML 1.0 Strict//EN\" \"x.dtd\">";
        Equal(doctype + "<p a=\"&#xA0;\">&#xA0;&amp;<![CDATA[&nbsp;]]><!--&nbsp;--></p>",
            Rewrite(doctype + "<p a=\"&nbsp;\">&nbsp;&amp;<![CDATA[&nbsp;]]><!--&nbsp;--></p>"));
        // No listed public identifier: the reference stays an XML well-formedness error.
        Equal("<!DOCTYPE html><p>&nbsp;</p>", Rewrite("<!DOCTYPE html><p>&nbsp;</p>"));
        // An unknown name is left for the parser to reject.
        Equal(doctype + "<p>&bogus;</p>", Rewrite(doctype + "<p>&bogus;</p>"));
    }

    [Test]
    public static void MalformedXml_RendersParseErrorInsteadOfFaulting()
    {
        using var server = new XmlTestServer();
        using var session = new BrowserSession();
        var page = Parser.TraversePage(new NavigationRequest(server.BaseUrl + "/malformed.xht"), 800, 600, session);
        True(Find(page.Root, "H1")?.DisplayText.Contains("XML Parsing Error") == true,
            "a well-formedness error must render the parse-error page");
    }

    [Test]
    public static void XhtmlCdataSection_ProjectsAsText()
    {
        // XML 1.0 §2.7: a CDATA section is character data and must project as text in the layout
        // tree rather than being dropped (first-letter-selector-000).
        using var server = new XmlTestServer();
        using var session = new BrowserSession();
        var page = Parser.TraversePage(new NavigationRequest(server.BaseUrl + "/cdata.xht"), 800, 600, session);
        var div = Find(page.Root, "DIV");
        True(div != null, "expected the div element in the layout tree");
        Equal("E", div!.DisplayText);
    }

    private static LayoutNode? Find(LayoutNode node, string tagName)
    {
        if (node.TagName == tagName) return node;
        foreach (var child in node.Children)
        {
            var found = Find(child, tagName);
            if (found is not null) return found;
        }
        return null;
    }

    [Test]
    public static void XhtmlUaOriginSheet_NeverPaintsUnderAuthorUniversalDisplayRule()
    {
        // abspos-001's shape: the author sheet's universal '* { display: block }' outranks the
        // UA sheet's own 'style { display: none }' at the cascade's origin tier (§6.4.1). The
        // injected UA <style> element is an engine artifact — a real browser's UA sheet has no
        // DOM node, so no author rule can ever match it — and must never generate boxes. XML
        // documents are the exposed case: their document.Head is null (AngleSharp.Xml projects
        // XmlElement, not IHtmlElement), so the sheet is injected under the root, outside the
        // author's 'head { display: none }', and used to paint its entire text over the page.
        using var server = new XmlTestServer();
        using var session = new BrowserSession();
        var page = Parser.TraversePage(new NavigationRequest(server.BaseUrl + "/ua-sheet.xht"), 800, 600, session);
        True(Parser.IsXmlDocument, "the document mode must be XML");

        // The tracked UA origin element still projects, but forced invisible via the override
        // channel — real head/script/style elements stay cascade-hidden on purpose (an author
        // 'display: block' shows them, content-067/072); only the injected owners are forced.
        var ua = Parser.UaStyleSheetOwner;
        True(ua is not null, "the UA origin sheet must be injected and tracked");
        LayoutNode? uaNode = null;
        var stack = new Stack<LayoutNode>();
        stack.Push(page.Root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (ReferenceEquals(n.DomNode, ua)) uaNode = n;
            foreach (var c in n.Children) stack.Push(c);
        }
        True(uaNode is not null, "the injected UA sheet element must project into the layout tree");
        True(uaNode!.TryResolveStyle("display", out var display) && display == "none",
            $"the injected UA sheet must compute display:none, got '{display}'");

        // End to end: the render shows the body's green box and no UA-sheet text ink anywhere.
        using var bitmap = Drawer.DrawToBitmap(800, 600, page.Root, new Viewport { ViewportHeight = 600 });
        var green = 0;
        var dark = 0;
        for (var y = 0; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++)
            {
                var c = bitmap.GetPixel(x, y);
                if (c.Green > 100 && c.Red < 100 && c.Blue < 100) green++;
                if (c.Red < 100 && c.Green < 100 && c.Blue < 100) dark++;
            }
        True(green > 0, "the body content must still render");
        True(dark == 0, $"no UA-sheet text may paint, found {dark} dark pixels");
    }

    [Test]
    public static void AHeadScriptsAppend_GoesWhereTheParserStood()
    {
        // §6.4.1, cascade-import-dynamic-001: the page's later sheet still comes last.
        using var server = new XmlTestServer();
        using var session = new BrowserSession();
        var page = Parser.TraversePage(new NavigationRequest(server.BaseUrl + "/append.xht"), 800, 600, session);
        Equal("red,blue,green", page.Engine.RawEngine.Evaluate(
            "Array.from(document.getElementsByTagName('style')).map(s => s.textContent.slice(11, -1)).join()").ToString());
    }

    [Test]
    public static void WptsReservedHosts_AreFoundOnThisMachine()
    {
        // cross-domain-iframe-paint-order: the upstream server's second origin.
        True(Lite.Conformance.Css21.Css21FullRunner.IsWptHost("www.not-web-platform.test") &&
            !Lite.Conformance.Css21.Css21FullRunner.IsWptHost("notweb-platform.test"));
        using var server = new XmlTestServer();
        try
        {
            BrowserSession.LoopbackPort = Lite.Conformance.Css21.Css21FullRunner.LoopbackPort;
            using var session = new BrowserSession();
            var address = server.BaseUrl.Replace("127.0.0.1", "www.not-web-platform.test").Replace("localhost", "www.not-web-platform.test");
            var page = Parser.TraversePage(new NavigationRequest(address + "/append.xht"), 800, 600, session);
            Equal("www.not-web-platform.test x", page.Engine.RawEngine.Evaluate("location.hostname + ' ' + document.querySelector('p').textContent").ToString());
        }
        finally { BrowserSession.LoopbackPort = null; }
    }

    [Test]
    public static void DelayedStyleSheets_ComeFromTheRunnerInsteadOfTheirSite()
    {
        // cascade-import-003/004: every sheet comes from software.hixie.ch, a run that missed it failed both.
        Lite.Conformance.Harness.ConformanceServer.Start(cssRegressionMode: false);
        try
        {
            var redirect = Lite.Conformance.Css21.Css21FullRunner.LoopbackPort;
            True(redirect(new("example.com", 80)) is null && redirect(new("software.hixie.ch", 443)) is null, "other addresses are left alone");
            True(redirect(new("www.not-web-platform.test", 8000)) == 8000, "WPT's own hosts keep their port");
            True(redirect(new("software.hixie.ch", 80)) == new Uri(Lite.Conformance.Harness.ConformanceServer.BaseUrl).Port, "the site is the local server");

            BrowserSession.LoopbackPort = redirect;
            using var session = new BrowserSession();
            const string site = "http://software.hixie.ch/utilities/cgi/test-tools/";
            var watch = System.Diagnostics.Stopwatch.StartNew();
            using var sheet = session.Client.GetAsync(site + "delayed-file?pause=0.3&mime=text%2Fcss&text=.a+%7B+color%3A+green%3B+%7D%0D%0A.b+%7B+%7D").GetAwaiter().GetResult();
            Equal(".a { color: green; }\r\n.b { }", sheet.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            Equal("text/css", sheet.Content.Headers.ContentType!.ToString());
            True(watch.ElapsedMilliseconds >= 250, $"the pause is kept, answered after {watch.ElapsedMilliseconds} ms");
            using var unknown = session.Client.GetAsync(site + "echo").GetAwaiter().GetResult();
            True(unknown.StatusCode == System.Net.HttpStatusCode.NotFound, "the rest of the site is not made up");
        }
        finally
        {
            BrowserSession.LoopbackPort = null;
            Lite.Conformance.Harness.ConformanceServer.Stop();
        }
    }

    private sealed class XmlTestServer : IDisposable
    {
        private readonly WebApplication _app;
        internal string BaseUrl => _app.Urls.Single();

        internal XmlTestServer()
        {
            var builder = TestWebServer.CreateBuilder();
            _app = builder.Build();
            _app.Run(async ctx =>
            {
                ctx.Response.ContentType = "application/xhtml+xml; charset=utf-8";
                if (ctx.Request.Path == "/entities.xht")
                {
                    await ctx.Response.WriteAsync(
                        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
                        "<!DOCTYPE html PUBLIC \"-//W3C//DTD XHTML 1.0 Strict//EN\" " +
                        "\"http://www.w3.org/TR/xhtml1/DTD/xhtml1-strict.dtd\">" +
                        "<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title>x</title></head>" +
                        "<body><p>a&nbsp;b&times;c</p></body></html>");
                    return;
                }
                if (ctx.Request.Path == "/inline.xht")
                {
                    await ctx.Response.WriteAsync(
                        "<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title>x</title></head>" +
                        "<body><p style=\"color: green; position: relative; left: 100px\">x</p></body></html>");
                    return;
                }
                if (ctx.Request.Path == "/attr-case.xht")
                {
                    await ctx.Response.WriteAsync(
                        "<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title>x</title>" +
                        "<style>#t:before { content: attr(Title); }</style></head>" +
                        "<body><div id=\"t\" title=\"FAIL\"></div></body></html>");
                    return;
                }
                if (ctx.Request.Path == "/dir.xht")
                {
                    await ctx.Response.WriteAsync(
                        "<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title>x</title></head>" +
                        "<body><p id=\"p\" dir=\"rtl\">x <bdo id=\"b\" dir=\"ltr\">y</bdo></p></body></html>");
                    return;
                }
                if (ctx.Request.Path == "/malformed.xht")
                {
                    await ctx.Response.WriteAsync(
                        "<html xmlns=\"http://www.w3.org/1999/xhtml\"><body><p>unclosed</body></html>");
                    return;
                }
                if (ctx.Request.Path == "/cdata.xht")
                {
                    await ctx.Response.WriteAsync(
                        "<html xmlns=\"http://www.w3.org/1999/xhtml\"><body><div><![CDATA[E]]></div></body></html>");
                    return;
                }
                if (ctx.Request.Path == "/append.xht")
                {
                    await ctx.Response.WriteAsync(
                        "<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title>x</title><script>" +
                        "['red', 'blue'].forEach(function (c) { var s = document.createElement('style');" +
                        "s.appendChild(document.createTextNode('body{color:' + c + '}'));" +
                        "document.getElementsByTagName('head')[0].appendChild(s); });</script>" +
                        "<style>body{color:green}</style></head><body><p>x</p></body></html>");
                    return;
                }
                if (ctx.Request.Path == "/ua-sheet.xht")
                {
                    // abspos-001's shape: an author universal display rule plus a head hider.
                    await ctx.Response.WriteAsync(
                        "<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title>x</title>" +
                        "<style>* { display: block; } head { display: none; }</style></head>" +
                        "<body><div style=\"width: 50px; height: 20px; background: green;\"></div></body></html>");
                    return;
                }
                await ctx.Response.WriteAsync(
                    "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
                    "<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title>x</title><style>" +
                    "html { color: green } p { color: green }" +
                    "</style></head><body><p>x</p></body></html>");
            });
            _app.Start();
        }

        public void Dispose() => _app.StopAsync().Wait();
    }
}
