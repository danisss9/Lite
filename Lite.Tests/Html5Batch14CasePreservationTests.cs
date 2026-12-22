using Lite;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// S1 batch 14 pins (rulings-batch-14.md, fork patch 022): SVG/MathML element factories preserve
/// the caller's spelling for createElementNS. DOM4's createElementNS lowercasing step and the
/// tagName/nodeName uppercasing rule are HTML-namespace-only, so for SVG/MathML/foreign
/// namespaces localName is the verbatim post-validate-and-extract name and tagName/nodeName the
/// verbatim qualified name — in the 2014 REC window and today alike. The HTML-namespace half of
/// S2's request is ruled post-target (rulings-batch-14.md R1): the 2014-window DOM4 requires
/// localName lowercased for HTML-ns in HTML documents, and the fork's hardcoded-constant
/// constructors produce exactly that for known tags — pinned here so a later living-standard
/// absorption fails loudly. WPT evidence: Element-tagName.html (SVG test, WPT bb8e60071b
/// 2014-10-30), Node-nodeName.html, case.js; before/after reports s1-b14-before.json →
/// s1-b14-after.json.
/// </summary>
public static class Html5Batch14CasePreservationTests
{
    private const string SvgNs = "http://www.w3.org/2000/svg";
    private const string MathNs = "http://www.w3.org/1998/Math/MathML";
    private const string HtmlNs = "http://www.w3.org/1999/xhtml";

    private static JsEngine Parsed(string html) =>
        Parser.ParseChildPage(html, isSrcdoc: true, "http://s1.test/b14", 800, 600).Engine!;

    private static void Run(JsEngine engine, string js) => engine.RawEngine.Execute(js);

    private static string Eval(JsEngine engine, string expr) => engine.RawEngine.Evaluate(expr).ToString() ?? "";

    [Test]
    public static void Svg_CreateElementNS_PreservesCallerSpelling()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, $"""
            var a = document.createElementNS('{SvgNs}', 'SVG');
            var b = document.createElementNS('{SvgNs}', 's:SVG');
            var c = document.createElementNS('{SvgNs}', 'textPath');
            var d = document.createElementNS('{SvgNs}', 'circle');
            globalThis.out = [
                a.localName, a.tagName, a.nodeName, String(a.prefix),
                b.localName, b.tagName, String(b.prefix),
                c.localName, c.tagName,
                d.localName, d.tagName
            ].join('|');
            """);
        Equal("SVG|SVG|SVG|null|SVG|s:SVG|s|textPath|textPath|circle|circle", Eval(engine, "out"));
    }

    [Test]
    public static void Math_CreateElementNS_PreservesCallerSpelling()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, $"""
            var a = document.createElementNS('{MathNs}', 'MN');
            var b = document.createElementNS('{MathNs}', 'mtext');
            globalThis.out = [a.localName, a.tagName, a.nodeName, b.localName, b.tagName].join('|');
            """);
        Equal("MN|MN|MN|mtext|mtext", Eval(engine, "out"));
    }

    [Test]
    public static void Svg_Clone_PreservesVerbatimCasing()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, $"""
            var a = document.createElementNS('{SvgNs}', 'SVG');
            var clone = a.cloneNode(false);
            globalThis.out = clone.localName + '|' + clone.tagName;
            """);
        Equal("SVG|SVG", Eval(engine, "out"));
    }

    [Test]
    public static void Svg_GetElementsByTagName_MatchesVerbatimQualifiedName()
    {
        // R4: non-HTML namespaces match the qualified name exactly (era-invariant DOM4 rule);
        // with the authority holding the verbatim name, both directions must behave.
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, $"""
            var a = document.createElementNS('{SvgNs}', 'SVG');
            document.body.appendChild(a);
            var upper = document.getElementsByTagName('SVG').length;
            var lower = document.getElementsByTagName('svg').length;
            globalThis.out = upper + '|' + lower;
            """);
        Equal("1|0", Eval(engine, "out"));
    }

    [Test]
    public static void Html_CreateElementNS_KnownTagLowercasingStandsPer2014Rec()
    {
        // R1 ruling pin: the 2014-window DOM4 createElementNS lowercases localName for the HTML
        // namespace in HTML documents; the fork's hardcoded-constant constructors produce exactly
        // that for known tags. The living-standard verbatim assertion is post-target
        // (rulings-batch-14.md R1) — this pin fails loudly if the HTML factory is ever threaded
        // toward it without a re-ruling. tagName uppercasing is era-invariant and must keep working.
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, $"""
            var a = document.createElementNS('{HtmlNs}', 'SPAN');
            var b = document.createElementNS('{HtmlNs}', 'html:SPAN');
            globalThis.out = [a.localName, a.tagName, b.localName, b.tagName, b.prefix].join('|');
            """);
        Equal("span|SPAN|span|HTML:SPAN|html", Eval(engine, "out"));
    }

    [Test]
    public static void ParsedSvgContent_KeepsCanonicalNames()
    {
        // The parser's foreign-content path passes tokenizer-canonical names through the same
        // factory; patch 022 must not change parsed content (zero-loss).
        var engine = Parsed("<!doctype html><body><svg><circle></circle><foreignObject></foreignObject></svg><math><mn>1</mn></math></body></html>");
        Run(engine, """
            var svg = document.querySelector('svg');
            var circle = document.querySelector('circle');
            var fo = document.querySelector('foreignObject');
            var mn = document.querySelector('mn');
            globalThis.out = [svg.localName, circle.localName, fo.localName, mn.localName,
                svg.namespaceURI === 'http://www.w3.org/2000/svg',
                mn.namespaceURI === 'http://www.w3.org/1998/Math/MathML'].join('|');
            """);
        Equal("svg|circle|foreignObject|mn|true|true", Eval(engine, "out"));
    }
}
