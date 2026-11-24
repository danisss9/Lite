using Lite;
using Lite.Models;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>K2 "one selector route": element.matches/webkitMatchesSelector exist and every
/// selector surface (matches, closest, querySelector*) goes through the ONE authoritative
/// engine — the AngleSharp mirror's engine whenever the page has an authoritative DOM, the
/// projection SelectorEngine only for synthetic roots — so two facades of the same document
/// can never disagree about whether an element matches a selector string.</summary>
public static class SelectorRouteTests
{
    private static JsEngine Parsed(string html) =>
        Parser.ParseChildPage(html, isSrcdoc: true, "http://test/", 800, 600).Engine!;

    private static void Run(JsEngine engine, string js) => engine.RawEngine.Execute(js);

    private static object? Eval(JsEngine e, string expr) => e.RawEngine.Evaluate(expr).ToObject();

    private static bool JsBool(JsEngine e, string expr) => (bool)Eval(e, expr)!;

    private static string JsStr(JsEngine e, string expr) => (string)Eval(e, expr)!;

    [Test]
    public static void Matches_ExistsAndAgreesWithQuerySelector()
    {
        var engine = Parsed("<!doctype html><body><p id='a' class='x'>hi</p><p id='b'>bye</p>");
        Equal(true, JsBool(engine, "document.getElementById('a').matches('p.x')"));
        Equal(false, JsBool(engine, "document.getElementById('b').matches('p.x')"));
        // The same selector through the document query must agree with the element's own
        // answer — the K2 invariant the dual-engine split used to break.
        Equal(true, JsBool(engine, "document.querySelector('p.x') === document.getElementById('a')"));
        Equal(true, JsBool(engine, "[...document.querySelectorAll('p')].every(p => p.matches('p'))"));
    }

    [Test]
    public static void Matches_SupportsSelectorsTheProjectionEngineLacks()
    {
        // The case-insensitive attribute flag is living-standard selector syntax the
        // projection engine cannot parse; the authoritative route must decide it.
        var engine = Parsed("<!doctype html><body><div data-x='ABC'></div>");
        Equal(true, JsBool(engine, "document.querySelector('div').matches('[data-x=\"abc\" i]')"));
        Equal(false, JsBool(engine, "document.querySelector('div').matches('[data-x=\"abc\"]')"));
    }

    [Test]
    public static void Matches_InvalidSelectorThrowsCatchableSyntaxError()
    {
        var engine = Parsed("<!doctype html><body><p></p>");
        Run(engine, """
            try { document.querySelector('p').matches('p >>'); }
            catch (e) { globalThis.__err = e.name; }
            """);
        Equal("SyntaxError", JsStr(engine, "__err"));
    }

    [Test]
    public static void WebkitMatchesSelector_IsTheSameAnswer()
    {
        var engine = Parsed("<!doctype html><body><span class='q'></span>");
        Equal(true, JsBool(engine, "document.querySelector('span').webkitMatchesSelector('.q')"));
    }

    [Test]
    public static void Closest_WalksDomAncestorsThroughTheAuthoritativeRoute()
    {
        // The folded-text projection has no #text children for mixed content; the DOM walk
        // still sees the real structure (closest over an element inside a folded parent).
        var engine = Parsed("""
            <!doctype html><body><section id='s'><article><p id='p'>text</p></article></section>
            """);
        Equal("ARTICLE", JsStr(engine, "document.getElementById('p').closest('article').tagName"));
        Equal("SECTION", JsStr(engine, "document.getElementById('p').closest('#s').tagName"));
        True(JsBool(engine, "document.getElementById('p').closest('aside') === null"));
        // Ancestor-or-self: the section matches itself.
        Equal(true, JsBool(engine, "document.getElementById('s').closest('#s') === document.getElementById('s')"));
    }

    [Test]
    public static void Closest_InvalidSelectorThrowsCatchableSyntaxError()
    {
        var engine = Parsed("<!doctype html><body><p></p>");
        Run(engine, """
            try { document.querySelector('p').closest('p ~~'); }
            catch (e) { globalThis.__err = e.name; }
            """);
        Equal("SyntaxError", JsStr(engine, "__err"));
    }

    [Test]
    public static void SyntheticRoots_StillRouteThroughTheProjectionEngine()
    {
        var sample = Parser.ParseFragment("<span class='k'></span>")[0];
        var root = new LayoutNode(null, "HTML", "", sample.Style);
        root.AddChild(new LayoutNode(null, "BODY", "", sample.Style));
        var engine = JsEngine.Create(root);
        engine.Execute(@"
            var span = document.createElement('span');
            span.setAttribute('class', 'k');
            document.body.appendChild(span);
            globalThis.__m = span.matches('.k');
            globalThis.__c = span.closest('body') !== null;
        ");
        Equal(true, JsBool(engine, "__m"));
        Equal(true, JsBool(engine, "__c"));
    }
}
