using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>CSS 2.1 §4.3.2 'ex' and §15.7 zero font sizes.</summary>
public static class FontUnitTests
{
    [Test]
    public static void Ex_IsTheFontsXHeightNotHalfAnEm()
    {
        // font-size-083: 'font-size: 6ex' refers to the PARENT's font; a width in ex to the
        // element's own. The 0.5em approximation made Ahem's 6ex 60px instead of 96.
        var page = Parse("<div id=\"p\" style=\"font-size: 20px\"><div id=\"c\" style=\"font-size: 6ex; width: 2ex\">x</div></div>");
        var parent = Find(page, "p")!;
        var child = Find(page, "c")!;
        var ratio = TextMeasure.XHeightRatio(parent);
        True(Math.Abs(ratio - 0.5f) > 0.001f, $"the test font's x-height must differ from 0.5em to discriminate ({ratio})");
        True(Math.Abs(child.GetFontSize() - 6 * 20 * ratio) < 0.01f, $"font-size {child.GetFontSize()} vs {6 * 20 * ratio}");
        BoxEngine.Layout(page, 800, 600);
        var expectedWidth = 2 * child.GetFontSize() * TextMeasure.XHeightRatio(child);
        True(Math.Abs(child.Box.ContentBox.Width - expectedWidth) < 0.01f, $"width {child.Box.ContentBox.Width} vs {expectedWidth}");
    }

    [Test]
    public static void ZeroFontSize_MeasuresAndPaintsNothing()
    {
        // font-size-002: text at 'font-size: 0px' must not paint or take space (the 1px floor
        // in CreateFont painted it).
        var page = Parse("<div id=\"z\" style=\"font-size: 0px; line-height: normal\">Filler Text</div>");
        var node = Find(page, "z")!;
        using var font = TextMeasure.CreateFont(node);
        True(font.MeasureText("Filler Text") == 0f, $"width {font.MeasureText("Filler Text")}");
    }

    [Test]
    public static void FontWeight_BolderAndLighterStepFromTheParentsComputedWeight()
    {
        // §15.6 / CSS Fonts table (font-weight-bolder-001, -lighter-001).
        Equal(400, TextMeasure.ResolveFontWeight("bolder", 100));
        Equal(700, TextMeasure.ResolveFontWeight("bolder", 400));
        Equal(900, TextMeasure.ResolveFontWeight("bolder", 600));
        Equal(100, TextMeasure.ResolveFontWeight("lighter", 500));
        Equal(400, TextMeasure.ResolveFontWeight("lighter", 700));
        Equal(700, TextMeasure.ResolveFontWeight("lighter", 900));
        Equal(300, TextMeasure.ResolveFontWeight(null, 300));
        Equal(300, TextMeasure.ResolveFontWeight("inherit", 300));
        True(!TextMeasure.IsValidFontWeight("9000"), "9000 is out of range (font-matching-rule-009)");
    }

    [Test]
    public static void FontWeight_ComputesOnceAndDescendantsInheritTheNumber()
    {
        // AngleSharp hands descendants the specified 'bolder'; re-reading it stepped again at
        // every level. The Parser's computed weight resolves it once, against the parent.
        var page = Parse("<div style=\"font-weight: 100\"><span id=\"s\" style=\"font-weight: bolder\"><em id=\"e\">x</em></span></div>" +
                         "<table><tr><th id=\"th\">a</th><th id=\"thn\" style=\"font-weight: normal\">b</th></tr></table>" +
                         "<div style=\"font-weight: bold\"><div id=\"f\" style=\"font: 20px serif\">c</div><p id=\"p6\" style=\"font-weight: 600\">d</p></div>");
        Equal(400, TextMeasure.ComputedFontWeight(Find(page, "s")!));
        Equal(400, TextMeasure.ComputedFontWeight(Find(page, "e")!));
        Equal(700, TextMeasure.ComputedFontWeight(Find(page, "th")!));
        Equal(400, TextMeasure.ComputedFontWeight(Find(page, "thn")!));
        // §15.8: the 'font' shorthand resets the weight it omits to 'normal'.
        Equal(400, TextMeasure.ComputedFontWeight(Find(page, "f")!));
        True(Find(page, "p6")!.GetFontBold(), "600 renders bold (font-weight-010)");
    }

