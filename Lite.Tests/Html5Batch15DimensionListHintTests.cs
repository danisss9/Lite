using Lite.Extensions;
using Lite.Models;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// S1 batch 15 pins (rulings-batch-s1-15.md): list-type parent-independence + `none`, the
/// marginwidth/marginheight/side-margin hint family with marginwidth precedence, iframe
/// margin-attribute PROPAGATION to the child document body (R4 corrected target), and the
/// pixel-length numeric-prefix parsing algorithm. Hint values are read from the layout node's
/// override channel (LayoutNode.StyleOverrides via TryResolveStyle — no cascaded fallback);
/// UA-sheet values via the cascaded Style. Every pin asserts presence AND absence cases so a
/// wrong mapping fails loudly (both-ways). WPT evidence: li/ul/ol-type-supported.html(+ref),
/// iframe-body-margin-attributes.html, iframe-marginwidth-marginheight.html,
/// pixel-length-attributes.html; before/after reports s1-b15-before.json → s1-b15-final.json.
/// The iframe frameborder + UA default border (R7) and the replaced-border solid-style leg
/// (R6 amendment) are DEFERRED to the joint S1+S7 border-visibility item — see the ruling
/// sheet; no pin here asserts them.
/// </summary>
public static class Html5Batch15DimensionListHintTests
{
    private static Page Parse(string html)
        => Parser.ParseChildPage("<!doctype html>" + html, true, "http://s1.test/b15", 400, 300);

    private static LayoutNode? Find(LayoutNode node, Func<LayoutNode, bool> match)
    {
        if (match(node)) return node;
        foreach (var child in node.Children)
            if (Find(child, match) is { } hit) return hit;
        return null;
    }

    private static void Collect(LayoutNode node, Func<LayoutNode, bool> match, List<LayoutNode> into)
    {
        if (match(node)) into.Add(node);
        foreach (var child in node.Children) Collect(child, match, into);
    }

    private static LayoutNode FindTag(LayoutNode root, string tag)
        => Find(root, n => n.TagName == tag)
           ?? throw new Exception($"no <{tag}> node in the layout tree");

    private static LayoutNode ChildBodyOf(LayoutNode pageRoot)
    {
        var iframe = FindTag(pageRoot, "IFRAME");
        var child = iframe.ChildPage ?? throw new Exception("no child page on iframe node");
        return FindTag(child.Root, "BODY");
    }

    private static string Hint(LayoutNode node, string prop)
        => node.TryResolveStyle(prop, out var v) ? v
           : throw new Exception($"no override-channel value for '{prop}' on <{node.TagName}>");

    private static string Cascaded(LayoutNode node, string prop)
        => node.Style.GetPropertyValueSafe(prop) ?? "";

    private static bool HasHint(LayoutNode node, string prop) => node.HintAppliedProps.Contains(prop);

    // ---- R1/R2/R3: list type keywords ----

    [Test]
    public static void ListType_LiBothKeywordSetsParentIndependent()
    {
        // <ul><li type=1> → decimal (ol-set wins inside a ul); <ol><li type=disc> → disc
        // (ul-set wins inside an ol); bare <li type=square> → square (no parent at all).
        var page = Parse("<ul><li type=1>a</li></ul><ol><li type=disc>b</li></ol><li type=square>c</li>");
        var items = new List<LayoutNode>();
        Collect(page.Root, n => n.TagName == "LI", items);
        Equal(3, items.Count);
        Equal("decimal", Hint(items[0], "list-style-type"));
        Equal("disc", Hint(items[1], "list-style-type"));
        Equal("square", Hint(items[2], "list-style-type"));
    }

    [Test]
    public static void ListType_LiOlSetCaseSignificantUlSetCaseInsensitive()
    {
        var page = Parse("<li type=A>a</li><li type=a>b</li><li type=I>c</li><li type=i>d</li><li type=DISC>e</li><li type=NoNe>f</li>");
        var items = new List<LayoutNode>();
        Collect(page.Root, n => n.TagName == "LI", items);
        Equal("upper-alpha", Hint(items[0], "list-style-type"));
        Equal("lower-alpha", Hint(items[1], "list-style-type"));
        Equal("upper-roman", Hint(items[2], "list-style-type"));
        Equal("lower-roman", Hint(items[3], "list-style-type"));
        Equal("disc", Hint(items[4], "list-style-type"));
        Equal("none", Hint(items[5], "list-style-type"));
    }

