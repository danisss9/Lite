using Lite.Extensions;
using Lite.Models;
using SkiaSharp;

namespace Lite.Layout;

internal record TextLine(string Text, float Width, float Height, float Ascent);

internal static class TextMeasure
{
    public static SKFont CreateFont(LayoutNode node)
    {
        // A zero font size is legal (§15.7) and must render and measure nothing (font-size-002's
        // "font-size: 0px" text painted, and took space, at the old 1px floor).
        var size = Math.Max(0f, node.GetFontSize());
        var weight = ComputedFontWeight(node);
        var italic = node.GetFontItalic();
        var families = node.GetFontFamilies();
        var typeface = ResolveTypeface(families[0], weight, italic);

        // CSS 2.1 §15.3 matches a font PER CHARACTER: the run keeps its primary face, and a
        // character no listed family has takes the first face that renders it — the remaining
        // families in the node's 'font-family' list in order (font-family-013, fonts-013,
        // font-family-015), then the system symbol fonts (CSS Fonts 3 §5.2 step 8). The old
        // whole-run switch moved EVERY glyph of 'XXXX İ FAIL' out of Ahem because the fallback
        // covered the rest of the run, destroying the Ahem squares the test compares against
        // (fonts-012). <see cref="MixedRuns"/> does the per-character split for measure and paint.
        var text = node.DisplayText;
        if (!string.IsNullOrEmpty(text) && IsOnlyDefaultIgnorable(text) && !MapsEveryChar(typeface, text))
        {
            // Default-ignorable code points render invisibly (Unicode §5.21) and never decide
            // the face of a run that has visible text (the branch above skips them). A run made
            // ONLY of them — the zero-width U+FEFF that holds an empty list item's line for its
            // generated marker (§12.5.1, §9.4.2) — still has to be drawn by a face that maps
            // them: the primary face's .notdef box would paint a visible rectangle beside the
            // marker and give the slot its advance (list-style-applies-to-*).
            foreach (var candidate in families.Skip(1).Select(f => ResolveTypeface(f, weight, italic))
                         .Concat(PlatformFonts.SymbolFallbacks
                             .Select(f => SystemTypeface(f, (SKFontStyleWeight)weight, Slant(italic)))
                             .OfType<SKTypeface>()))
            {
                if (MapsEveryChar(candidate, text))
                {
                    typeface = candidate;
                    break;
                }
            }
        }

        var font = new SKFont(typeface, size);
        // §15.6 synthesis: a bold weight (600 and up) asked of a family whose best face is
        // lighter than 600 (Ahem and most CSSTest Weights families carry one or two weights)
        // is drawn emboldened, as every browser does. Without it the bold and normal Ahem boxes
        // of font-weight-002 painted identically.
        if (NeedsSyntheticBold(weight, typeface)) font.Embolden = true;
        GridFitBoxFace(font);
        return font;
    }

    /// <summary>
    /// Ahem is the CSS test font: every glyph is a box on the em square, and browsers
    /// grid-fit those edges to whole pixels. It carries no hinting instructions and the
    /// platform rasterizer does not autohint it, so at most sizes its 0.8em ascent lands on
    /// a fractional row and antialiases (font-family-applies-to-008's 16px square read
    /// rows 50.2-66.2 against the reference's 50-65). Aliased edging fills exactly the
    /// pixels whose centres the box covers — what grid-fitting produces.
    /// </summary>
    private static void GridFitBoxFace(SKFont font)
    {
        if (font.Typeface.FamilyName.Equals("Ahem", StringComparison.OrdinalIgnoreCase))
            font.Edging = SKFontEdging.Alias;
    }

    /// <summary>CSS 2.1 §15.6 'normal' and 'bold'.</summary>
    internal const int NormalWeight = 400, BoldWeight = 700;

    /// <summary>Whether a face needs emboldening to render the desired weight: the request is
    /// bold (600 and up) and the matched face is not.</summary>
    internal static bool NeedsSyntheticBold(int desiredWeight, SKTypeface typeface) =>
        desiredWeight >= 600 && typeface.FontWeight < 600;

    /// <summary>Whether a 'font-weight' value is valid: the §15.6 keywords, or a number from 1 to
    /// 1000 (CSS 2.1 lists the hundreds; CSS Fonts 4 admits every number in that range).</summary>
    internal static bool IsValidFontWeight(string? value)
    {
        var v = value?.Trim().ToLowerInvariant();
        if (v is "normal" or "bold" or "bolder" or "lighter" or "inherit" or "initial" or "unset") return true;
        return int.TryParse(v, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n)
               && n is >= 1 and <= 1000;
    }

    /// <summary>The computed 'font-weight' (§15.6) of a declared value against the parent's
    /// computed weight. Null (nothing declared) and 'inherit' take the parent's. 'bolder' and
    /// 'lighter' step relative to it by the CSS Fonts 4 table (CSS 2.1 leaves the step to the
    /// family's faces; the suite's font-weight-bolder/lighter references follow the table):
    /// <list type="bullet">
    /// <item>bolder: below 350 → 400, below 550 → 700, otherwise 900;</item>
    /// <item>lighter: below 550 → 100, below 750 → 400, otherwise 700.</item>
    /// </list></summary>
    internal static int ResolveFontWeight(string? declared, int parentWeight)
    {
        var v = declared?.Trim().ToLowerInvariant();
        switch (v)
        {
            case null or "" or "inherit" or "unset": return parentWeight;
            case "normal" or "initial": return NormalWeight;
            case "bold": return BoldWeight;
            case "bolder": return parentWeight < 350 ? 400 : parentWeight < 550 ? 700 : Math.Max(900, parentWeight);
            case "lighter": return parentWeight < 100 ? parentWeight : parentWeight < 550 ? 100 : parentWeight < 750 ? 400 : 700;
        }
        return int.TryParse(v, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n)
               && n is >= 1 and <= 1000 ? n : parentWeight;
    }