    [Test]
    public static void FontRegistry_MatchesWeightsByTheCssFontsOrderAndSynthesizesBold()
    {
        // CSS Fonts 3 §5.2: 400 tries 500 before lighter weights; 700 takes the heavier faces
        // first, then the lighter ones descending. A face lighter than 600 asked for bold is
        // emboldened (font-weight-002's bold Ahem box, the "b" cells of font-weight-bolder-001).
        using var stream = SKTypeface.Default.OpenStream();
        var bytes = new byte[stream.Length];
        stream.Read(bytes, bytes.Length);
        const string family = "Lite Unit Weights";
        FontRegistry.Register(family, 100, false, bytes);
        FontRegistry.Register(family, 500, false, bytes);
        FontRegistry.Register(family, 800, false, bytes);
        var w100 = FontRegistry.Resolve(family, 100, false)!;
        var w500 = FontRegistry.Resolve(family, 500, false)!;
        var w800 = FontRegistry.Resolve(family, 800, false)!;
        True(ReferenceEquals(FontRegistry.Resolve(family, 400, false), w500), "400 → 500");
        True(ReferenceEquals(FontRegistry.Resolve(family, 300, false), w100), "300 → 100");
        True(ReferenceEquals(FontRegistry.Resolve(family, 600, false), w800), "600 → 800");
        True(ReferenceEquals(FontRegistry.Resolve(family, 900, false), w800), "900 → 800");
        True(ReferenceEquals(FontRegistry.Resolve(family, 700, true), w800), "no italic face: the upright one");
        True(TextMeasure.NeedsSyntheticBold(700, w500), "a 400-class face asked for 700 is emboldened");
        True(!TextMeasure.NeedsSyntheticBold(500, w500), "500 is not bold");
        FontRegistry.Clear();
        True(FontRegistry.Resolve(family, 400, false) is null, "@font-face faces do not survive Clear()");
    }

    [Test]
    public static void FontFamilyList_FallsBackToLaterFamilyForMissingGlyphsAndIgnoresBidiControls()
    {
        // CSS 2.1 §15.2 / §15.3: missing glyphs fall back through the element's font-family list
        // before trying system symbol fallbacks (font-family-013, fonts-013); default-ignorable
        // bidi control characters must not trigger fallback (fonts-011).
        // Both faces come from the vendored WPT fonts so the fallback chain is the same on every
        // runner OS: 'Times New Roman' is absent from the Linux images, which left the list with
        // one resolvable family even though the engine's fallback was correct.
        var fonts = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Lite.Conformance", "vendor", "wpt", "fonts");
        var ahemPath = Path.Combine(fonts, "Ahem.ttf");
        var latoPath = Path.Combine(fonts, "Lato-Medium.ttf");
        if (File.Exists(ahemPath)) FontRegistry.RegisterFile(ahemPath);
        // Take the family name from the file's name table: it is the name RegisterFile keys the
        // face under on every platform (no guess about "Lato" vs "Lato Medium").
        string? latoFamily = null;
        if (File.Exists(latoPath))
        {
            FontRegistry.RegisterFile(latoPath);
            using var lato = SKTypeface.FromFile(latoPath);
            latoFamily = lato?.FamilyName;
        }

        var page = Parse(
            $"<span id=\"fb\" style=\"font-family: Ahem, '{latoFamily}'\">&#x0162;&#x0119;&#x015F;&#x0163;</span>" +
            "<span id=\"bidi\" style=\"font-family: Ahem\">X&#x202E;X&#x202C;</span>");
        var fbEl = Find(page, "fb")!;
        var fbNode = fbEl.Children.Count > 0 ? fbEl.Children[0] : fbEl;
        var families = fbNode.GetFontFamilies();
        True(families.Length >= 2, $"expected fallback chain, got [{string.Join(", ", families)}]");
        if (FontRegistry.HasFamily("Ahem"))
        {
            // §15.3 matches per character: the run keeps its primary face and every character
            // Ahem lacks takes the first listed family that has it (font-family-013's
            // Ţęşţ all renders in the later family, glyph for glyph).
            using var fbFont = TextMeasure.CreateFont(fbNode);
            True(fbFont.Typeface.FamilyName.Equals("Ahem", StringComparison.OrdinalIgnoreCase),
                $"the run's face stays the primary family, got {fbFont.Typeface.FamilyName}");
            foreach (var ch in "\u0162\u0119\u015F\u0163")
            {
                var face = TextMeasure.FaceForChar(ch, fbFont, fbNode);
                True(face.FamilyName.Equals(families[1], StringComparison.OrdinalIgnoreCase),
                    $"U+{((int)ch):X4} takes the later family {families[1]}, got {face.FamilyName}");
            }

            var bidiEl = Find(page, "bidi")!;
            var bidiNode = bidiEl.Children.Count > 0 ? bidiEl.Children[0] : bidiEl;
            using var bidiFont = TextMeasure.CreateFont(bidiNode);
            True(bidiFont.Typeface.FamilyName.Equals("Ahem", StringComparison.OrdinalIgnoreCase),
                $"bidi control chars must not trigger fallback from Ahem, got {bidiFont.Typeface.FamilyName}");
        }
    }