    [Test]
    public static void ListType_NonAsciiFoldGuardStillHolds()
    {
        // U+017F LATIN SMALL LETTER LONG S must NOT fold to s: <li type=ſquare> gets no hint.
        var page = Parse("<li type=\u017Fquare>a</li><li type=1>b</li>");
        var items = new List<LayoutNode>();
        Collect(page.Root, n => n.TagName == "LI", items);
        True(!HasHint(items[0], "list-style-type"), "U+017F spelling must not produce a hint");
        Equal("decimal", Hint(items[1], "list-style-type"));
    }

    [Test]
    public static void ListType_UlNoneMapsLiNoneMapsOlNoneDoesNot()
    {
        var page = Parse("<ul type=none><li>x</li></ul><ul type=NoNe><li>y</li></ul><ol type=none><li>z</li></ol><ol type=1><li>w</li></ol>");
        var uls = new List<LayoutNode>(); var ols = new List<LayoutNode>();
        Collect(page.Root, n => n.TagName == "UL", uls);
        Collect(page.Root, n => n.TagName == "OL", ols);
        Equal("none", Hint(uls[0], "list-style-type"));
        Equal("none", Hint(uls[1], "list-style-type"));
        True(!HasHint(ols[0], "list-style-type"), "none is not a valid ol keyword (R3)");
        Equal("decimal", Hint(ols[1], "list-style-type"));
    }

    // ---- R4/R5: marginwidth family + pixel-length parsing (own attributes) ----

    [Test]
    public static void MarginHints_MarginwidthBeatsSideSpecific()
    {
        var page = Parse("<body marginwidth=20 marginheight=30 leftmargin=10 topmargin=5 rightmargin=11 bottommargin=6>x</body>");
        var body = FindTag(page.Root, "BODY");
        Equal("20px", Hint(body, "margin-left"));
        Equal("20px", Hint(body, "margin-right"));
        Equal("30px", Hint(body, "margin-top"));
        Equal("30px", Hint(body, "margin-bottom"));
    }

    // R13 addendum (2026-12-23): leftmargin/topmargin apply to BOTH sides; rightmargin/
    // bottommargin are IGNORED (WPT body-margin-1-ref/2-ref + 1c/1d + 2c/2d + 3a/3b;
    // whatwg/html#11879). Both-ways: presence AND absence asserted.

    [Test]
    public static void MarginHints_LeftmarginTopmarginApplyToBothSides()
    {
        // WPT body-margin-1c/1d: <body leftmargin='100'> matches a ref with
        // margin-left:100px AND margin-right:100px. Same for topmargin vertically (2-ref).
        var p1 = Parse("<body leftmargin=11 topmargin=13>x</body>");
        var b1 = FindTag(p1.Root, "BODY");
        Equal("11px", Hint(b1, "margin-left"));
        Equal("11px", Hint(b1, "margin-right")); // both sides
        Equal("13px", Hint(b1, "margin-top"));
        Equal("13px", Hint(b1, "margin-bottom")); // both sides
        // rightmargin present alongside leftmargin: ignored, leftmargin still covers both sides.
        var p2 = Parse("<body leftmargin=11 rightmargin=12>x</body>");
        var b2 = FindTag(p2.Root, "BODY");
        Equal("11px", Hint(b2, "margin-left"));
        Equal("11px", Hint(b2, "margin-right")); // NOT 12px — rightmargin ignored (3a/3b)
    }

    [Test]
    public static void MarginHints_RightmarginBottommarginIgnored()
    {
        // WPT body-margin-3a (standards) + 3b (quirks): <body rightmargin=100 bottommargin=100>
        // asserts all four computed margins at the 8px UA default — no hint at all.
        var page = Parse("<body rightmargin=12 bottommargin=14>x</body>");
        var body = FindTag(page.Root, "BODY");
        True(!HasHint(body, "margin-left"), "rightmargin/bottommargin must not hint margin-left");
        True(!HasHint(body, "margin-right"), "rightmargin must not hint margin-right");
        True(!HasHint(body, "margin-top"), "rightmargin/bottommargin must not hint margin-top");
        True(!HasHint(body, "margin-bottom"), "bottommargin must not hint margin-bottom");
    }