    /// <summary>A node's computed 'font-weight'. The Parser resolves it for the elements it
    /// builds; a value set on the node itself (a pseudo-element's or script's declaration)
    /// resolves here against the parent. Boxes that share their element's style (#text,
    /// anonymous boxes) inherit: re-reading a shared specified 'bolder' would step twice.</summary>
    internal static int ComputedFontWeight(LayoutNode node)
    {
        var parent = node.Parent;
        if (node.TryResolveStyle("font-weight", out var own) && IsValidFontWeight(own))
            return ResolveFontWeight(own, parent is null ? NormalWeight : ComputedFontWeight(parent));
        if (node.ComputedFontWeight is { } computed) return computed;
        var raw = node.Style.GetPropertyValueSafe("font-weight")?.Trim().ToLowerInvariant();
        if (parent is null) return ResolveFontWeight(IsValidFontWeight(raw) ? raw : null, NormalWeight);
        if (node.TagName.StartsWith('#') || raw is "bolder" or "lighter" || !IsValidFontWeight(raw))
            return ComputedFontWeight(parent);
        return ResolveFontWeight(raw, ComputedFontWeight(parent));
    }

    /// <summary>The face a family, weight and style resolve to: a registered (@font-face or
    /// provisioned) family first, then the installed family, then Skia's default.</summary>
    internal static SKTypeface ResolveTypeface(string family, int weight, bool italic) =>
        FontRegistry.Resolve(family, weight, italic)
        ?? SystemTypeface(family, (SKFontStyleWeight)weight, Slant(italic))
        ?? SKTypeface.Default;

    private static SKFontStyleSlant Slant(bool italic) => italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<SKTypeface, float> s_xHeightRatios = new();