    [Test]
    public static void EmptyListItem_IsOneLineOfItsOwnFontTall()
    {
        // An empty list item holds its line for the generated marker with a lone U+FEFF (§12.5.1,
        // §9.4.2). The fallback face that maps U+FEFF gave that line its own, taller metrics
        // (content-140); the character neither advances nor paints, whatever face it is in.
        foreach (var family in new[] { "serif", "Arial", "Ahem" })
        {
            var page = Parse($"<div style=\"font: 25px {family}\"><div id=\"li\" style=\"display: list-item; list-style: square\"></div><div id=\"x\">x</div></div>");
            var (empty, line) = (Find(page, "li")!, Find(page, "x")!);
            BoxEngine.Layout(page, 800, 600);
            True(line.Box.BorderBox.Height == empty.Box.BorderBox.Height,
                $"{family}: the empty item is {empty.Box.BorderBox.Height}px tall, a line {line.Box.BorderBox.Height}px");
            var slot = FindText(empty, "\uFEFF");
            True(slot is not null, "the empty list item should carry its zero-width line slot");
            using var font = TextMeasure.CreateFont(slot!);
            Equal("", TextMeasure.WithoutInvisibleMarks("\uFEFF"));
            True(TextMeasure.MeasureRun("\uFEFF", font, slot!) == 0f, "the slot takes no room");
        }
    }

    private static LayoutNode? FindText(LayoutNode node, string text)
    {
        if (node.DisplayText == text) return node;
        foreach (var child in node.Children)
            if (FindText(child, text) is { } hit) return hit;
        return null;
    }

    [Test]
    public static void FontSize_LargerAndSmallerStepThroughAbsoluteSizeTable()
    {
        // CSS 2.1 §15.7: 'larger' from 'medium' equals 'large' (font-size-rule-002), and six
        // steps from xx-small reach xx-large symmetrically with six 'smaller' steps (font-size-121).
        var page = Parse(
            "<div style=\"font-size: medium\"><span id=\"l1\" style=\"font-size: large\">X</span><span id=\"l2\" style=\"font-size: larger\">X</span></div>" +
            "<div style=\"font-size: xx-small\"><span style=\"font-size: larger\"><span style=\"font-size: larger\"><span style=\"font-size: larger\"><span style=\"font-size: larger\"><span style=\"font-size: larger\"><span id=\"top\" style=\"font-size: larger\">X</span></span></span></span></span></span></div>" +
            "<div style=\"font-size: xx-large\"><span style=\"font-size: smaller\"><span style=\"font-size: smaller\"><span style=\"font-size: smaller\"><span style=\"font-size: smaller\"><span style=\"font-size: smaller\"><span id=\"bot\" style=\"font-size: smaller\">X</span></span></span></span></span></span></div>");
        var l1 = Find(page, "l1")!.GetFontSize();
        var l2 = Find(page, "l2")!.GetFontSize();
        True(MathF.Abs(l1 - l2) < 0.01f, $"large={l1}, larger={l2}");
        True(MathF.Abs(Find(page, "top")!.GetFontSize() - 32f) < 0.01f, $"top={Find(page, "top")!.GetFontSize()}");
        True(MathF.Abs(Find(page, "bot")!.GetFontSize() - 9f) < 0.01f, $"bot={Find(page, "bot")!.GetFontSize()}");

        // Outside the table the ratio applies: 'smaller' from 320px is 320/1.2, not xx-large
        // (font-size-119), and 'larger' past xx-large keeps growing.
        var outside = Parse(
            "<div style=\"font-size: 320px\"><span id=\"s\" style=\"font-size: smaller\">X</span></div>" +
            "<div style=\"font-size: 40px\"><span id=\"g\" style=\"font-size: larger\">X</span></div>");
        True(MathF.Abs(Find(outside, "s")!.GetFontSize() - 320f / 1.2f) < 0.05f, $"smaller={Find(outside, "s")!.GetFontSize()}");
        True(MathF.Abs(Find(outside, "g")!.GetFontSize() - 48f) < 0.05f, $"larger={Find(outside, "g")!.GetFontSize()}");
    }

