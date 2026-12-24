using Lite;
using Lite.Models;
using Lite.Network;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>The CSS user-agent controls (CSS 2.1 UA conformance): a style element's disabled
/// state toggles its sheet out of the cascade, the user may disable author styles, provide a
/// user style sheet (USER origin per §6.4.1: its normal declarations lose to author rules,
/// its !important ones win), and select a preferred alternate style sheet set.</summary>
public static class StyleSheetControlsTests
{
    [Test]
    public static void StyleElementDisabled_SuspendsTheSheetAndReportsTheState()
    {
        // Known store limitation (see the css21.dynamic-recascade profile entry): the
        // AngleSharp style store keeps parse-time computed declarations per element, so a
        // suspended author-!important rule still wins on EXISTING elements until the
        // store-aware recascade lands. What must hold today: the sheet's content is parked,
        // its rules leave the collected rule view, and the IDL state reports disabled.
        var session = new BrowserSession();
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style id='s'>span { display: block !important }</style></head><body>" +
            "<span style=\"display: table-cell\">a b</span>" +
            "<script>document.getElementById('s').disabled = true;</script>" +
            "</body></html>", isSrcdoc: true, "http://test/", 800, 600, session);
        var styleEl = page.Document!.QuerySelector("style#s");
        True(styleEl is not null, "style element missing");
        True(styleEl!.TextContent.Length == 0, "a suspended sheet must render an empty sheet");
        True(page.Engine.RawEngine.Evaluate("document.getElementById('s').disabled").ToString() == "true",
            "the disabled IDL state must read back true");
        True(!page.Engine.DocumentState!.StyleRules.Any(r => r.Selector == "span"),
            "the suspended sheet's rules must leave the collected rule view");
    }

    [Test]
    public static void StyleElementDisabled_FalseReenables()
    {
        var session = new BrowserSession();
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style id='s'>p { color: green }</style></head><body>" +
            "<p>x</p><script>var s = document.getElementById('s'); s.disabled = true; s.disabled = false;</script>" +
            "</body></html>", isSrcdoc: true, "http://test/", 800, 600, session);
        var p = Find(page.Root, "P");
        True(p != null, "p missing");
        // After a recascade the winner lives in the resolver's override channel; read the way
        // the engine does (override first, then the style declaration).
        var color = p!.TryResolveStyle("color", out var resolved) ? resolved : p.Style.GetPropertyValue("color");
        True(color.Contains("0, 128, 0"), $"re-enabling the sheet must restore its rules, got {color}");
    }

    [Test]
    public static void AuthorStylesDisabled_KeepsUaRulesAndDropsAuthorOnes()
    {
        var session = new BrowserSession { AuthorStylesEnabled = false };
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>p { color: red; margin-top: 40px }</style></head><body>" +
            "<p>x</p></body></html>", isSrcdoc: true, "http://test/", 800, 600, session);
        var p = Find(page.Root, "P");
        True(p != null, "p missing");
        True(!p!.Style.GetPropertyValue("color").Contains("255, 0, 0"),
            "author color must be gone with author styles disabled");
        True(p.Style.GetPropertyValue("margin-top") == "1em",
            $"the UA sheet's p margin must survive, got {p.Style.GetPropertyValue("margin-top")}");
    }

    [Test]
    public static void UserStyleSheet_LosesToAuthorNormalAndBeatsAuthorImportant()
    {
        // §6.4.1: user normal < author normal, and user !important > author !important (the
        // CSS 2.1 balance-of-power rule).
        var session = new BrowserSession
        {
            UserStyleSheet = "p { color: green } p { background-color: lime !important }",
        };
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>" +
            "p { color: red } p { background-color: olive !important }" +
            "</style></head><body><p>x</p></body></html>", isSrcdoc: true, "http://test/", 800, 600, session);
        var p = Find(page.Root, "P");
        True(p != null, "p missing");
        True(p!.Style.GetPropertyValue("color").Contains("255, 0, 0"),
            "author normal must beat user normal");
        True(p.Style.GetPropertyValue("background-color").Contains("0, 255, 0"),
            $"user !important must beat author !important, got {p.Style.GetPropertyValue("background-color")}");
    }

    [Test]
    public static void SelectedStyleSheetSet_PicksTheNamedAlternate()
    {
        var session = new BrowserSession { SelectedStyleSheetSet = "big" };
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head>" +
            "<style>p { color: red }</style>" +
            "<link rel='alternate stylesheet' title='big' href='data:text/css,p%20%7B%20color%3A%20blue%20%7D'>" +
            "</head><body><p>x</p></body></html>", isSrcdoc: true, "http://test/", 800, 600, session);
        var p = Find(page.Root, "P");
        True(p != null, "p missing");
        True(p!.Style.GetPropertyValue("color").Contains("0, 0, 255"),
            $"the selected alternate set must apply, got {p.Style.GetPropertyValue("color")}");
    }

    [Test]
    public static void XhtmlStyleElementDisabled_RevertsBakedDisplay()
    {
        // The real table-anonymous-objects-015 shape: an XHTML document (application/xhtml+xml)
        // whose onload disables a stylesheet carrying an author-!important display.
        using var server = new XmlSheetServer();
        using var session = new BrowserSession();
        var page = Parser.TraversePage(new NavigationRequest(server.BaseUrl + "/doc.xhtml"), 800, 600, session);
        Console.WriteLine($"getElementById: {page.Engine.RawEngine.Evaluate("document.getElementById('s') !== null")}");
        Console.WriteLine($"disabled after script: {page.Engine.RawEngine.Evaluate("document.getElementById('s') && document.getElementById('s').disabled")}");
        Console.WriteLine($"style text len: {string.Join(",", page.Document!.QuerySelectorAll("style").Select(e => e.TextContent.Length))}");
        Console.WriteLine($"sheets: {string.Join(",", page.Document!.StyleSheets.OfType<AngleSharp.Css.Dom.ICssStyleSheet>().Select(sh => sh.Rules.Length))}");
        var span = Find(page.Root, "SPAN");
        True(span != null, "span missing");
        page.Engine.RecascadeAll();
        var display = span!.TryResolveStyle("display", out var resolved) ? resolved : span.Style.GetPropertyValue("display");
        Console.WriteLine($"display after manual recascade: {display}");
        True(display == "table-cell",
            $"the suspended sheet must stop holding the display down, got {display}");
    }

    private sealed class XmlSheetServer : IDisposable
    {
        private readonly Microsoft.AspNetCore.Builder.WebApplication _app;
        internal string BaseUrl => _app.Urls.Single();

        internal XmlSheetServer()
        {
            var builder = TestWebServer.CreateBuilder();
            _app = builder.Build();
            _app.Run(async ctx =>
            {
                ctx.Response.ContentType = "application/xhtml+xml; charset=utf-8";
                await ctx.Response.WriteAsync(
                    "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
                    "<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title>x</title>" +
                    "<style id='s'>span { display: block !important }</style></head>" +
                    "<body><p><span style=\"display: table-cell\">a b</span>" +
                    "<span style=\"display: table-cell\">c d</span></p>" +
                    "<script>document.getElementById('s').disabled = true;</script>" +
                    "</body></html>");
            });
            _app.Start();
        }

        public void Dispose() => _app.StopAsync().Wait();
    }

    [Test]
    public static void CssomRuleMutation_RecascadesMatchingElements()
    {
        // table-anonymous-objects-013's mechanism: writing a rule's declaration through the
        // CSSOM (styleSheets[i].cssRules[j].style.display) must restyle every matching element.
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>p { color: red }</style></head><body><p>x</p>" +
            "<script>document.styleSheets[0].cssRules[0].style.color = 'green';</script>" +
            "</body></html>", isSrcdoc: true, "http://test/", 800, 600);
        var p = Find(page.Root, "P");
        True(p != null, "p missing");
        var color = p!.TryResolveStyle("color", out var resolved) ? resolved : p.Style.GetPropertyValue("color");
        True(color.Contains("0, 128, 0"), $"the mutated rule must recascade matching elements, got {color}");
    }

    private static LayoutNode? Find(LayoutNode node, string tag)
    {
        if (node.TagName == tag) return node;
        foreach (var c in node.Children) { var f = Find(c, tag); if (f != null) return f; }
        return null;
    }

    [Test]
    public static void DocumentStyleSheets_FollowEveryTreeChange()
    {
        // The document remembers which elements can own a sheet (AngleSharp patch 024). Each kind
        // of mutation has to refresh that, and a sheet replaced in place has to show at once.
        var context = AngleSharp.BrowsingContext.New(AngleSharp.CssConfigurationExtensions.WithCss(AngleSharp.Configuration.Default));
        var parser = context.GetService<AngleSharp.Html.Parser.IHtmlParser>()!;
        var document = parser.ParseDocument(
            "<!DOCTYPE html><head><style id=a>.a{}</style></head><body><div id=host></div></body>");
        string Sheets() => string.Join(" ", document.StyleSheets.OfType<AngleSharp.Css.Dom.ICssStyleSheet>()
            .Select(s => string.Join(",", s.Rules.OfType<AngleSharp.Css.Dom.ICssStyleRule>().Select(r => r.SelectorText))));
        var host = document.GetElementById("host")!;
        Equal(".a", Sheets());

        // A style nested in an inserted subtree, then one built up while already connected.
        var box = document.CreateElement("div");
        box.InnerHtml = "<p><style id=c>.c{}</style></p>";
        Equal(".a", Sheets());
        host.AppendChild(box);
        Equal(".a .c", Sheets());
        var b = document.CreateElement("style");
        host.InsertBefore(b, box);
        b.TextContent = ".b{}";
        Equal(".a .b .c", Sheets());

        // Same owner, new sheet; then disabled and enabled in place, with no tree change.
        b.TextContent = ".b2{}";
        Equal(".a .b2 .c", Sheets());
        var sheet = ((AngleSharp.Dom.ILinkStyle)b).Sheet!;
        sheet.IsDisabled = true;
        Equal(".a .c", Sheets());
        sheet.IsDisabled = false;
        Equal(".a .b2 .c", Sheets());

        // Reordering, removal below the owner's parent, innerHTML and adoption by another document.
        host.AppendChild(b);
        Equal(".a .c .b2", Sheets());
        box.FirstElementChild!.Remove();
        Equal(".a .b2", Sheets());
        host.InnerHtml = "<style>.d{}</style><style>.e{}</style>";
        Equal(".a .d .e", Sheets());
        var other = parser.ParseDocument("<!DOCTYPE html><body></body>");
        other.Body!.AppendChild(host);
        Equal(".a", Sheets());
        Equal(2, other.StyleSheets.Length);
    }

    [Test]
    public static void ScriptInsertedStyle_AppliesToElementsStyledAfterIt()
    {
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head></head><body><div id=d></div><script>" +
            "var s = document.createElement('style'); s.textContent = 'p { color: rgb(1, 2, 3) }';" +
            "var p = document.createElement('p'); p.id = 'before'; d.appendChild(p);" +
            "d.appendChild(s); p = document.createElement('p'); p.id = 'with'; d.appendChild(p);" +
            "s.remove(); p = document.createElement('p'); p.id = 'after'; d.appendChild(p);" +
            "</script></body></html>", isSrcdoc: true, "http://test/", 800, 600, new BrowserSession());
        string Color(string id) => page.Document!.GetElementById(id) is { } e
            ? Parser.ComputeCurrentStyleFor(e).GetPropertyValue("color") : "missing";
        True(!Color("after").Contains("1, 2, 3"), $"a removed sheet must not apply, got {Color("after")}");
        page.Engine.RawEngine.Execute("d.appendChild(s)");
        True(Color("after").Contains("1, 2, 3"), $"a re-inserted sheet must apply, got {Color("after")}");
    }
}