    [Test]
    public static void PixelLength_NumericPrefixFractionTruncatedSuffixIgnored()
    {
        var p1 = Parse("<body marginwidth=\"200.25\">a</body>");
        var p2 = Parse("<body marginwidth=\"200%\">b</body>");
        var p3 = Parse("<body marginwidth=\"200in\">c</body>");
        var p4 = Parse("<body marginwidth=\"+200\">d</body>");
        var p5 = Parse("<body marginwidth=\"   00523   \">e</body>");
        Equal("200px", Hint(FindTag(p1.Root, "BODY"), "margin-left"));
        Equal("200px", Hint(FindTag(p2.Root, "BODY"), "margin-left"));
        Equal("200px", Hint(FindTag(p3.Root, "BODY"), "margin-left"));
        Equal("200px", Hint(FindTag(p4.Root, "BODY"), "margin-left"));
        Equal("523px", Hint(FindTag(p5.Root, "BODY"), "margin-left"));
    }

    [Test]
    public static void PixelLength_NegativeNonzeroAndGarbageProduceNoHint()
    {
        var p1 = Parse("<body marginwidth=\"-5\">a</body>");
        var p2 = Parse("<body marginwidth=\"abc\">b</body>");
        var p3 = Parse("<body marginwidth=\"-0\">c</body>");
        var b1 = FindTag(p1.Root, "BODY"); var b2 = FindTag(p2.Root, "BODY"); var b3 = FindTag(p3.Root, "BODY");
        True(!HasHint(b1, "margin-left"), "negative nonzero must not hint");
        True(!HasHint(b2, "margin-left"), "no digits must not hint");
        Equal("0px", Hint(b3, "margin-left")); // "-0" parses to zero → 0px (WPT valid_values)
    }

    // ---- R4 corrected target: iframe margin attributes propagate to the CHILD body ----

    [Test]
    public static void MarginHints_IframeMarginwidthPropagatesToChildBody()
    {
        // WPT pixel-length-attributes.html createIframe/createFrame: the attribute is set on
        // the FRAME element, the computed style is asserted on contentDocument.body.
        var page = Parse("<iframe marginwidth=10 marginheight=20 srcdoc=\"<body>x</body>\"></iframe>");
        var iframe = FindTag(page.Root, "IFRAME");
        var childBody = ChildBodyOf(page.Root);
        Equal("10px", Hint(childBody, "margin-left"));
        Equal("10px", Hint(childBody, "margin-right"));
        Equal("20px", Hint(childBody, "margin-top"));
        Equal("20px", Hint(childBody, "margin-bottom"));
        // The iframe element itself is NOT hinted (no WPT test pins iframe-element margins).
        True(!HasHint(iframe, "margin-left"), "iframe element must not be hinted");
        True(!HasHint(iframe, "margin-top"), "iframe element must not be hinted");
    }

    [Test]
    public static void MarginHints_ChildBodyOwnAttributesBeatPropagated()
    {
        // WPT iframe-body-margin-attributes.html, both iframe cases: iframe marginwidth=10
        // marginheight=10; the child body's own attributes win → all four margins 20px.
        var p1 = Parse("<iframe marginwidth=10 marginheight=10 srcdoc=\"<body topmargin=20 rightmargin=20 bottommargin=20 leftmargin=20>x</body>\"></iframe>");
        var p2 = Parse("<iframe marginwidth=10 marginheight=10 srcdoc=\"<body marginwidth=20 marginheight=20>x</body>\"></iframe>");
        foreach (var page in new[] { p1, p2 })
        {
            var childBody = ChildBodyOf(page.Root);
            Equal("20px", Hint(childBody, "margin-left"));
            Equal("20px", Hint(childBody, "margin-right"));
            Equal("20px", Hint(childBody, "margin-top"));
            Equal("20px", Hint(childBody, "margin-bottom"));
        }
    }

    [Test]
    public static void MarginHints_OwnSideSpecificBeatsPropagatedMarginwidth()
    {
        // WPT body-margin-1k/1l: the child body's own leftmargin beats the iframe's propagated
        // marginwidth ON BOTH SIDES (R13 addendum — corrects the batch-15 "unpinned mix" note).
        var page = Parse("<iframe marginwidth=10 srcdoc=\"<body leftmargin=20>x</body>\"></iframe>");
        var childBody = ChildBodyOf(page.Root);
        Equal("20px", Hint(childBody, "margin-left"));
        Equal("20px", Hint(childBody, "margin-right")); // own leftmargin covers both sides
    }

    [Test]
    public static void MarginHints_ParentBodyUnaffectedByIframeAttributes()
    {
        var page = Parse("<body marginwidth=5>x</body><iframe marginwidth=10 srcdoc=\"<body>y</body>\"></iframe>");
        var outerBody = FindTag(page.Root, "BODY");
        Equal("5px", Hint(outerBody, "margin-left"));
        Equal("10px", Hint(ChildBodyOf(page.Root), "margin-left"));
    }

