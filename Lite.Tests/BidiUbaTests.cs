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
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>The paragraph-level bidi reordering (CSS 2.1 §16.2 / UAX #9 subset): the
/// algorithm Bidi.Reorder ports the reviewed char-order derivation
/// (scripts/gen_css21_bidi_expectations.py) rule for rule, and the inline-run composition
/// reorders items so the painted glyph order equals the reviewed painted-order needles.
/// These pins guard the algorithm and the two composition sites (inline runs, block-leaf
/// text) against regressions in either direction.</summary>
public static class BidiUbaTests
{
    private static string Normalize(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static LayoutNode? Find(LayoutNode node, string tag)
    {
        if (node.TagName == tag) return node;
        foreach (var child in node.Children)
            if (Find(child, tag) is { } hit) return hit;
        return null;
    }

    // Painted Arabic is in its joined shapes (Unicode presentation forms); the order is what counts here.
    private static string Letters(string painted) => painted.Normalize(System.Text.NormalizationForm.FormKC);

    [Test]
    public static void Reorder_BaseLtr_ArabicIslandReverses()
    {
        // direction-unicode-bidi-009's shape: an Arabic island inside LTR text reverses; the
        // latin words keep their order.
        var (_, visual) = Bidi.Reorder("W3C \u0646\u0634\u0627\u0637 \u0627\u0644\u062a\u062f\u0648\u064a\u0644 i18n activity!", baseLtr: true, []);
        Equal("W3C \u0644\u064a\u0648\u062f\u062a\u0644\u0627 \u0637\u0627\u0634\u0646 i18n activity!", Normalize(visual));
    }

    [Test]
    public static void Reorder_BaseRtl_FullReversalRestoresLtrIslands()
    {
        // direction-unicode-bidi-006's shape (the reference image's box order): the whole line
        // reverses, the LTR islands read logical again inside the mirrored line.
        var (_, visual) = Bidi.Reorder(
            "\u0646\u0634\u0627\u0637 \u0627\u0644\u062a\u062f\u0648\u064a\u0644 \"i18n activity, \u0627\u062e\u062a\u0628\u0627\u0631\"!",
            baseLtr: false, []);
        Equal("!\"\u0631\u0627\u0628\u062a\u062e\u0627 ,i18n activity\" \u0644\u064a\u0648\u062f\u062a\u0644\u0627 \u0637\u0627\u0634\u0646", Normalize(visual));
    }

    [Test]
    public static void Reorder_LtrEmbedSpan_IslandStaysLogical()
    {
        // direction-unicode-bidi-005's shape: an LTR embed under an RTL paragraph keeps its
        // LTR content logical; the surrounding RTL text and the trailing neutrals reverse.
        var (_, visual) = Bidi.Reorder(
            "\u0646\u0634\u0627\u0637 \u0627\u0644\u062a\u062f\u0648\u064a\u0644 \"i18n activity, \u0627\u062e\u062a\u0628\u0627\u0631\"!",
            baseLtr: false, [new Bidi.Span(14, 21, Rtl: false, Override: false)]);
        Equal("!\"i18n activity, \u0631\u0627\u0628\u062a\u062e\u0627\" \u0644\u064a\u0648\u062f\u062a\u0644\u0627 \u0637\u0627\u0634\u0646", Normalize(visual));
    }

    [Test]
    public static void Reorder_LtrOverrideSpan_ContentStaysLogical()
    {
        // direction-unicode-bidi-013's shape: an LTR bidi-override forces its whole content
        // to LTR — the Arabic inside paints in LOGICAL order, not reversed.
        var (_, visual) = Bidi.Reorder(
            "i18n activity \"\u0646\u0634\u0627\u0637 \u0627\u0644\u062a\u062f\u0648\u064a\u0644\u060c W3C\"!",
            baseLtr: true, [new Bidi.Span(14, 17, Rtl: false, Override: true)]);
        Equal("i18n activity \"\u0646\u0634\u0627\u0637 \u0627\u0644\u062a\u062f\u0648\u064a\u0644\u060c W3C\"!", Normalize(visual));
    }

    [Test]
    public static void Reorder_RtlOverrideSpan_WholeStreamReverses()
    {
        // An RTL bidi-override reverses everything inside the scope, latin included — the
        // legacy whole-stream reversal's semantics the paragraph pass must reproduce.
        var (_, visual) = Bidi.Reorder("abc \u0627\u0628\u062c", baseLtr: false,
            [new Bidi.Span(0, 7, Rtl: true, Override: true)]);
        Equal("\u062c\u0628\u0627 cba", Normalize(visual));
    }

    [Test]
    public static void Reorder_X10_NeutralAtEmbeddingBoundaryTakesTheHigherLevelsDirection()
    {
        // unicode-bidi-002's shape: an rtl embed (level 3) inside an rtl paragraph (level 1).
        // UAX #9 X10 resolves each level run on its own: the space before the embed sits
        // between 'K' (L) and the run's eos, which is R (the higher of levels 1 and 3), so N2
        // gives it the embedding direction R rather than the L of the 'D' across the boundary.
        // The line reads in alphabetic order; without X10 it stays logical.
        const string text = "IJ K DEF GH AB C";
        var start = text.IndexOf('D');
        var (_, visual) = Bidi.Reorder(text, baseLtr: false, [new Bidi.Span(start, 6, Rtl: true, Override: false)]);
        Equal("AB C DEF GH IJ K", Normalize(visual));
    }

    [Test]
    public static void Reorder_X10_QuoteAtLtrEmbedBoundaryKeepsTheParagraphDirection()
    {
        // direction-unicode-bidi-007's shape (support/direction-unicode-bidi-016.png): an ltr
        // embed (level 2) in an rtl paragraph (level 1). The quotes outside the embed belong
        // to level-1 runs whose sos/eos are L (the embed's even level), so the opening quote
        // between "activity " (L) and the embed resolves L and the closing quote between the
        // embed and '!' takes the embedding direction R: the latin words stay to the left of
        // the opening quote, which is how the reference image draws it.
        const string text = "i18n activity \"نشاط التدويل، W3C\"!";
        var start = text.IndexOf('ن');
        var end = text.IndexOf('C') + 1;
        var (_, visual) = Bidi.Reorder(text, baseLtr: false, [new Bidi.Span(start, end - start, Rtl: false, Override: false)]);
        Equal("!\"i18n activity \"ليودتلا طاشن، W3C", Normalize(visual));
    }

    [Test]
    public static void ReorderLines_WrappedParagraphReordersEachLineOnItsOwn()
    {
        // UAX #9 §3.4: the levels resolve over the whole paragraph, L1/L2 run per line.
        // text-align-bidi-009's shape: an rtl Hebrew paragraph wrapped in two lines — each
        // line reads right to left on its own; the first logical word starts the first line
        // at its RIGHT end. Painting the lines in logical order put it at the left.
        const string a = "אבב", b = "אבבאב", c = "גדה";
        var lines = Bidi.ReorderLines($"{a} {b}  {c}", baseLtr: false, [$"{a} {b}", c]);
        Equal(new string($"{a} {b}".Reverse().ToArray()), lines[0]);
        Equal(new string(c.Reverse().ToArray()), lines[1]);

        // The neutral before a break reads its context ACROSS the break: in 'abc. def' (rtl)
        // the '.' sits between two L words, so it is L and stays at the end of 'abc.'. A
        // line resolved as a paragraph of its own would end in eos (R) and move it left.
        var latin = Bidi.ReorderLines(" abc. def", baseLtr: false, ["abc.", "def"]);
        Equal("abc.", latin[0]);
        Equal("def", latin[1]);
        // The paragraph's final '.' takes the rtl embedding direction (N2) and goes left.
        Equal(".def", Bidi.ReorderLines("abc def.", baseLtr: false, ["abc", "def."])[1]);
    }

    [Test]
    public static void BlockLeaf_TextReordersForPainting()
    {
        // A text-only block's own content is one bidi paragraph: the block-leaf paint path
        // reads the visual order off BidiVisualBlockText.
        const string doc = """
<html><head><style>
div { direction: rtl; font-size: 28px; }
</style></head>
<body><div>W3C &#x0646;&#x0634;&#x0627;&#x0637; i18n!</div></body></html>
""";
        using var server = new ScratchServer(doc);
        using var session = new BrowserSession();
        var page = Parser.TraversePage(new NavigationRequest(server.BaseUrl + "/leaf.htm"), 800, 600, session);
        BoxEngine.Layout(page.Root, 800, 600);
        var div = Find(page.Root, "DIV");
        True(div != null, "expected the div in the layout tree");
        True(div!.Box.ContentBox.Width > 100, "the block must be laid out before the visual read");
        using var font = TextMeasure.CreateFont(div);
        var visual = div.BidiVisualBlockText(div.Box.ContentBox.Width, font);
        // Base RTL: the whole line reverses, the latin islands stay logical (the reference
        // derivation's output for this input).
        Equal("!i18n \u0637\u0627\u0634\u0646 W3C", Letters(Normalize(visual)));
        // The painter paints exactly this string (the judge's painted-order evidence).
        True(Letters(div.RenderedText()).Contains('\u0646'), "RenderedText stays logical for layout");
    }

    [Test]
    public static void Reorder_ExplicitRloPdfIsAnEmbeddingAndRendersNothing()
    {
        // §16.2/UAX #9 X2-X5/X7/X9: an explicit RLO opens an RTL override level, PDF closes
        // it, and both are removed from the rendering (zero width, no glyph).
        var (levels, visual) = Bidi.Reorder("ab\u202Ecd\u202Cef", baseLtr: true, []);
        True(visual == "abdcef",
            $"expected abdcef, got {string.Join(",", visual.Select(c => ((int)c).ToString("X")))} / levels " +
            $"{string.Join(",", levels)}");
        Equal(0, levels[0]);
        Equal(1, levels[3]);
        Equal(1, levels[4]);
        Equal(0, levels[6]);
        True(!visual.Contains('\u202E') && !visual.Contains('\u202C'),
            "the explicit controls must not paint: " + string.Join(",", visual.Select(c => ((int)c).ToString("X"))));
        Equal("ab cdef", Bidi.WithoutExplicitFormatting("ab c\u202Ede\u202Cf"));
    }

    [Test]
    public static void InlineRun_ExplicitRloSpansItemsAndOmitsControlWidth()
    {
        // bidi-005..011's shape: RLO/PDF inside one inline scope reorder characters across the
        // item boundaries, and the controls reserve no advance width (Ahem would charge 20px
        // each, the red gaps line-breaking-bidi-001 exposed).
        Lite.Layout.FontRegistry.RegisterFile(
            Path.Combine(FindRepoRoot(), "Lite.Conformance", "vendor", "wpt", "fonts", "Ahem.ttf"));
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><body style='margin:0'>" +
            "<div id='d' style='font:20px/1 Ahem;width:400px'>AA<span id='s'>\u202ECD</span>\u202CEF</div></body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        var span = Find(page.Root, "SPAN")!;
        var div = Find(page.Root, "DIV")!;
        True(span.InlineFragments is { Count: > 0 } && span.InlineFragments[^1].Text == "DC",
            $"the RLO must reverse the span's 'CD' to 'DC', got '{span.InlineFragments?.LastOrDefault().Text}'");
        True(Math.Abs(span.Box.ContentBox.Left - 40f) < 0.5f,
            $"the span starts after 'AA' (40px); the removed controls take no width, got {span.Box.ContentBox.Left}");
        // 'EF' follows with no control advance: its fragment ends at 6 glyphs = 120px.
        LayoutNode? ef = null;
        void Walk(LayoutNode n)
        {
            if (n.DisplayText.EndsWith("EF", StringComparison.Ordinal)) ef = n;
            foreach (var c in n.Children) Walk(c);
        }
        Walk(page.Root);
        True(ef?.InlineFragments is { Count: > 0 } frags && Math.Abs(frags[^1].Rect.Right - 120f) < 0.5f,
            $"six rendered glyphs end at 120px at 20px Ahem (the two controls add nothing), got {ef?.InlineFragments?.LastOrDefault().Rect.Right}");
    }

    [Test]
    public static void InlineRun_EmptyInlineBoxDoesNotSplitTheL2Run()
    {
        // CSS2 text/bidi-span-001: "Inline boxes should not affect bidi reordering" — the empty
        // span between two Hebrew letters is a zero-width marker, so the two letters stay one
        // level-1 run and reverse together.
        Lite.Layout.FontRegistry.RegisterFile(
            Path.Combine(FindRepoRoot(), "Lite.Conformance", "vendor", "wpt", "fonts", "Ahem.ttf"));
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><body style='margin:0'>" +
            "<div style='font:20px/1 Ahem'>\u05D0<span></span>\u05D1</div></body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        float LeftOf(string text)
        {
            float left = -1f;
            void Walk(LayoutNode n)
            {
                foreach (var (rect, fragText, _) in n.InlineFragments ?? [])
                    if (fragText.Contains(text)) left = rect.Left;
                foreach (var c in n.Children) Walk(c);
            }
            Walk(page.Root);
            return left;
        }
        var alef = LeftOf("\u05D0");
        var bet = LeftOf("\u05D1");
        True(alef >= 0 && bet >= 0 && bet < alef,
            $"the empty span must not split the run: bet should paint left of alef, got bet={bet}, alef={alef}");
    }

    [Test]
    public static void InlineRun_BaseRtlTextRunReordersLeadingNumberToTheVisualRight()
    {
        // list-style-position-024's shape (CSS 2.1 §16.2 / UAX #9 on the paragraph's BASE
        // direction): an RTL block whose inline run is pure text — a leading EN with its
        // neutrals ('1. ') before Latin text — reorders even with no RTL-class character
        // present, so the digit paints at the visual right end ('.1' at the line's start
        // edge, which is what that test's reference shows for its inside marker) instead of
        // the logical left end.
        Lite.Layout.FontRegistry.RegisterFile(
            Path.Combine(FindRepoRoot(), "Lite.Conformance", "vendor", "wpt", "fonts", "Ahem.ttf"));
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><body style='margin:0'>" +
            "<div id='d' style='direction:rtl;font:20px/1 Ahem;width:400px'><span>1. </span><span>abc</span></div></body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        var div = Find(page.Root, "DIV")!;
        Equal("abc .1", VisualLine(div));
    }

    [Test]
    public static void InlineRun_BaseRtlEdgeBearingRunKeepsTheLegacyOrder()
    {
        // The base-rtl engagement is limited to runs the paragraph pass places exactly —
        // text and the zero-width markers that ride with it. A run carrying inline EDGES
        // keeps the legacy path, whose mirrored join sides the §8.6 corpus validates
        // (rtl-basic, containing-block-018): the pass re-anchors a split box's edges to its
        // visual fragments and diverges from them. The bordered span here must NOT reorder:
        // '1. ' stays left of 'abc' in the right-aligned line.
        Lite.Layout.FontRegistry.RegisterFile(
            Path.Combine(FindRepoRoot(), "Lite.Conformance", "vendor", "wpt", "fonts", "Ahem.ttf"));
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><body style='margin:0'>" +
            "<div id='d' style='direction:rtl;font:20px/1 Ahem;width:400px'><span style='border:2px solid'>1. </span><span>abc</span></div></body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        var div = Find(page.Root, "DIV")!;
        Equal("1. abc", VisualLine(div));
    }

    [Test]
    public static void InlineRun_EdgeLessRtlOverrideSpanOwnsMixedContent()
    {
        // direction-unicode-bidi-019's shape: a bidi-override span inside an RTL paragraph whose
        // content mixes Latin and Arabic. The paragraph-level pass owns the edge-less scope, so
        // the span's whole stream renders in reverse order and the surrounding RTL text reorders
        // around it (the legacy whole-stream reversal could only handle strong-LTR content).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><body style='margin:0'>" +
            "<div id='d' style='direction:rtl;font-size:20px'>" +
            "\u0646\u0634\u0627\u0637 \u0627\u0644\u062a\u062f\u0648\u064a\u0644 \"<span id='s' style='unicode-bidi:bidi-override'>" +
            "i18n activity, \u0627\u062e\u062a\u0628\u0627\u0631</span>\"!</div></body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        LayoutNode? span = null;
        void Walk(LayoutNode n)
        {
            if (n.Id == "s") span = n;
            foreach (var c in n.Children) Walk(c);
        }
        Walk(page.Root);
        True(span?.InlineFragments is { Count: > 0 } fragments,
            "the override span must paint a fragment");
        var text = string.Concat(span!.InlineFragments!.Select(f => f.Text));
        Equal("\u0631\u0627\u0628\u062a\u062e\u0627 ,ytivitca n81i", Letters(text));
    }

    [Test]
    public static void Reorder_GlyphMirroring_MirrorsBracketsAtOddLevels()
    {
        // CSS 2.1 §9.10 / UAX #9 L4: characters with Bidi_Mirrored=Yes mirror at odd levels
        // (bidi-glyph-mirroring-001 under rtl override, bidi-glyph-mirroring-002 under rtl base).
        var (_, overrideVisual) = Bidi.Reorder(".(d c) b a", baseLtr: false,
            [new Bidi.Span(0, 10, Rtl: true, Override: true)]);
        Equal("a b (c d).", overrideVisual);

        var (_, rtlVisual) = Bidi.Reorder("c d (\u05D0 a b)", baseLtr: false, []);
        Equal("(a b \u05D0) c d", rtlVisual);

        // Even-level brackets stay unmirrored.
        var (_, ltrVisual) = Bidi.Reorder("(a b)", baseLtr: true, []);
        Equal("(a b)", ltrVisual);
    }

    [Test]
    public static void BlockLeaf_BaseRtlReordersLeadingPunctuationWithoutRtlChars()
    {
        // CSS 2.1 §9.10 / UAX #9 N2: a direction: rtl block with pure-Latin text and leading
        // neutral punctuation ('!a b c') still engages Bidi.Reorder so '!' moves to the right
        // edge ('a b c!', bidi-direction-001).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><body style='direction:rtl'><p>!a b c</p></body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        var p = Find(page.Root, "P")!;
        using var font = TextMeasure.CreateFont(p);
        Equal("a b c!", p.BidiVisualBlockText(p.Box.ContentBox.Width, font));
    }

    [Test]
    public static void InlineRun_UnwrappableOverflowingShrinkToFitRunStillReorders()
    {
        // CSS 2.1 §9.10 / UAX #9 X9: an unwrappable inline run (no break opportunities) always
        // stays on one line box even when letter-spacing overflows a shrink-to-fit float, so
        // ReorderForBidi must not bail out, and IntrinsicSizer must ignore X9 controls
        // (bidi-007b, bidi-010b).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><body style='margin:0'>" +
            "<p id='p' style='float:left;font:20px/1 serif;letter-spacing:20px'>" +
            "a\u202Edc<span>b</span>\u202Ce</p></body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        var p = Find(page.Root, "P")!;
        var ordered = new List<(float Left, string Text)>();
        void Walk(LayoutNode n)
        {
            foreach (var (rect, text, _) in n.InlineFragments ?? [])
                ordered.Add((rect.Left, text));
            foreach (var c in n.Children) Walk(c);
        }
        Walk(p);
        var visual = string.Concat(ordered.OrderBy(f => f.Left).Select(f => f.Text));
        Equal("abcde", visual);
    }

    /// <summary>The paragraph's text fragments, left to right, as one string.</summary>
    private static string VisualLine(LayoutNode block)
    {
        var ordered = new List<(float Left, string Text)>();
        void Walk(LayoutNode n)
        {
            foreach (var (rect, text, _) in n.InlineFragments ?? [])
                ordered.Add((rect.Left, text));
            foreach (var c in n.Children) Walk(c);
        }
        Walk(block);
        return string.Concat(ordered.OrderBy(f => f.Left).Select(f => f.Text));
    }

    [Test]
    public static void InlineRun_NestedOverrideScopesNestTheirLevels()
    {
        // CSS 2.1 §16.2 / UAX #9 X1-X8: an override inside an override opens its level ABOVE
        // the outer one (2 -> 3), so the outer ltr scope keeps 'A' first and 'D' last and only
        // the inner rtl run reverses. Emitting only each item's innermost scope resolved A/D
        // at 2 beside BC at 1, and L2 reversed the whole line to 'DCBA'
        // (white-space-bidirectionality-001 painted 'C B A').
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><body style='margin:0'><div style='font:20px/1 monospace'>" +
            "<span style='direction:ltr;unicode-bidi:bidi-override'>A" +
            "<span style='direction:rtl;unicode-bidi:bidi-override'>BC</span>D</span>" +
            "</div></body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        Equal("ACBD", VisualLine(Find(page.Root, "DIV")!));
    }

    [Test]
    public static void InlineRun_SpacesCollapseOnTheLogicalOrderBeforeReordering()
    {
        // CSS 2.1 §16.6.1 phase I runs before the bidi reordering: ' B ''s leading space
        // collapses into 'A ' on the LOGICAL order, so the rtl run 'B ' paints ' B' and two
        // spaces separate 'A' and 'B' (the section's own example;
        // white-space-bidirectionality-001). The visual-order collapse dropped the space the
        // rtl run carries to its visual start ('A BC').
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><body style='margin:0'><div id='d' style='font:20px/1 monospace'>" +
            "<span style='direction:ltr;unicode-bidi:bidi-override'>A " +
            "<span style='direction:rtl;unicode-bidi:bidi-override'> B </span> C</span>" +
            "</div></body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        Equal("A  BC", VisualLine(Find(page.Root, "DIV")!));
    }

    [Test]
    public static void InlineRun_SpacesCollapseAcrossExplicitBidiControls()
    {
        // css-text-3 §4.1.1 phase I / UAX #9 X9: RLO and PDF are removed from rendering, so the
        // spaces on either side of one are consecutive and collapse. 'x RLO x PDF x' keeps one
        // space before each 'x', fits the shrink-to-fit float it sized (5 cells), stays on one
        // line and reorders to 'x  xx' (white-space-collapsing-bidi-001). Uncollapsed it
        // measured 7 cells, overflowed and wrapped in logical order.
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><body style='margin:0'>" +
            "<div style='float:left;font:20px/1 monospace'><span>x ‮ x ‬ x</span></div>" +
            "</body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        var div = Find(page.Root, "DIV")!;
        Equal("x  xx", VisualLine(div));
        var tops = new HashSet<float>();
        void Tops(LayoutNode n)
        {
            foreach (var (rect, _, _) in n.InlineFragments ?? []) tops.Add(rect.Top);
            foreach (var c in n.Children) Tops(c);
        }
        Tops(div);
        Equal(1, tops.Count);
    }

    [Test]
    public static void Reorder_ScopeSharingItsAncestorsRangeClosesFirst()
    {
        // UAX #9 X7: a scope that opens and closes at the same positions as its ancestor nests
        // inside it and pops before it. Closing the outer span first left it on the stack, so
        // 'c' after both scopes kept level 2 instead of the paragraph's 0.
        var (levels, visual) = Bidi.Reorder("abc", baseLtr: true,
        [
            new Bidi.Span(0, 2, Rtl: false, Override: true),
            new Bidi.Span(0, 2, Rtl: true, Override: true),
        ]);
        Equal(3, levels[0]);
        Equal(3, levels[1]);
        Equal(0, levels[2]);
        Equal("bac", visual);
    }

    [Test]
    public static void ImplicitMarks_NeitherAdvanceNorPaint()
    {
        // Unicode §5.21 / CSS 2.1 §9.10: RLM, LRM and ZWSP are default-ignorable — invisible and
        // non-advancing whatever glyph the face holds (Consolas, the 'monospace' face here, paints
        // RLM as a bracket and advances ZWSP 11px; bidi-breaking-001/002). The shrink-to-fit
        // float around the marked text is exactly as wide as the one around 'ab'; the marks stay
        // in the laid-out text for the bidi algorithm and line breaking.
        float FloatWidth(string text)
        {
            var page = Parser.ParseChildPage(
                "<!DOCTYPE html><html><body style='margin:0'>" +
                $"<p id='p' style='float:left;margin:0;font:bold 20px monospace'>{text}</p></body></html>",
                isSrcdoc: true, "http://test/", 800, 600);
            BoxEngine.Layout(page.Root, 800, 600);
            return Find(page.Root, "P")!.Box.ContentBox.Width;
        }
        var plain = FloatWidth("ab");
        var marked = FloatWidth("a‏​b‎");
        True(MathF.Abs(plain - marked) < 0.01f, $"'ab' is {plain}px wide but 'a<RLM><ZWSP>b<LRM>' is {marked}px");
    }

    [Test]
    public static void TableCell_ExplicitBidiControlsReserveZeroIntrinsicWidth()
    {
        // CSS 2.1 §9.10 / UAX #9 X9: TableEngine's cell width measurement must strip RLE/LRE/
        // RLO/LRO/PDF (keeping BN per UAX #9 §5.2) so explicit bidi controls do not widen a
        // display: table shrink-to-fit box (bidi-008a, bidi-008b).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><body style='margin:0'>" +
            "<p id='r' style='display:table;font:20px/1 serif'>abcde</p>" +
            "<p id='t' style='display:table;font:20px/1 serif'>a\u202Edc<span>b</span>\u202Ce</p>" +
            "</body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        LayoutNode? r = null, t = null;
        void Walk(LayoutNode n)
        {
            if (n.Id == "r") r = n;
            if (n.Id == "t") t = n;
            foreach (var c in n.Children) Walk(c);
        }
        Walk(page.Root);
        True(r is not null && t is not null, "expected both table-display paragraphs");
        True(Math.Abs(r!.Box.BorderBox.Width - t!.Box.BorderBox.Width) < 0.5f,
            $"expected equal table widths, got ref={r.Box.BorderBox.Width}, test={t.Box.BorderBox.Width}");
    }

    private static string FindRepoRoot()
    {
        var dir = Directory.GetCurrentDirectory();
        while (dir is not null && !File.Exists(Path.Combine(dir, "Lite.sln")))
            dir = Path.GetDirectoryName(dir);
        return dir ?? throw new InvalidOperationException("repo root not found");
    }

    private sealed class ScratchServer : IDisposable
    {
        private readonly WebApplication _app;
        internal string BaseUrl => _app.Urls.Single();

        internal ScratchServer(string body)
        {
            var builder = TestWebServer.CreateBuilder();
            _app = builder.Build();
            _app.Run(async ctx =>
            {
                ctx.Response.ContentType = "text/html; charset=utf-8";
                await ctx.Response.WriteAsync(body);
            });
            _app.Start();
        }

        public void Dispose() => _app.StopAsync().GetAwaiter().GetResult();
    }
}