    [Test]
    public static void FontShorthand_IgnoresMixedInheritAndNegativeLineHeight()
    {
        // CSS 2.1 §15.8 / §6.2.1 / §10.8.1: 'inherit' mixed with other values (font-045) and
        // negative '/<line-height>' (font-146) invalidate the entire 'font' shorthand.
        var page = Parse(
            "<div style=\"font: 160px/1 Ahem\"><span id=\"inh\" style=\"font: 40px inherit\">XXXX</span></div>" +
            "<div id=\"neg\" style=\"font: 4em/-2em serif\">text</div>");
        True(MathF.Abs(Find(page, "inh")!.GetFontSize() - 160f) < 0.01f, $"expected inherited 160px, got {Find(page, "inh")!.GetFontSize()}");
        True(MathF.Abs(Find(page, "neg")!.GetFontSize() - 16f) < 0.01f, $"expected default 16px, got {Find(page, "neg")!.GetFontSize()}");
        // The shorthand is invalid, so its 'serif' must not apply — the family stays the UA
        // default. (The default IS the platform serif since the §15.3 retune, so the
        // discriminating check is the font-size above: an applied shorthand would set 4em.)
        True(Find(page, "neg")!.GetFontFamily().Equals(PlatformFonts.Serif, StringComparison.OrdinalIgnoreCase),
            $"invalid font shorthand must leave the UA default family, got {Find(page, "neg")!.GetFontFamily()}");
    }

    [Test]
    public static void FontShorthand_NumericWeightIsNotTheSize()
    {
        // CSS 2.1 §15.8: in 'font: 900 5em/0 serif' the bare number is the <font-weight>; the
        // size is the 5em (a non-zero font-size length needs a unit, §4.3.2). Reading '900' as
        // the size left the text at the inherited size (font-family-015, c527-font-008).
        var page = Parse(
            "<div style=\"font-size: 12px\">" +
            "<p id=\"a\" style=\"font: 900 5em/0 serif\">X</p>" +
            "<p id=\"b\" style=\"font: oblique normal 700 18px/200% sans-serif\">X</p>" +
            "<p id=\"c\" style=\"font: 0/0 serif\">X</p></div>");
        True(MathF.Abs(Find(page, "a")!.GetFontSize() - 60f) < 0.01f, $"expected 5em = 60px, got {Find(page, "a")!.GetFontSize()}");
        True(MathF.Abs(Find(page, "b")!.GetFontSize() - 18f) < 0.01f, $"expected 18px, got {Find(page, "b")!.GetFontSize()}");
        True(Find(page, "c")!.GetFontSize() < 0.01f, $"expected 0, got {Find(page, "c")!.GetFontSize()}");
        True(TextMeasure.ComputedFontWeight(Find(page, "a")!) == 900, $"weight {TextMeasure.ComputedFontWeight(Find(page, "a")!)}");
    }

