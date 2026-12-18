using Lite;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>HB2 (DOM authority residue) regressions. Pins the element-interface projection:
/// every element name the HTML 5.0 REC defines resolves to its own interface object (§4.2's
/// element interface table, read together with the obsolete-but-still-defined names of §10),
/// and a name the REC does not define resolves to <c>HTMLUnknownElement</c> rather than
/// <c>HTMLElement</c>. Also pins that the leaf interfaces reachable only through the table's
/// fallback (<c>HTMLUnknownElement</c>) or through CharacterData (<c>CDATASection</c>) exist as
/// globals, because WPT's dom/nodes fixtures brand-check them.
///
/// The <c>spacer</c>/<c>unknown</c> pair is the discriminator: <c>spacer</c> is listed by §10.2
/// as an obsolete feature, so it is a defined element and keeps <c>HTMLElement</c>; an invented
/// name is not, so it is <c>HTMLUnknownElement</c>. A projection that simply replaced the
/// <c>HTMLElement</c> fallback with <c>HTMLUnknownElement</c> would pass the second half of that
/// pair and fail the first.</summary>
public static class Html5Batch2DomAuthorityTests
{
    private static JsEngine Parsed(string html) =>
        Parser.ParseChildPage(html, isSrcdoc: true, "http://test/", 800, 600).Engine!;

    private static void Run(JsEngine engine, string js) => engine.RawEngine.Execute(js);

    private static string Eval(JsEngine engine, string expr) => engine.RawEngine.Evaluate(expr).ToString() ?? "";

    private static JsEngine Blank() => Parsed("<!doctype html><body></body></html>");

    // ---- §4.2 element interface table ----

    [Test]
    public static void CreateElement_SpanIsHTMLSpanElement()
    {
        var engine = Blank();
        Run(engine, """
            var e = document.createElement('span');
            globalThis.out = [
              typeof HTMLSpanElement,
              e instanceof HTMLSpanElement,
              e instanceof HTMLElement,
              Object.prototype.toString.call(e),
            ].join('|');
            """);
        Equal("function|true|true|[object HTMLSpanElement]", Eval(engine, "out"));
    }

    [Test]
    public static void CreateElement_UndefinedNameIsHTMLUnknownElement()
    {
        var engine = Blank();
        // "unknown" and "hi" appear in no table the REC defines.
        Run(engine, """
            var a = document.createElement('unknown');
            var b = document.createElement('hi');
            globalThis.out = [
              typeof HTMLUnknownElement,
              a instanceof HTMLUnknownElement,
              b instanceof HTMLUnknownElement,
              // HTMLUnknownElement chains to HTMLElement (§4.2), so the common surface survives.
              a instanceof HTMLElement,
              Object.prototype.toString.call(a),
            ].join('|');
            """);
        Equal("function|true|true|true|[object HTMLUnknownElement]", Eval(engine, "out"));
    }

    [Test]
    public static void CreateElement_ObsoleteButDefinedNamesStayHTMLElement()
    {
        var engine = Blank();
        // HTML 5.0 §10.2 lists these as obsolete features — defined, non-conforming elements.
        // They are therefore NOT HTMLUnknownElement.
        Run(engine, """
            var names = ['spacer', 'acronym', 'big', 'center', 'strike', 'tt', 'xmp',
                         'basefont', 'bgsound', 'blink', 'isindex', 'menuitem', 'multicol',
                         'nextid', 'nobr', 'noembed', 'noframes', 'rb', 'rtc'];
            var bad = [];
            for (var i = 0; i < names.length; i++) {
              var e = document.createElement(names[i]);
              if (!(e instanceof HTMLElement)) bad.push(names[i] + ':not-html');
              if (e instanceof HTMLUnknownElement) bad.push(names[i] + ':unknown');
            }
            globalThis.out = bad.join(',');
            """);
        Equal("", Eval(engine, "out"));
    }

    [Test]
    public static void CreateElement_ConformingNamesKeepTheirOwnInterfaces()
    {
        var engine = Blank();
        // A sample of the table that must not be disturbed by the fallback change.
        Run(engine, """
            var table = {
              div: 'HTMLDivElement', p: 'HTMLParagraphElement', a: 'HTMLAnchorElement',
              img: 'HTMLImageElement', input: 'HTMLInputElement', table: 'HTMLTableElement',
              tr: 'HTMLTableRowElement', td: 'HTMLTableCellElement', li: 'HTMLLIElement',
              abbr: 'HTMLElement', section: 'HTMLElement', article: 'HTMLElement',
            };
            var bad = [];
            for (var name in table) {
              var e = document.createElement(name);
              var want = table[name];
              if (!(e instanceof window[want])) bad.push(name + ':' + want);
              if (e instanceof HTMLUnknownElement) bad.push(name + ':unknown');
            }
            globalThis.out = bad.join(',');
            """);
        Equal("", Eval(engine, "out"));
    }