    /// <summary>The x-height of the node's first available font as a fraction of the em —
    /// the 'ex' unit (CSS 2.1 §4.3.2: "equal to the font's x-height"). Ahem's is 0.8, so the
    /// old fixed 0.5em approximation sized every ex length in the suite's Ahem tests wrong
    /// (font-size-083: '6ex' at 20px is 96px, not 60). 0.5 when the font reports none.</summary>
    internal static float XHeightRatio(LayoutNode node)
    {
        var typeface = ResolveTypeface(node.GetFontFamily(), ComputedFontWeight(node), node.GetFontItalic());
        return s_xHeightRatios.GetOrAdd(typeface, static t =>
        {
            using var font = new SKFont(t, 100f);
            var xHeight = font.Metrics.XHeight;
            return xHeight > 0f ? xHeight / 100f : 0.5f;
        });
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<SKTypeface, float> s_zeroAdvanceRatios = new();

    /// <summary>The node's primary face's advance of "0" (U+0030) as a fraction of its em: the
    /// 'ch' unit (CSS Values 3 §6.1.1: "equal to the used advance measure of the '0' glyph").
    /// Ahem's is 1em, so the old fixed 0.5em sized every ch length in its tests half as wide
    /// (table-anonymous-objects-214: margin-left -4ch at 200px pulled back 400px, not 800).
    /// 0.5 when the face has no '0' glyph, the spec's fallback.</summary>
    internal static float ZeroAdvanceRatio(LayoutNode node)
    {
        var typeface = ResolveTypeface(node.GetFontFamily(), ComputedFontWeight(node), node.GetFontItalic());
        return s_zeroAdvanceRatios.GetOrAdd(typeface, static t =>
        {
            using var font = new SKFont(t, 100f);
            if (font.GetGlyph('0') == 0) return 0.5f;
            var advance = font.MeasureText("0");
            return advance > 0f ? advance / 100f : 0.5f;
        });
    }

    // Installed-font lookups, shared for the process. Matching is cheap with DirectWrite but
    // goes through a full fontconfig query on Linux, and layout asks once per text node per
    // frame — uncached, a single keystroke could cost a second of re-layout. The typefaces are
    // never disposed: SKFont does not own its typeface.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Family, SKFontStyleWeight Weight, SKFontStyleSlant Slant), SKTypeface?> s_systemTypefaces = new();

    /// <summary>The installed typeface Skia matches for a family and style (cached).</summary>
    internal static SKTypeface? SystemTypeface(string family, SKFontStyleWeight weight = SKFontStyleWeight.Normal,
        SKFontStyleSlant slant = SKFontStyleSlant.Upright) =>
        s_systemTypefaces.GetOrAdd((family, weight, slant),
            static key => SKTypeface.FromFamilyName(key.Family, key.Weight, SKFontStyleWidth.Normal, key.Slant));

    /// <summary>Unicode Default_Ignorable / bidi format characters carry no visible glyph and
    /// must not trigger font fallback (CSS Fonts 3 §5.2; fonts-011).</summary>
    private static bool IsDefaultIgnorable(char c) =>
        c is '\u00AD' or '\u034F' or '\u061C' or '\uFEFF'
          or (>= '\u200B' and <= '\u200F')
          or (>= '\u202A' and <= '\u202E')
          or (>= '\u2060' and <= '\u206F');

    /// <summary>The text as it advances and paints: a default-ignorable code point is "rendered
    /// completely invisible (and non-advancing)" (Unicode §5.21), whatever the face holds for it —
    /// Consolas maps U+200F to a visible show-invisibles glyph and U+200B to an 11px advance. The
    /// characters stay in the laid-out text — the U+200F RLM of CSS 2.1 §9.10 is a strong R for
    /// the bidi algorithm, U+200B is a break opportunity, U+FEFF holds an empty list item's line —
    /// only their ink and advance go (bidi-breaking-001/002 painted each RLM as a bracket). The
    /// soft hyphen is left alone: it shows as a hyphen at a line break, which this path does not
    /// model. Returns the input when nothing is dropped.</summary>
    internal static string WithoutInvisibleMarks(string text)
    {
        static bool Invisible(char c) => c != '­' && IsDefaultIgnorable(c);
        var i = 0;
        while (i < text.Length && !Invisible(text[i])) i++;
        if (i == text.Length) return text;
        var sb = new System.Text.StringBuilder(text.Length);
        sb.Append(text, 0, i);
        for (; i < text.Length; i++)
            if (!Invisible(text[i])) sb.Append(text[i]);
        return sb.ToString();
    }

    private static bool IsOnlyDefaultIgnorable(string text)
    {
        foreach (var c in text)
            if (!IsDefaultIgnorable(c)) return false;
        return true;
    }

    /// <summary>Whether the face has a real glyph (not .notdef) for every character.</summary>
    private static bool MapsEveryChar(SKTypeface typeface, string text)
    {
        foreach (var c in text)
        {
            if (typeface.GetGlyphs(c.ToString()) is not ushort[] glyphs || glyphs.Length == 0 || glyphs[0] == 0)
                return false;
        }
        return true;
    }

    /// <summary>Whether the face has a real glyph (not .notdef) for the character and covers
    /// it within any @font-face unicode-range restriction (CSS Fonts 3 §4.5).</summary>
    private static bool HasGlyph(SKTypeface typeface, char c) =>
        FontRegistry.Covers(typeface, c) &&
        typeface.GetGlyphs(c.ToString()) is ushort[] glyphs && glyphs.Length > 0 && glyphs[0] != 0;

    // Per-character faces, cleared when per-document @font-face registrations are cleared.
    private static readonly
        System.Collections.Concurrent.ConcurrentDictionary<(SKTypeface Primary, int Weight, bool Italic, string Families, char Ch), SKTypeface>
        s_charFaces = new();

    internal static void ClearCharFaceCache() => s_charFaces.Clear();

    /// <summary>The face that renders <paramref name="ch"/> in a run whose primary face is
    /// <c>font.Typeface</c>: the primary face when it has the glyph, else the node's remaining
    /// families in order, then the system symbol fallbacks, else the primary's .notdef
    /// (CSS 2.1 §15.3; CSS Fonts 3 §5.2 step 8). Spaces and default-ignorable characters never
    /// trigger fallback.</summary>
    internal static SKTypeface FaceForChar(char ch, SKFont font, LayoutNode node) =>
        FaceForChar(ch, font.Typeface, ComputedFontWeight(node), node.GetFontItalic(),
            string.Join("\u0001", node.GetFontFamilies()));

    private static SKTypeface FaceForChar(char ch, SKTypeface primary, int weight, bool italic, string families) =>
        s_charFaces.GetOrAdd((primary, weight, italic, families, ch), static key =>
        {
            var (primaryFace, weight, italic, families, ch) = key;
            if (ch == ' ' || IsDefaultIgnorable(ch) || HasGlyph(primaryFace, ch)) return primaryFace;
            // Remaining families in the node's list, in order (§15.3).
            var list = families.Split('\u0001');
            for (var i = 1; i < list.Length; i++)
            {
                var fb = ResolveTypeface(list[i], weight, italic);
                if (HasGlyph(fb, ch)) return fb;
            }
            // No listed family has the glyph: system fallback (CSS Fonts 3 §5.2 step 8).
            foreach (var fallback in PlatformFonts.SymbolFallbacks)
            {
                var fb = SystemTypeface(fallback, (SKFontStyleWeight)weight, Slant(italic));
                if (fb != null && HasGlyph(fb, ch)) return fb;
            }
            // Then the platform's own per-character fallback (CSS Fonts 3 §5.2 step 8: "the user
            // agent may search the system fonts"): the symbol list holds no CJK face, so U+611B
            // painted as the primary's .notdef box (character-representation-001), though SimSun
            // and the other installed CJK faces have it. Surrogate halves cannot be matched alone.
            if (!char.IsSurrogate(ch) &&
                SKFontManager.Default.MatchCharacter(primaryFace.FamilyName, (SKFontStyleWeight)weight,
                    SKFontStyleWidth.Normal, Slant(italic), null, ch) is { } system &&
                HasGlyph(system, ch))
                return system;
            return primaryFace;
        });

    /// <summary>Splits a run into (text, face) segments: characters the primary face covers
    /// keep it; each missing character's segment takes the face that renders it (§15.3). A
    /// fully covered run comes back as one segment carrying the primary face, so callers keep
    /// the shaped single-draw path (kerning included) for the common case.</summary>
    internal static List<(string Text, SKTypeface Face)> MixedRuns(string text, SKFont font, LayoutNode node)
    {
        var runs = new List<(string, SKTypeface)>();
        var families = string.Join("\u0001", node.GetFontFamilies());
        var weight = ComputedFontWeight(node);
        var italic = node.GetFontItalic();
        var sb = new System.Text.StringBuilder();
        var current = font.Typeface;
        foreach (var ch in text)
        {
            var face = FaceForChar(ch, font.Typeface, weight, italic, families);
            if (face != current && sb.Length > 0)
            {
                runs.Add((sb.ToString(), current));
                sb.Clear();
            }
            current = face;
            sb.Append(ch);
        }
        if (sb.Length > 0) runs.Add((sb.ToString(), current));
        return runs;
    }

    /// <summary>The advance width of a run: the primary face's shaped width, with every
    /// character it lacks measured in the face that renders it (§15.3). Node-less callers
    /// keep the plain shaped width.</summary>
    internal static float MeasureRun(string text, SKFont font, LayoutNode? node)
    {
        text = WithoutInvisibleMarks(text);
        if (node is null || text.Length == 0) return font.MeasureText(text);
        float w = 0f;
        var weight = ComputedFontWeight(node);
        foreach (var (seg, face) in MixedRuns(text, font, node))
        {
            if (face == font.Typeface)
            {
                w += font.MeasureText(seg);
                continue;
            }
            using var segmentFont = SegmentFont(face, font.Size, weight);
            w += segmentFont.MeasureText(seg);
        }
        return w;
    }

    /// <summary>An SKFont for a segment's face at the run's size, with the §15.6 synthetic
    /// bold the run's weight asks of a lighter face. Caller disposes.</summary>
    internal static SKFont SegmentFont(SKTypeface face, float size, int weight)
    {
        var segment = new SKFont(face, size);
        if (NeedsSyntheticBold(weight, face)) segment.Embolden = true;
        // A run that falls back for some characters draws EVERY segment with its own font, the
        // primary face's included: those segments must rasterize as the primary font does, or
        // the Ahem boxes beside an en quad Ahem lacks antialias on their fractional top row
        // (white-space-processing-054).
        GridFitBoxFace(segment);
        return segment;
    }

    /// <summary>
    /// <see cref="WrapText"/> with a ::first-line 'text-transform' (§5.12.1): the first line is
    /// broken with the transformed text (uppercase glyphs are wider, so fewer words may fit),
    /// and the rest of the text wraps untransformed from the word after it. Preserved white
    /// space and length-changing transforms (ß → SS) keep the plain wrap with the first line
    /// transformed in place.
    /// </summary>
    internal static List<TextLine> WrapTextWithFirstLine(string text, TextTransform firstLine, string? lang,
        float maxWidth, SKFont font, WhiteSpace whiteSpace, float lineHeight, IReadOnlyList<float>? lineWidths = null,
        LayoutNode? node = null)
    {
        // §5.12.1: the block's ::first-line may also set the first line's font, line height,
        // spacing and decorations. That line is then broken, measured and sized in ITS font;
        // the rest of the text wraps in the block's own from the word after it.
        var headNode = node is null ? null : BoxEngine.FirstLineTextNode(node);
        if (firstLine == TextTransform.None && headNode is null)
            return WrapText(text, maxWidth, font, whiteSpace, lineHeight, lineWidths, node);
        using var headFont = headNode is null ? null : CreateFont(headNode);
        var lineFont = headFont ?? font;
        var lineNode = headNode ?? node;
        var headLineHeight = headNode is null ? lineHeight : headNode.GetLineHeight(headNode.GetFontSize());
        var transformed = firstLine == TextTransform.None ? text : StyleExtensions.ApplyTextTransform(text, firstLine, lang);
        if (whiteSpace is WhiteSpace.Pre or WhiteSpace.PreWrap or WhiteSpace.PreLine || transformed.Length != text.Length)
        {
            var plain = WrapText(text, maxWidth, font, whiteSpace, lineHeight, lineWidths, node);
            if (plain.Count > 0)
            {
                var head = firstLine == TextTransform.None ? plain[0].Text : StyleExtensions.ApplyTextTransform(plain[0].Text, firstLine, lang);
                plain[0] = headNode is null
                    ? plain[0] with { Text = head, Width = MeasureLaidOut(head, font, node) }
                    : new TextLine(head, MeasureLaidOut(head, lineFont, lineNode), headLineHeight,
                        ComputeAscent(lineFont, headLineHeight));
            }
            return plain;
        }
        var firstPass = WrapText(transformed, maxWidth, lineFont, whiteSpace, headLineHeight, lineWidths, lineNode);
        if (firstPass.Count <= 1) return firstPass;
        // The first line holds the transformed text's first k words; the rest is the plain
        // text after the same k words.
        var k = firstPass[0].Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (k <= 0 || k >= words.Length) return firstPass;
        var rest = string.Join(' ', words.Skip(k));
        var tail = WrapText(rest, maxWidth, font, whiteSpace, lineHeight, lineWidths?.Skip(1).ToList(), node);
        return [firstPass[0], .. tail];
    }

    /// <summary>
    /// Wraps text into lines that fit within maxWidth, respecting the node's white-space mode.
    /// Each TextLine carries the text, measured width, line height, and baseline ascent.
    /// </summary>
    public static List<TextLine> WrapText(string text, float maxWidth, SKFont font, WhiteSpace whiteSpace = WhiteSpace.Normal, float lineHeight = -1f,
        IReadOnlyList<float>? lineWidths = null, LayoutNode? node = null)
    {
        // Negative means "caller did not say"; a line-height of exactly 0 is a real value
        // ('line-height: 0' collapses the line box) and must not be replaced.
        if (lineHeight < 0f) lineHeight = font.Size * 1.4f;
        return whiteSpace switch
        {
            WhiteSpace.Pre => SplitPreserved(text, font, wrap: false, lineHeight: lineHeight, node: node),
            WhiteSpace.PreWrap => SplitPreserved(text, font, wrap: true, maxWidth, lineHeight, node: node),
            WhiteSpace.PreLine => SplitPreLine(text, maxWidth, font, lineHeight, node),
            WhiteSpace.NoWrap => WrapCollapsed(text, float.MaxValue, font, lineHeight, node: node),
            _ => WrapCollapsed(text, maxWidth, font, lineHeight, lineWidths, node),
        };
    }

    /// <summary>The width available to line <paramref name="index"/>: <paramref name="widths"/>
    /// when the caller supplied a per-line band (text beside a float, CSS 2.1 §9.5), otherwise the
    /// single <paramref name="fallback"/>. Past the end of the list the last band repeats — below
    /// the lowest float the band no longer changes.</summary>
    internal static float LineWidthAt(IReadOnlyList<float>? widths, int index, float fallback)
        => widths is null or { Count: 0 } ? fallback : widths[Math.Min(index, widths.Count - 1)];

    /// <summary>
    /// Measures text with 'letter-spacing' and 'word-spacing' applied — the width the painter
    /// will actually draw. Spacing goes after each character (and after each space for
    /// word-spacing); the trailing letter-space is dropped, as it is when painting.
    /// </summary>
    /// <summary>CSS 2.1 §16.6.1: next tab stop at a multiple of 8 times the width of U+0020
    /// from the block's starting content edge.</summary>
    public static float NextTabStop(float offsetFromLineStart, SKFont font)
    {
        var tabStop = 8f * font.MeasureText(" ");
        if (tabStop <= 0f) return offsetFromLineStart;
        return (MathF.Floor((offsetFromLineStart + 0.001f) / tabStop) + 1f) * tabStop;
    }

    public static float MeasureWithSpacing(string text, SKFont font, float letterSpacing, float wordSpacing,
        float lineStartOffset = 0f, LayoutNode? node = null)
    {
        if (string.IsNullOrEmpty(text)) return 0f;
        text = WithoutInvisibleMarks(text);
        if (node is not null && text.IndexOf('\t') < 0 && Drawer.IsSmallCaps(node))
        {
            // §15.6: a lowercase letter takes the room of the small capital painted for it
            // (Drawer.DrawTextSmallCaps), or the text after the run overlaps it.
            using var small = SmallCapsFont(font);
            var width = 0f;
            foreach (var (run, lower) in SmallCapsRuns(text))
                width += MeasureWithSpacing(run, lower ? small : font, letterSpacing, wordSpacing);
            return width;
        }
        if (letterSpacing == 0f && wordSpacing == 0f && text.IndexOf('\t') < 0)
            return MeasureRun(text, font, node);

        if (text.IndexOf('\t') >= 0)
        {
            float wTab = 0f;
            var start = 0;
            while (start <= text.Length)
            {
                var tab = text.IndexOf('\t', start);
                var seg = tab < 0 ? text[start..] : text[start..tab];
                if (seg.Length > 0)
                    wTab += MeasureWithSpacing(seg, font, letterSpacing, wordSpacing, node: node);
                if (tab < 0) break;
                wTab = NextTabStop(lineStartOffset + wTab, font) - lineStartOffset;
                start = tab + 1;
            }
            return Math.Max(0f, wTab);
        }

        float w = 0f;
        if (node is null)
        {
            foreach (var ch in text)
            {
                w += font.MeasureText(ch.ToString()) + letterSpacing;
                // §16.4: word spacing applies to every space and no-break space.
                if (ch is ' ' or '\u00A0') w += wordSpacing;
            }
        }
        else
        {
            // §15.3 per-character fallback: each segment advances in the face that renders it.
            var weight = ComputedFontWeight(node);
            foreach (var (seg, face) in MixedRuns(text, font, node))
            {
                if (face != font.Typeface)
                {
                    using var segmentFont = SegmentFont(face, font.Size, weight);
                    foreach (var ch in seg)
                    {
                        w += segmentFont.MeasureText(ch.ToString()) + letterSpacing;
                        // §16.4: word spacing applies to every space and no-break space.
                        if (ch is ' ' or '\u00A0') w += wordSpacing;
                    }
                    continue;
                }
                foreach (var ch in seg)
                {
                    w += font.MeasureText(ch.ToString()) + letterSpacing;
                    // §16.4: word spacing applies to every space and no-break space.
                    if (ch is ' ' or '\u00A0') w += wordSpacing;
                }
            }
        }
        // §16.4: the spacing follows EVERY character, the run's last one included, as browsers
        // apply it — dropping the last one closed the gap where a word continues into the next
        // inline ('T<span>his</span>' under letter-spacing, text-transform-cap-002).
        return Math.Max(0f, w);
    }

    /// <summary>The spacing a node's text is laid out with, so measurement and painting agree.</summary>
    public static (float Letter, float Word) SpacingOf(LayoutNode node)
    {
        var fs = node.GetFontSize();
        return (node.GetLetterSpacing(fs), node.GetWordSpacing(fs));
    }

    /// <summary>
    /// Measures text without wrapping — returns total width and single-line height.
    /// </summary>
    public static (float Width, float Height, float Ascent) MeasureSingleLine(string text, SKFont font, float lineHeight = -1f,
        float letterSpacing = 0f, float wordSpacing = 0f, LayoutNode? node = null)
    {
        // Negative means "caller did not say"; a line-height of exactly 0 is a real value
        // ('line-height: 0' collapses the line box) and must not be replaced.
        if (lineHeight < 0f) lineHeight = font.Size * 1.4f;
        var (h, asc) = NormalLineMetrics(text, font, lineHeight, node);
        return (MeasureWithSpacing(text, font, letterSpacing, wordSpacing, node: node), h, asc);
    }

    /// <summary>
    /// CSS 2.1 §10.8.1: when 'line-height' is 'normal' and a line uses fallback faces in addition
    /// to the first available font, its content height is the union of the baseline-aligned
    /// ascents and descents of every font used on that line (including the primary font's strut).
    /// Non-'normal' line-height keeps the first available font's baseline (line-height-202/203).
    /// </summary>
    internal static (float Height, float Ascent) NormalLineMetrics(string text, SKFont font, float lineHeight, LayoutNode? node)
    {
        if (node is null || string.IsNullOrEmpty(text) || !node.IsNormalLineHeight())
            return (lineHeight, ComputeAscent(font, lineHeight));
        var visible = WithoutInvisibleMarks(text);
        if (visible.Length == 0) return (lineHeight, ComputeAscent(font, lineHeight));
        var runs = MixedRuns(visible, font, node);
        if (runs.Count == 0 || (runs.Count == 1 && runs[0].Face == font.Typeface))
            return (lineHeight, ComputeAscent(font, lineHeight));
        var (maxAscent, maxDescent) = LayoutVerticalMetrics(font);
        var weight = ComputedFontWeight(node);
        foreach (var (_, face) in runs)
        {
            if (face == font.Typeface) continue;
            using var segFont = SegmentFont(face, font.Size, weight);
            var (segAscent, segDescent) = LayoutVerticalMetrics(segFont);
            maxAscent = Math.Max(maxAscent, segAscent);
            maxDescent = Math.Max(maxDescent, segDescent);
        }
        return (Math.Max(lineHeight, maxAscent + maxDescent + LineGap(font)), maxAscent + MathF.Floor(LineGap(font) / 2f));
    }

    /// <summary>CSS 2.1 §10.8.1 leaves the used value of 'line-height: normal' to the UA; every
    /// browser takes the font's own line spacing — ascent + descent + the font's line gap — and
    /// the half-leading rule below then keeps half of that gap below the baseline, which is where
    /// the references put the row under a 15px image (c5502-imrgn-r-005).</summary>
    internal static float NormalLineHeight(SKFont font)
    {
        if (HasNoEm(font)) return 0f;
        var (ascent, descent) = LayoutVerticalMetrics(font);
        return ascent + descent + LineGap(font);
    }

    /// <summary>§15.7: a zero font size paints and measures nothing, so the em box has no ascent,
    /// no descent and no line gap. Skia does not honour a zero <see cref="SKFont.Size"/> — it
    /// reports the metrics of its 1px floor — so the font's box has to be zeroed here rather than
    /// read off the font: otherwise a 'font-size: 0' block's whitespace run gives its line a
    /// 0.9px ascent and a 0.2px descent, and a float whose only children are two 100px boxes
    /// grows one device row under them (table-vertical-align-baseline-008).</summary>
    internal static bool HasNoEm(SKFont font) => font.Size <= 0f;

    /// <summary>The font's own line gap at <paramref name="font"/>'s size, from its <c>hhea</c>
    /// table. <see cref="SKFontMetrics.Leading"/> is not usable here: Skia fits the metrics of an
    /// alias-edged strike and reports 0.016px of leading for Ahem, which has no line gap at all
    /// (font-size-116). A face whose tables are unreadable, or whose 'head' names no em size,
    /// contributes no gap.</summary>
    internal static float LineGap(SKFont font)
    {
        var typeface = font.Typeface;
        if (typeface is null) return 0f;
        var key = (typeface.FamilyName, (int)typeface.FontWeight, (int)typeface.FontWidth,
                   (int)typeface.FontSlant);
        lock (LineGapRatios)
        {
            if (!LineGapRatios.TryGetValue(key, out var ratio))
                LineGapRatios[key] = ratio = ReadLineGapRatio(typeface);
            return Round(ratio * font.Size);
        }
    }

    private static readonly Dictionary<(string, int, int, int), float> LineGapRatios = [];

    /// <summary>The 'lineGap' of a face's <c>hhea</c> table as a fraction of the em, cached per
    /// family and style. 'hhea' is version(4) ascender(2) descender(2) lineGap(2) …, and 'head'
    /// holds unitsPerEm at offset 18.</summary>
    private static float ReadLineGapRatio(SKTypeface typeface)
    {
        const uint hhea = (uint)('h' << 24 | 'h' << 16 | 'e' << 8 | 'a');
        const uint head = (uint)('h' << 24 | 'e' << 16 | 'a' << 8 | 'd');
        if (typeface.GetTableSize(hhea) < 10 || typeface.GetTableSize(head) < 20) return 0f;
        var hheaTable = typeface.GetTableData(hhea);
        var headTable = typeface.GetTableData(head);
        if (hheaTable is null || headTable is null || hheaTable.Length < 10 || headTable.Length < 20)
            return 0f;
        var unitsPerEm = headTable[18] << 8 | headTable[19];
        if (unitsPerEm <= 0) return 0f;
        var gap = (short)(hheaTable[8] << 8 | hheaTable[9]);
        return gap <= 0 ? 0f : gap / (float)unitsPerEm;
    }

    /// <summary>The vertical metrics layout reads off a font — the distances above and below
    /// the baseline. An alias-edged face (<see cref="GridFitBoxFace"/> aliases Ahem so its box
    /// edges grid-fit to whole device pixels) makes Skia fit the strike's metrics as well, and
    /// the fitted values drift from the face's designed ratios at most sizes: at 1000px Ahem's
    /// strike reads 797/203 against the designed 800/200 (hhea 800/-200 on a 1000 upem), which
    /// left font-size-116's 1000px em box three device rows short of the line box it had to
    /// fill; at 13px the strike reads 9.997/3.003 against 10.4/2.6. Browsers scale the font's
    /// own units linearly at every size, so an alias-edged face with readable tables lays out
    /// on its designed hhea ascent/descent here. Every other face keeps the strike metrics,
    /// which are already those linear values (Arial and Segoe UI read exactly their hhea
    /// ratios at every size probed), so nothing outside the alias-edged faces moves.</summary>
    internal static (float Ascent, float Descent) LayoutVerticalMetrics(SKFont font)
    {
        // Whole pixels, as browsers use them: §10.8.1 leaves 'normal' to the UA, and a fractional
        // line box put every later line of a paragraph at a different fraction of a pixel, so
        // boxes and glyphs that should meet drifted apart by a device row.
        if (font.Edging == SKFontEdging.Alias && DesignedVerticalRatios(font.Typeface) is { } r)
            return (Round(r.Ascent * font.Size), Round(r.Descent * font.Size));
        return (Round(-font.Metrics.Ascent), Round(font.Metrics.Descent));
    }

    private static float Round(float value) => MathF.Round(value, MidpointRounding.AwayFromZero);

    private sealed record VerticalRatios(float Ascent, float Descent);

    private static readonly Dictionary<(string, int, int, int), VerticalRatios?> DesignedRatios = [];

    /// <summary>The face's designed hhea ascent/descent as fractions of the em, cached per
    /// family and style; null when its tables are unreadable. 'hhea' is version(4)
    /// ascender(2) descender(2) lineGap(2) …, and 'head' holds unitsPerEm at offset 18.</summary>
    private static VerticalRatios? DesignedVerticalRatios(SKTypeface? typeface)
    {
        if (typeface is null) return null;
        var key = (typeface.FamilyName, (int)typeface.FontWeight, (int)typeface.FontWidth, (int)typeface.FontSlant);
        lock (DesignedRatios)
        {
            if (!DesignedRatios.TryGetValue(key, out var ratios))
                DesignedRatios[key] = ratios = ReadDesignedVerticalRatios(typeface);
            return ratios;
        }
    }

    private static VerticalRatios? ReadDesignedVerticalRatios(SKTypeface typeface)
    {
        const uint hhea = (uint)('h' << 24 | 'h' << 16 | 'e' << 8 | 'a');
        const uint head = (uint)('h' << 24 | 'e' << 16 | 'a' << 8 | 'd');
        if (typeface.GetTableSize(hhea) < 10 || typeface.GetTableSize(head) < 20) return null;
        var hheaTable = typeface.GetTableData(hhea);
        var headTable = typeface.GetTableData(head);
        if (hheaTable is null || headTable is null || hheaTable.Length < 10 || headTable.Length < 20)
            return null;
        var unitsPerEm = headTable[18] << 8 | headTable[19];
        if (unitsPerEm <= 0) return null;
        var ascender = (short)(hheaTable[4] << 8 | hheaTable[5]);
        var descender = (short)(hheaTable[6] << 8 | hheaTable[7]);
        return new VerticalRatios(ascender / (float)unitsPerEm, -descender / (float)unitsPerEm);
    }

    /// <summary>
    /// CSS 2.1 §10.8.1 half-leading: within a text box of the given line-height, the font's own
    /// ascent+descent is centred, splitting the extra "leading" evenly above and below. Returns
    /// the distance from the top of that box down to the baseline — i.e. the value inline layout
    /// needs to align this box against a shared line baseline.
    /// </summary>
    public static float ComputeAscent(SKFont font, float lineHeight)
    {
        // No em box (§15.7): the half-leading rule splits a stated line-height evenly, with no
        // font box to bias it (see HasNoEm — Skia's zero-size metrics are its 1px floor).
        if (HasNoEm(font)) return lineHeight / 2f;
        var (ascent, descent) = LayoutVerticalMetrics(font);
        // The odd pixel of an uneven split goes below the baseline, so the baseline stays on the
        // pixel grid of the line box's own top.
        return ascent + MathF.Floor((lineHeight - (ascent + descent)) / 2f);
    }

    /// <summary>The runs small caps draw a text in (§15.6): capitals and everything else as they
    /// are, lowercase letters as capitals of <see cref="SmallCapsFont"/>.</summary>
    internal static IEnumerable<(string Run, bool Lower)> SmallCapsRuns(string text)
    {
        for (int start = 0, end; start < text.Length; start = end)
        {
            var lower = char.IsLower(text[start]);
            for (end = start + 1; end < text.Length && char.IsLower(text[end]) == lower;) end++;
            var run = text[start..end];
            yield return (lower ? run.ToUpperInvariant() : run, lower);
        }
    }

    /// <summary>The font synthesized small capitals are drawn in: 0.75 of the size, rasterized like
    /// <paramref name="font"/>.</summary>
    internal static SKFont SmallCapsFont(SKFont font) => new(font.Typeface, font.Size * 0.75f)
    {
        Edging = font.Edging, Subpixel = font.Subpixel, Hinting = font.Hinting, Embolden = font.Embolden,
        LinearMetrics = font.LinearMetrics, BaselineSnap = font.BaselineSnap, ForceAutoHinting = font.ForceAutoHinting,
    };

    /// <summary>
    /// Truncates text to fit within maxWidth, appending "…" if truncated.
    /// Returns the truncated string and its measured width.
    /// </summary>
    public static (string Text, float Width) TruncateWithEllipsis(string text, float maxWidth, SKFont font)
    {
        var fullWidth = font.MeasureText(text);
        if (fullWidth <= maxWidth) return (text, fullWidth);

        var ellipsis = "\u2026"; // …
        var ellipsisW = font.MeasureText(ellipsis);
        var available = maxWidth - ellipsisW;
        if (available <= 0) return (ellipsis, ellipsisW);

        // Binary search for the longest prefix that fits
        int lo = 0, hi = text.Length;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            if (font.MeasureText(text[..mid]) <= available) lo = mid;
            else hi = mid - 1;
        }
        var truncated = text[..lo] + ellipsis;
        return (truncated, font.MeasureText(truncated));
    }