    [Test]
    public static void BidiParagraph_BreakBetweenRtlRuns_StartsANewLine()
    {
        // CSS 2.1 §16.2 / UAX #9 L2: the paragraph reorder moves fragments at their logical
        // positions — a <br> between two RTL runs stays between them, so each run opens its own
        // line at the same left edge. Appending the non-text fragments after the text ones let
        // the L2 pass carry both breaks past the runs, and 'ע<br>ע' painted side by side on one
        // line (font-family-015's two overlapping zero-height lines).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head></head><body style=\"margin:0\">" +
            "<p style=\"font-size:40px;line-height:50px\">" +
            "<span id=\"a\">&#x05e2;</span><br/><span id=\"b\">&#x05e2;</span></p>" +
            "</body></html>", isSrcdoc: true, "http://test/", 800, 600).Root;
        BoxEngine.Layout(page, 800, 600);
        var a = Find(page, "a")!;
        var b = Find(page, "b")!;
        True(MathF.Abs(a.Box.ContentBox.Left - b.Box.ContentBox.Left) < 0.5f,
            $"both runs start at the line's left edge, got {a.Box.ContentBox.Left} vs {b.Box.ContentBox.Left}");
        True(b.Box.ContentBox.Top > a.Box.ContentBox.Top + 1f,
            $"second run must sit on its own line below the first, got tops {a.Box.ContentBox.Top} and {b.Box.ContentBox.Top}");
    }

    [Test]
    public static void LineHeightZero_LinesShareOneBaseline()
    {
        // CSS 2.1 §10.8.1: leading = line-height − (ascent + descent), split half above and half
        // below the font box; with 'line-height: 0' every inline box's line-height box collapses
        // to one point above the baseline, consecutive line boxes are 0 tall and their baselines
        // coincide (font-family-015's two lines must paint on top of each other). A 0 floor on
        // the below-baseline reach made each line half an ascent tall instead.
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head></head><body style=\"margin:0\">" +
            "<p id=\"p\" style=\"font-size:40px;line-height:0\">" +
            "<span id=\"a\">X</span><br/><span id=\"b\">X</span></p>" +
            "</body></html>", isSrcdoc: true, "http://test/", 800, 600).Root;
        BoxEngine.Layout(page, 800, 600);
        var a = Find(page, "a")!;
        var b = Find(page, "b")!;
        True(MathF.Abs(a.Box.ContentBox.Top - b.Box.ContentBox.Top) < 0.5f,
            $"zero-height lines share one baseline, got tops {a.Box.ContentBox.Top} and {b.Box.ContentBox.Top}");
        var p = Find(page, "p")!;
        True(p.Box.ContentBox.Height < 0.5f, $"the paragraph collapses to 0 height, got {p.Box.ContentBox.Height}");
    }

    [Test]
    public static void TrailingWhitespaceRun_DoesNotSizeTheLineBox()
    {
        // CSS 2.1 16.6.1: a space at the end of a line is removed - the box it would have made
        // is gone from the line box, so its font's line-height box must not size the line either.
        // A trailing run in the block's own font raised the line's above-reach and dropped that
        // line's baseline a pixel against the others (font-family-015's two zero-height lines
        // must share one baseline).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head></head><body style=\"margin:0\">" +
            "<p style=\"font-size:40px;line-height:0\">" +
            "<span id=\"a\" style=\"font-size:40px\">X</span>" +
            "<span style=\"font: 80px/0 serif\"> </span><br/>" +
            "<span id=\"b\" style=\"font-size:40px\">X</span></p>" +
            "</body></html>", isSrcdoc: true, "http://test/", 800, 600).Root;
        BoxEngine.Layout(page, 800, 600);
        var a = Find(page, "a")!;
        var b = Find(page, "b")!;
        True(MathF.Abs(a.Box.ContentBox.Top - b.Box.ContentBox.Top) < 0.5f,
            $"both lines' baselines coincide (the 80px trailing space is removed), got tops {a.Box.ContentBox.Top} and {b.Box.ContentBox.Top}");
    }

    [Test]
    public static void FontFamilyList_UnquotedReservedKeywordIsNotAFamilyName()
    {
        // CSS Fonts 4 §2.1.1: an unquoted identifier that could be misinterpreted as a keyword
        // (the CSS-wide keywords) must not match <font-family-name> — 'default' unquoted falls
        // back to the UA default font while the quoted "default" names the provisioned face
        // (font-family-rule-011).
        var fontPath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..",
            "Lite.Conformance", "vendor", "wpt", "fonts", "ahem-extra", "AHEM_default.TTF");
        if (File.Exists(fontPath)) FontRegistry.RegisterFile(fontPath);
        using var face = SKTypeface.FromFile(fontPath);
        var provisioned = face?.FamilyName ?? "default";
        True(FontRegistry.HasFamily(provisioned), "the suite's 'default' face must be registered to discriminate");
        True(!provisioned.Equals(PlatformFonts.Serif, StringComparison.OrdinalIgnoreCase),
            "the provisioned face must differ from the UA default to discriminate");
        // Quoted: the installed family answers.
        var quoted = Parse("<div id=\"q\" style=\"font-family: &quot;default&quot;\">x</div>");
        True(Find(quoted, "q")!.GetFontFamilies().Contains(provisioned, StringComparer.OrdinalIgnoreCase),
            "the quoted \"default\" must match the installed family");
        // Unquoted: the reserved keyword — the whole declaration falls back to the UA default.
        var unquoted = Parse("<div id=\"u\" style=\"font-family: default\">x</div>");
        var families = Find(unquoted, "u")!.GetFontFamilies();
        True(!families.Contains(provisioned, StringComparer.OrdinalIgnoreCase),
            "the unquoted 'default' must not match the installed family");
        True(families.SequenceEqual([PlatformFonts.Serif], StringComparer.OrdinalIgnoreCase),
            $"the unquoted 'default' falls back to the UA default, got [{string.Join(", ", families)}]");
        // In a list the reserved item is skipped, it does not terminate matching.
        var listed = Parse("<div id=\"l\" style=\"font-family: default, sans-serif\">x</div>");
        var listFamilies = Find(listed, "l")!.GetFontFamilies();
        True(!listFamilies.Contains(provisioned, StringComparer.OrdinalIgnoreCase),
            "the reserved keyword must be skipped, not matched, inside a family list");
    }

    [Test]
    public static void FaceForChar_FallsBackToASystemFaceForCjk()
    {
        // CSS 2.1 §15.3 / CSS Fonts 3 §5.2 step 8: a character no listed family and no symbol
        // fallback covers takes a system face that has it. U+611B painted as Arial's .notdef
        // box in both runs of character-representation-001.
        var system = SKFontManager.Default.MatchCharacter('愛');
        if (system is null)
        {
            True(true, "no installed face covers U+611B");
            return;
        }
        var page = Parse("<div id=\"d\" style=\"font: 20px Arial, sans-serif\">愛</div>");
        var d = Find(page, "d")!;
        using var font = TextMeasure.CreateFont(d);
        var face = TextMeasure.FaceForChar('愛', font, d);
        True(face.GetGlyphs("愛")[0] != 0, $"U+611B takes a face with its glyph, got {face.FamilyName}");
        True(ReferenceEquals(TextMeasure.FaceForChar('a', font, d), font.Typeface) ||
             TextMeasure.FaceForChar('a', font, d).FamilyName == font.Typeface.FamilyName,
            "a covered character keeps the primary face");
    }

    [Test]
    public static void Woff_UnwrapsToTheSfntItCarries()
    {
        // WOFF 1.0 §3–§5: the header, the 20-byte table directory and zlib-compressed tables
        // rebuild into the sfnt. An @font-face 'woff' source never loaded before (the platform
        // rasterizer reads only sfnt data), so line-height-203's two web fonts fell back alike.
        using var stream = SKTypeface.Default.OpenStream();
        var sfnt = new byte[stream.Length];
        stream.Read(sfnt, sfnt.Length);
        var woff = EncodeWoff(sfnt);
        True(Woff.IsWoff(woff) && !Woff.IsWoff(sfnt), "the WOFF signature is recognised");
        var unwrapped = Woff.ToSfnt(woff);
        True(unwrapped is not null, "a well-formed WOFF unwraps");
        using var data = SKData.CreateCopy(unwrapped!);
        using var typeface = SKTypeface.FromData(data);
        True(typeface is not null && typeface.FamilyName == SKTypeface.Default.FamilyName,
            $"the unwrapped sfnt loads as the same family, got {typeface?.FamilyName}");
        var truncated = woff.AsSpan(0, woff.Length / 2).ToArray();
        True(Woff.ToSfnt(truncated) is null, "a table past the end of the file invalidates it");

        const string family = "Lite Unit Woff";
        FontRegistry.Register(family, 400, false, woff);
        True(FontRegistry.Resolve(family, 400, false) is not null, "the WOFF source registers its family");
        FontRegistry.Clear();
    }

    [Test]
    public static void IntrinsicAdvance_MatchesMeasureRunForFallbackCharacters()
    {
        // CSS 2.1 §15.3 / §10.3.5: shrink-to-fit sizing must measure per-character fallback faces
        // the same way line layout does (word-spacing-characters-002's U+3000 in monospace,
        // bidi-breaking-002's Hebrew letters in Consolas).
        var page = Parse("<div id=\"d\" style=\"font: 16px monospace\">A\u3000\u3000B</div>");
        var d = Find(page, "d")!;
        using var font = TextMeasure.CreateFont(d);
        var adv = IntrinsicSizer.Advance("A\u3000\u3000B", font, d);
        var run = TextMeasure.MeasureRun("A\u3000\u3000B", font, d);
        True(Math.Abs(adv - run) < 0.01f, $"IntrinsicSizer.Advance ({adv}) must equal TextMeasure.MeasureRun ({run})");
    }

    [Test]
    public static void UnicodeRange_RestrictsFaceCoverageAndFallsThroughToNextFamily()
    {
        // CSS Fonts 3 §4.5 / CSS 2.1 §10.8.1: a face with 'unicode-range: U+0020, U+0061' covers
        // 'a' and space, not 'b', so 'b' falls back to the next family in the list (line-height-205/206).
        using var stream = SKTypeface.Default.OpenStream();
        var sfnt = new byte[stream.Length];
        stream.Read(sfnt, sfnt.Length);
        const string aOnly = "Lite Unit A Only";
        FontRegistry.Register(aOnly, 400, false, sfnt, "U+0020, U+0061");
        try
        {
            var tf = FontRegistry.Resolve(aOnly, 400, false);
            True(tf is not null, "registered family resolves");
            True(FontRegistry.Covers(tf!, 'a'), "U+0061 is in unicode-range");
            True(FontRegistry.Covers(tf!, ' '), "U+0020 is in unicode-range");
            True(!FontRegistry.Covers(tf!, 'b'), "U+0062 is excluded by unicode-range");
            var ranges = FontRegistry.ParseUnicodeRange("U+0025-00FF, U+4??");
            True(ranges is { Length: 2 } && ranges[0] == (0x25, 0xFF) && ranges[1] == (0x400, 0x4FF),
                "interval and wildcard ranges parse accurately");
        }
        finally
        {
            FontRegistry.Clear();
        }
    }

    /// <summary>A minimal WOFF 1.0 encoder for the test: every table zlib-compressed when that
    /// saves bytes, stored raw otherwise.</summary>
    private static byte[] EncodeWoff(byte[] sfnt)
    {
        static ushort U16(byte[] b, int o) => (ushort)((b[o] << 8) | b[o + 1]);
        static uint U32(byte[] b, int o) => ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3];
        static void W32(List<byte> b, uint v) { b.Add((byte)(v >> 24)); b.Add((byte)(v >> 16)); b.Add((byte)(v >> 8)); b.Add((byte)v); }
        static void W16(List<byte> b, ushort v) { b.Add((byte)(v >> 8)); b.Add((byte)v); }
        var numTables = U16(sfnt, 4);
        var tables = new List<(uint Tag, uint Checksum, byte[] Stored, int OrigLength)>();
        for (var i = 0; i < numTables; i++)
        {
            var r = 12 + i * 16;
            var offset = (int)U32(sfnt, r + 8);
            var length = (int)U32(sfnt, r + 12);
            var raw = sfnt.AsSpan(offset, length).ToArray();
            using var ms = new MemoryStream();
            using (var z = new System.IO.Compression.ZLibStream(ms, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
                z.Write(raw);
            var packed = ms.ToArray();
            tables.Add((U32(sfnt, r), U32(sfnt, r + 4), packed.Length < raw.Length ? packed : raw, raw.Length));
        }
        var body = new List<byte>();
        var dataStart = 44 + 20 * numTables;
        var dir = new List<byte>();
        foreach (var (tag, checksum, stored, orig) in tables)
        {
            W32(dir, tag);
            W32(dir, (uint)(dataStart + body.Count));
            W32(dir, (uint)stored.Length);
            W32(dir, (uint)orig);
            W32(dir, checksum);
            body.AddRange(stored);
            while (body.Count % 4 != 0) body.Add(0);
        }
        var header = new List<byte>();
        W32(header, 0x774F4646);
        W32(header, U32(sfnt, 0));
        W32(header, (uint)(dataStart + body.Count));
        W16(header, numTables);
        W16(header, 0);
        W32(header, (uint)sfnt.Length);
        W16(header, 1);
        W16(header, 0);
        for (var i = 0; i < 5; i++) W32(header, 0);
        return [.. header, .. dir, .. body];
    }

    private static LayoutNode Parse(string body) => Parser.ParseChildPage(
        $"<!DOCTYPE html><html><head></head><body>{body}</body></html>", isSrcdoc: true, "http://test/", 800, 600).Root;

    [Test]
    public static void AliasedFace_LayoutMetricsUseTheDesignedRatiosNotTheFittedStrike()
    {
        // font-size-116: GridFitBoxFace aliases Ahem so its box edges grid-fit to whole device
        // pixels, and Skia then fits the strike's metrics too — at 1000px the strike reads
        // 797/203 against Ahem's designed 800/200 (hhea ascender 800, descender -200 on a 1000
        // upem), which left the 1000px em box three device rows short of the line box it had to
        // fill; at 13px the strike reads 9.997/3.003 against 10.4/2.6. Layout reads the designed
        // hhea ratios for an alias-edged face; every other face keeps its strike metrics.
        var fonts = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Lite.Conformance", "vendor", "wpt", "fonts");
        var ahemPath = Path.Combine(fonts, "Ahem.ttf");
        if (!File.Exists(ahemPath)) return; // vendored fonts absent on this runner
        using var ahem = SKTypeface.FromFile(ahemPath);
        True(ahem is not null, "the vendored Ahem must load");

        using var aliased = new SKFont(ahem, 1000f) { Edging = SKFontEdging.Alias };
        var (ascent, descent) = TextMeasure.LayoutVerticalMetrics(aliased);
        True(MathF.Abs(ascent - 800f) < 0.01f, $"an alias-edged face lays out on its designed ascent, got {ascent}");
        True(MathF.Abs(descent - 200f) < 0.01f, $"an alias-edged face lays out on its designed descent, got {descent}");
        True(MathF.Abs(TextMeasure.ComputeAscent(aliased, 1000f) - 800f) < 0.01f,
            $"line-height 1em puts the baseline one designed ascent down, got {TextMeasure.ComputeAscent(aliased, 1000f)}");
        True(MathF.Abs(TextMeasure.NormalLineHeight(aliased) - 1000f) < 0.01f,
            $"Ahem's normal line-height is its em (hhea line gap 0), got {TextMeasure.NormalLineHeight(aliased)}");

        using var small = new SKFont(ahem, 13f) { Edging = SKFontEdging.Alias };
        var (sa, sd) = TextMeasure.LayoutVerticalMetrics(small);
        True(sa == 10f, $"at 13px the designed ascent 10.4 lays out as 10 whole pixels, got {sa}");
        True(sd == 3f, $"at 13px the designed descent 2.6 lays out as 3 whole pixels, got {sd}");
        True(TextMeasure.ComputeAscent(small, 20f) == 13f, "the odd pixel of the half-leading goes below the baseline");

        // A non-aliased face keeps its strike metrics — they are already the linear ratios.
        using var plain = new SKFont(ahem, 1000f);
        var (pa, pd) = TextMeasure.LayoutVerticalMetrics(plain);
        True(MathF.Abs(pa - -plain.Metrics.Ascent) <= 0.5f, "a non-aliased face rounds its strike ascent");
        True(MathF.Abs(pd - plain.Metrics.Descent) <= 0.5f, "a non-aliased face rounds its strike descent");
    }

    [Test]
    public static void FontShorthand_KeepsTheSizeKeyword()
    {
        // abspos-006 / c527-font-003: an absolute size keyword does not depend on the parent's size.
        foreach (var (font, px) in new[] { ("medium serif", 16f), ("small/200% serif", 13f), ("x-large serif", 24f) })
        {
            var page = Parse($"<style>body {{ font: 900 10em serif }} #d {{ font: {font} }}</style><p id=\"d\">x</p>");
            var size = Find(page, "d")!.GetFontSize();
            True(size == px, $"'font: {font}' in a 160px parent is {px}px, got {size}");
        }
    }

    [Test]
    public static void SmallCaps_TakeTheRoomTheyArePaintedIn()
    {
        // c524-font-var-000: the text after a small-caps run overlapped it.
        var page = Parse("<div><span id=\"s\" style=\"font-variant: small-caps\">AbcD</span></div>");
        var node = Find(page, "s")!;
        using var font = TextMeasure.CreateFont(node);
        using var small = TextMeasure.SmallCapsFont(font);
        var painted = font.MeasureText("A") + small.MeasureText("BC") + font.MeasureText("D");
        var measured = TextMeasure.MeasureWithSpacing("AbcD", font, 0f, 0f, node: node);
        True(MathF.Abs(measured - painted) < 0.01f, $"measured {measured}, painted {painted}");
        True(MathF.Abs(measured - font.MeasureText("AbcD")) > 0.5f, "small capitals are not the lowercase widths");
    }

    [Test]
    public static void CursiveAndFantasy_AreNotTheSansSerifFace()
    {
        if (!OperatingSystem.IsWindows()) return; // elsewhere the installed families decide
        string Face(string generic) =>
            TextMeasure.CreateFont(Find(Parse($"<p id=\"p\" style=\"font-family: {generic}\">x</p>"), "p")!).Typeface.FamilyName;
        True(Face("cursive") != Face("sans-serif"), $"cursive resolves to {Face("cursive")}");
        True(Face("fantasy") != Face("sans-serif"), $"fantasy resolves to {Face("fantasy")}");
    }

    /// <summary>CSS 2.1 §15.3 leaves the initial 'font-family' to the UA; every major browser
    /// ships a serif face here (Times New Roman on Windows = PlatformFonts.Serif). The CSS 2.1
    /// suite's references were authored against those metrics — an element with no font-family
    /// must resolve to the same face the 'serif' generic keyword selects, so a test that asks
    /// for 'serif' and its reference that takes the UA default render identically
    /// (escapes-001, margin-collapse-020/021, the em-inherit pair).</summary>
    [Test]
    public static void DefaultFontFamily_IsThePlatformSerifFace()
    {
        // No font-family anywhere in the cascade: the UA default applies.
        var page = Parse("<div id=\"d\">Filler Text</div>");
        var families = Find(page, "d")!.GetFontFamilies();
        True(families.Length >= 1, "the UA default must resolve to at least one family");
        True(families[0].Equals(PlatformFonts.Serif, StringComparison.OrdinalIgnoreCase),
            $"UA default family must be the platform serif ({PlatformFonts.Serif}), got [{string.Join(", ", families)}]");
        // The 'serif' generic and the UA default must be the SAME face — that identity is what
        // makes a 'serif' test match its default-font reference.
        var serifPage = Parse("<div id=\"s\" style=\"font-family: serif\">x</div>");
        var serifFamilies = Find(serifPage, "s")!.GetFontFamilies();
        True(serifFamilies[0].Equals(families[0], StringComparison.OrdinalIgnoreCase),
            $"'serif' generic ({serifFamilies[0]}) must equal the UA default ({families[0]})");
        // 'initial' also takes the UA default.
        var initialPage = Parse("<div id=\"i\" style=\"font-family: initial\">x</div>");
        True(Find(initialPage, "i")!.GetFontFamilies()[0].Equals(PlatformFonts.Serif, StringComparison.OrdinalIgnoreCase),
            $"'font-family: initial' must take the UA default serif, got {Find(initialPage, "i")!.GetFontFamilies()[0]}");
    }

    private static LayoutNode? Find(LayoutNode node, string id)
    {
        if (node.Attributes.GetValueOrDefault("id") == id) return node;
        foreach (var child in node.Children)
            if (Find(child, id) is { } hit) return hit;
        return null;
    }
}