    [Test]
    public static void CreateElement_ForeignContentDoesNotBecomeUnknown()
    {
        var engine = Blank();
        // Scope note: interface selection here is by local name only — the projection carries no
        // namespace — so a `span` in the SVG namespace does NOT become SVGElement. That
        // namespace-driven selection is a separate, parked engine gap (dom/nodes
        // createElementNS-cloneNode, Element-interface). What this pins is the property the
        // HTMLUnknownElement fallback is responsible for: narrowing the HTML fallback must not
        // widen "unknown" over foreign content that the REC gives no interface of its own.
        Run(engine, """
            var svg = document.createElement('svg');
            var mi = document.createElement('mi');
            var ann = document.createElement('annotation-xml');
            globalThis.out = [
              svg instanceof SVGElement,
              mi instanceof HTMLUnknownElement,
              ann instanceof HTMLUnknownElement,
              mi instanceof HTMLElement,
            ].join('|');
            """);
        Equal("true|false|false|true", Eval(engine, "out"));
    }

    // ---- leaf interfaces reachable only through the fallback / CharacterData ----

    [Test]
    public static void CharacterDataLeafInterfaces_AreGlobals()
    {
        var engine = Blank();
        // WPT dom/nodes fixtures reference these constructors by name; a ReferenceError there
        // fails the whole file, not one subtest.
        Run(engine, """
            globalThis.out = [
              typeof CDATASection,
              typeof ProcessingInstruction,
              typeof HTMLUnknownElement,
              typeof HTMLSpanElement,
              typeof HTMLMediaElement,
            ].join('|');
            """);
        Equal("function|function|function|function|function", Eval(engine, "out"));
    }

    [Test]
    public static void InterfaceObjects_StillRejectDirectConstruction()
    {
        var engine = Blank();
        // §4.2: these are not constructible; only the fallback's identity moved, not the
        // illegal-constructor contract the WPT fixtures assert.
        Run(engine, """
            var out = [];
            for (var name of ['HTMLSpanElement', 'HTMLUnknownElement']) {
              try { new window[name](); out.push(name + ':constructed'); }
              catch (e) { out.push(name + ':' + e.name); }
            }
            globalThis.out = out.join('|');
            """);
        Equal("HTMLSpanElement:TypeError|HTMLUnknownElement:TypeError", Eval(engine, "out"));
    }

    // ---- HTML §2.5.2 HTMLHyperlinkElementUtils on a / area ----

    [Test]
    public static void HyperlinkUtils_ResolveHrefAgainstBaseUrl()
    {
        var engine = Parsed("""<!doctype html><body><a id=h href="/x?q=1#f">t</a></body></html>""");
        Run(engine, """
            var a = document.getElementById('h');
            globalThis.out = [
              a.href, a.origin, a.protocol, a.host, a.hostname, a.port,
              a.pathname, a.search, a.hash
            ].join('|');
            """);
        Equal("http://test/x?q=1#f|http://test|http:|test|test||/x|?q=1|#f", Eval(engine, "out"));
    }

    [Test]
    public static void HyperlinkUtils_AbsentHrefIsEmptyString()
    {
        var engine = Parsed("""<!doctype html><body><a id=h>t</a></body></html>""");
        Run(engine, """
            var a = document.getElementById('h');
            globalThis.out = [a.href, a.search, a.hash].join('|');
            """);
        Equal("||", Eval(engine, "out"));
    }

    [Test]
    public static void HyperlinkUtils_ComponentSetterRewritesTheHrefAttribute()
    {
        var engine = Parsed("""<!doctype html><body><a id=h href="/x?q=1#f">t</a></body></html>""");
        // The REC's setters mutate the URL and re-serialise it into href, so the change is
        // observable through getAttribute — not only through the member it was set on.
        Run(engine, """
            var a = document.getElementById('h');
            a.search = '?y=2';
            var afterSearch = a.getAttribute('href');
            a.hash = 'g';
            var afterHash = a.getAttribute('href');
            a.pathname = '/z';
            globalThis.out = [afterSearch, afterHash, a.getAttribute('href'), a.search, a.hash].join('|');
            """);
        // Setting `search` leaves the fragment alone (the REC's setters mutate one component of
        // the URL), so the hash from the original href is still there in afterSearch.
        Equal("http://test/x?y=2#f|http://test/x?y=2#g|http://test/z?y=2#g|?y=2|#g", Eval(engine, "out"));
    }

    [Test]
    public static void HyperlinkUtils_HrefSetterStoresTheAttributeVerbatim()
    {
        var engine = Parsed("""<!doctype html><body><a id=h>t</a></body></html>""");
        Run(engine, """
            var a = document.getElementById('h');
            a.href = '/rel?k=v';
            globalThis.out = [a.getAttribute('href'), a.href, a.search].join('|');
            """);
        Equal("/rel?k=v|http://test/rel?k=v|?k=v", Eval(engine, "out"));
    }

    [Test]
    public static void HyperlinkUtils_AppliesToAnchorAndAreaOnly()
    {
        var engine = Parsed("""
            <!doctype html><body>
            <area id=ar href="/p?z=1"><div id=d></div><img id=i src="/s.png">
            </body></html>
            """);
        // §2.5.2 puts the mixin on the hyperlink elements (a, area); a div and an img carry no
        // hyperlink members, so their component getters stay empty rather than inventing a URL.
        Run(engine, """
            var ar = document.getElementById('ar');
            var d = document.getElementById('d');
            var i = document.getElementById('i');
            globalThis.out = [
              ar.href, ar.search,
              d.href === '', d.search === '',
              i.href === '',
            ].join('|');
            """);
        Equal("http://test/p?z=1|?z=1|true|true|true", Eval(engine, "out"));
    }
}