    // -------------------------------------------------------------------------
    // white-space modes
    // -------------------------------------------------------------------------

    /// <summary>Collapse whitespace and word-wrap at maxWidth (normal / nowrap).</summary>
    /// <summary>
    /// The advance a wrapped line takes on the page: CSS 2.1 §16.4 'letter-spacing' and
    /// 'word-spacing' widen the run the painter draws, so line breaking must fit the spaced width.
    /// Fitting the bare glyph advances let a run with 'word-spacing: 3em' hold three Ahem
    /// glyphs where two fill the box (border-001-ref). Unspaced text keeps the plain run measure.
    /// </summary>
    internal static float MeasureLaidOut(string text, SKFont font, LayoutNode? node)
    {
        if (node is null) return MeasureRun(text, font, node);
        var (ls, ws) = SpacingOf(node);
        return ls == 0f && ws == 0f && !Drawer.IsSmallCaps(node)
            ? MeasureRun(text, font, node)
            : MeasureWithSpacing(text, font, ls, ws, node: node);
    }

    /// <summary>The float noise a box width picks up on its way through an <c>SKRect</c>
    /// (Right - Left): a column sized to a line's exact max-content width read back a few
    /// millionths narrower, and the painter then wrapped the line the layout kept whole
    /// (table-height-algorithm-017's 20pt "Filler Text"). Far below any glyph advance.</summary>
    internal const float WrapSlack = 0.001f;