    [Test]
    public static void MarginHints_InvalidPropagatedValueProducesNoHint()
    {
        var p1 = Parse("<iframe marginwidth=-5 srcdoc=\"<body>x</body>\"></iframe>");
        var p2 = Parse("<iframe marginwidth=abc srcdoc=\"<body>x</body>\"></iframe>");
        foreach (var page in new[] { p1, p2 })
            True(!HasHint(ChildBodyOf(page.Root), "margin-left"),
                "invalid propagated marginwidth must not hint");
    }

    [Test]
    public static void MarginHints_NoAttributeMirroringOnChildBody()
    {
        // WPT iframe-marginwidth-marginheight.html: iframe marginwidth=0 marginheight=0 →
        // the child document's body carries ZERO attributes (hints are derived, not mirrored).
        var page = Parse("<iframe marginwidth=0 marginheight=0 srcdoc=\"<body>x</body>\"></iframe>");
        var childBody = ChildBodyOf(page.Root);
        var el = childBody.DomNode as AngleSharp.Dom.IElement
                 ?? throw new Exception("child body has no DOM element");
        Equal(0, el.Attributes.Length);
        Equal("0px", Hint(childBody, "margin-left")); // propagated 0px hint still applies
    }

    [Test]
    public static void MarginHints_NestedIframePropagationDoesNotLeak()
    {
        // Guards the ParseState save/restore discipline: the grandchild gets the INNER
        // iframe's attributes, the child body keeps its own (beating the outer iframe's
        // propagated value), the top-level body gets only its own.
        var page = Parse("<body marginwidth=1>x</body><iframe marginwidth=10 srcdoc=\"<body marginwidth=2>y</body><iframe marginwidth=30 srcdoc=&quot;<body>z</body>&quot;></iframe>\"></iframe>");
        Equal("1px", Hint(FindTag(page.Root, "BODY"), "margin-left"));
        var childRoot = FindTag(page.Root, "IFRAME").ChildPage!.Root;
        Equal("2px", Hint(FindTag(childRoot, "BODY"), "margin-left"));
        Equal("2px", Hint(FindTag(childRoot, "BODY"), "margin-right"));
        var grandchildRoot = FindTag(childRoot, "IFRAME").ChildPage!.Root;
        Equal("30px", Hint(FindTag(grandchildRoot, "BODY"), "margin-left"));
    }

    // ---- Child-document pipeline (converted diagnostic). Box-derived values are NOT
    // pinned: no layout pass runs on child trees yet (S7/S3 gap — patch request
    // s1-b15-s7-child-page-layout.md); pins assert the channels this batch owns. ----

    [Test]
    public static void ChildDocument_OriginSheetsAndOwnHintsApply()
    {
        // Converted from the batch-15 diagnostic probe: the child document DOES receive the
        // origin sheets (cascaded UA body margin 8px) and its own presentational hints
        // (override 20px). Box-derived computed values read 0 until child-tree layout runs —
        // engine gap, recorded in the ruling sheet, not pinned here.
        var page = Parse("<iframe srcdoc=\"<body topmargin=20 leftmargin=20>x</body>\"></iframe>");
        var childBody = ChildBodyOf(page.Root);
        Equal("20px", Hint(childBody, "margin-top"));
        Equal("20px", Hint(childBody, "margin-left"));
        Equal("8px", Cascaded(childBody, "margin-top"));
    }

    // ---- R6 (amended): replaced border parsing only; the solid-style leg is deferred ----

    [Test]
    public static void ReplacedBorder_PixelLengthParsing()
    {
        var p1 = Parse("<img border=\"200.25\">");
        var p2 = Parse("<img border=\"200%\">");
        var p3 = Parse("<img border=\"0\">");
        var p4 = Parse("<img border=\"-5\">");
        var i1 = FindTag(p1.Root, "IMG"); var i2 = FindTag(p2.Root, "IMG");
        var i3 = FindTag(p3.Root, "IMG"); var i4 = FindTag(p4.Root, "IMG");
        Equal("200px", Hint(i1, "border-top-width"));
        Equal("200px", Hint(i2, "border-top-width"));
        Equal("0px", Hint(i3, "border-top-width"));
        True(!HasHint(i4, "border-top-width"), "negative border must not hint");
        // border-style is intentionally NOT asserted: the solid leg is deferred to the joint
        // S1+S7 border-visibility item (rulings-batch-s1-15.md R6 amendment) — no vendored
        // WPT test pins border-attribute → border-style.
    }
}