    private static List<TextLine> WrapCollapsed(string text, float maxWidth, SKFont font, float lineHeight,
        IReadOnlyList<float>? lineWidths = null, LayoutNode? node = null)
    {
        var lines = new List<TextLine>();
        var ascent = ComputeAscent(font, lineHeight);

        // Fast path: text already fits — return it verbatim so that leading/trailing
        // spaces (significant in inline runs like " and ") are preserved.
        if (MeasureLaidOut(text, font, node) <= LineWidthAt(lineWidths, 0, maxWidth) + WrapSlack)
        {
            var (nh, na) = NormalLineMetrics(text, font, lineHeight, node);
            lines.Add(new TextLine(text, MeasureLaidOut(text, font, node), nh, na));
            return lines;
        }

        var words = text.TrimCss().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var sb = new System.Text.StringBuilder();
        // Each line is measured against ITS OWN width: beside a float the available width changes
        // from line to line, so a single maxWidth would wrap the whole paragraph to the narrow
        // band even below the float's bottom edge.
        var limit = LineWidthAt(lineWidths, 0, maxWidth);

        foreach (var word in words)
        {
            var candidate = sb.Length == 0 ? word : sb + " " + word;
            if (MeasureLaidOut(candidate, font, node) > limit + WrapSlack && sb.Length > 0)
            {
                var lineText = sb.ToString();
                var (nh, na) = NormalLineMetrics(lineText, font, lineHeight, node);
                lines.Add(new TextLine(lineText, MeasureLaidOut(lineText, font, node), nh, na));
                limit = LineWidthAt(lineWidths, lines.Count, maxWidth);
                sb.Clear();
                sb.Append(word);
            }
            else
            {
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(word);
            }
        }

        if (sb.Length > 0)
        {
            var lineText = sb.ToString();
            var (nh, na) = NormalLineMetrics(lineText, font, lineHeight, node);
            lines.Add(new TextLine(lineText, MeasureLaidOut(lineText, font, node), nh, na));
        }

        return lines;
    }

    /// <summary>The lines preserved newlines make of a block's text (§16.6). A newline that ends
    /// the block ends its last line; no line box follows it (§9.4.2: a line box without text,
    /// preserved white space or inline content does not exist), so "a\n" is one line. A text
    /// control's value does show the empty line after its last newline.</summary>
    private static string[] PreservedLines(string text, LayoutNode? node)
    {
        var lines = text.Split('\n');
        return lines.Length > 1 && lines[^1].Length == 0 && node?.TagName is not (null or "TEXTAREA")
            ? lines[..^1]
            : lines;
    }

    /// <summary>Preserve whitespace and newlines; optionally wrap long lines (pre / pre-wrap).</summary>
    private static List<TextLine> SplitPreserved(string text, SKFont font, bool wrap, float maxWidth = float.MaxValue,
        float lineHeight = -1f, LayoutNode? node = null)
    {
        var lines = new List<TextLine>();
        // Negative means "caller did not say"; a line-height of exactly 0 is a real value
        // ('line-height: 0' collapses the line box) and must not be replaced.
        if (lineHeight < 0f) lineHeight = font.Size * 1.4f;
        var ascent = ComputeAscent(font, lineHeight);

        foreach (var raw in PreservedLines(text, node))
        {
            var rawW = MeasureLaidOut(raw, font, node);
            if (!wrap || rawW <= maxWidth)
            {
                var (nh, na) = NormalLineMetrics(raw, font, lineHeight, node);
                lines.Add(new TextLine(raw, rawW, nh, na));
            }
            else
            {
                // pre-wrap breaks only after spaces (§16.6), never inside a word, and the spaces
                // at the break hang off the line end: they never push the next word down. Breaking
                // per character split "XX  XX" mid-word (white-space-processing-052).
                var line = new System.Text.StringBuilder();
                var i = 0;
                while (i < raw.Length)
                {
                    var wordEnd = i;
                    while (wordEnd < raw.Length && raw[wordEnd] != ' ') wordEnd++;
                    var spaceEnd = wordEnd;
                    while (spaceEnd < raw.Length && raw[spaceEnd] == ' ') spaceEnd++;
                    var word = raw[i..wordEnd];
                    if (line.Length > 0 && word.Length > 0 && MeasureLaidOut(line + word, font, node) > maxWidth)
                    {
                        var seg = line.ToString();
                        var (nh, na) = NormalLineMetrics(seg, font, lineHeight, node);
                        lines.Add(new TextLine(seg, MeasureLaidOut(seg.TrimEnd(' '), font, node), nh, na));
                        line.Clear();
                    }
                    line.Append(raw, i, spaceEnd - i);
                    i = spaceEnd;
                }
                var last = line.ToString();
                var (lnh, lna) = NormalLineMetrics(last, font, lineHeight, node);
                lines.Add(new TextLine(last, MeasureLaidOut(last.TrimEnd(' '), font, node), lnh, lna));
            }
        }

        return lines;
    }

    /// <summary>Collapse spaces but preserve newlines; word-wrap at maxWidth (pre-line).</summary>
    private static List<TextLine> SplitPreLine(string text, float maxWidth, SKFont font, float lineHeight, LayoutNode? node = null)
    {
        var lines = new List<TextLine>();
        foreach (var rawLine in PreservedLines(text, node))
            lines.AddRange(WrapCollapsed(rawLine, maxWidth, font, lineHeight, node: node));
        return lines;
    }
}
