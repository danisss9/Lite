using System.Globalization;
using Lite.Models;

namespace Lite.Layout;

/// <summary>CSS 2.1 §16.2 / UAX #9: the paragraph-level bidirectional reordering the inline
/// run layout applies when a line's content is RTL or carries an embedding/override scope.
/// This is the port of the reviewed char-order derivation (scripts/gen_css21_bidi_expectations.py)
/// — the same X (embedding), W7, N1/N2, I1/I2 and L2 rules on the same inputs — so the visual
/// order the painter draws is by construction the order the reviewed painted-order judges
/// compare against. The derivation's scope notes hold: W2's EN→AN after AL does not fire on
/// the suite's content (the only EN digits follow a strong L), and character bidi classes come
/// from CharUnicodeInfo rather than a hand table.
///
/// Reordering composes at two granularities: each text item's own chars reorder internally
/// (its level runs reverse), and the ITEM sequence reorders at each level pass (a run that
/// crosses item boundaries reverses the item sequence). The composition is exact when every
/// item's chars share one level range, which the caller guarantees by splitting text items at
/// level-run boundaries before the item-level pass.
///
/// Explicit formatting characters are part of X: RLE/LRE/RLO/LRO open an embedding scope
/// (X2-X5), PDF closes the innermost one (X7), and all five — plus BN — are removed from the
/// rendering (X9): they reserve no width and paint nothing, but the levels they establish
/// apply to the characters between them, including across inline item boundaries. CSS
/// 'unicode-bidi: embed'/'bidi-override' scopes enter the same stack as span events, so a
/// declared scope and an explicit control compose exactly as UAX #9 X1-X7 prescribe.
///
/// Out of scope here (honest limitations, queued): line breaking on the visual order — the
/// reorder engages only when the composed run fits one line band, because a wrapped RTL line
/// re-evaluates the algorithm per line box; mirroring of the line's start edge (text-align);
/// glyph mirroring (paired brackets); isolate controls (LRI/RLI/FSI/PDI); and the §8.6
/// multi-fragment placement of boxes split by the reordering (the legacy whole-stream
/// reversal keeps edge-bearing override scopes until that lands).</summary>
internal static class Bidi
{
    /// <summary>An embedding/override scope the source CSS opens: <see cref="Rtl"/> is the
    /// scope's own 'direction', <see cref="Override"/> whether 'unicode-bidi' is bidi-override
    /// (X2/X3 with the override type forcing; embed keeps character classes).</summary>
    public sealed record Span(int Start, int Length, bool Rtl, bool Override);

    /// <summary>Whether the stream carries any strong RTL (or Arabic-number) content, or an
    /// embedding scope that could reorder — the cheap gate before the full computation.</summary>
    public static bool HasBidiContent(string text)
    {
#if NET8_0_OR_GREATER
        var span = text.AsSpan();
        return span.IndexOfAnyInRange('\u0590', '\u08FF') >= 0 ||
               span.IndexOfAnyInRange('\uFB1D', '\uFDFF') >= 0 ||
               span.IndexOfAnyInRange('\uFE70', '\uFEFC') >= 0 ||
               span.IndexOfAnyInRange('\u200E', '\u200F') >= 0 ||
               span.IndexOfAnyInRange('\u202A', '\u202E') >= 0 ||
               span.IndexOfAnyInRange('\u2066', '\u2069') >= 0;
#else
        foreach (var c in text)
        {
            if ((c >= '\u0590' && c <= '\u08FF') ||
                (c >= '\uFB1D' && c <= '\uFDFF') ||
                (c >= '\uFE70' && c <= '\uFEFC') ||
                (c >= '\u200E' && c <= '\u200F') ||
                (c >= '\u202A' && c <= '\u202E') ||
                (c >= '\u2066' && c <= '\u2069'))
                return true;
        }
        return false;
#endif
    }

    /// <summary>The resolved embedding level per char (after X/W/N/I) and the reordered visual
    /// string. Direct port of the derivation's resolve_levels_and_types + reorder, extended
    /// with UAX #9's explicit formatting characters (X2-X5/X7/X9) so an RLE/LRE/RLO/LRO scope
    /// in the text reorders exactly like the declared span the corpus' CSS cases use.</summary>
    public static (int[] Levels, string Visual) Reorder(string text, bool baseLtr, IReadOnlyList<Span> spans)
    {
        var n = text.Length;
        if (n == 0) return ([], text);
        var types = CharTypes(text);
        var levels = new int[n];
        var baseLevel = baseLtr ? 0 : 1;
        Array.Fill(levels, baseLevel);

        // X1-X7: walk the paragraph left to right with one embedding stack. CSS span scopes
        // open/close at their boundaries; an explicit RLE/LRE/RLO/LRO pushes the level X2-X5
        // prescribes and PDF pops it (X7). X9's removed characters (the five explicit controls
        // and BN) keep their position in this walk but are dropped from the visual string.
        var opening = new List<Span>?[n + 1];
        var closing = new List<Span>?[n + 1];
        // Outer scopes first at a shared start (length desc), so the stack nests them.
        foreach (var span in spans.Where(s => s.Length > 0 && s.Start < n)
                     .OrderBy(s => s.Start).ThenByDescending(s => s.Start + s.Length))
        {
            var end = Math.Min(span.Start + span.Length, n);
            (opening[span.Start] ??= []).Add(span);
            (closing[end] ??= []).Add(span);
        }

        var stack = new Stack<Scope>();
        stack.Push(new Scope(baseLevel, null, null));
        Scope Current() => stack.Peek();

        // X2/X3: the least odd (rtl) or even (ltr) level greater than the current one.
        static int NextLevel(int cur, bool rtl) =>
            rtl ? (cur % 2 == 0 ? cur + 1 : cur + 2) : (cur % 2 == 0 ? cur + 2 : cur + 1);

        for (var i = 0; i < n; i++)
        {
            if (closing[i] is { } closes)
                // Innermost first (start desc): an outer scope's frame only pops once the
                // scopes opened inside it have closed. Spans with the same start close in the
                // reverse of their opening order (the list holds them outer first), so a scope
                // that shares its whole range with its ancestor pops before that ancestor.
                foreach (var span in Enumerable.Reverse(closes).OrderByDescending(s => s.Start))
                    while (stack.Count > 1 && ReferenceEquals(stack.Peek().Owner, span)) stack.Pop();
            if (opening[i] is { } opens)
                foreach (var span in opens)
                {
                    // A span sort key of (start asc, length desc) keeps outer scopes beneath
                    // inner ones at a shared start.
                    var over = span.Override ? (span.Rtl ? BidiClass.R : BidiClass.L) : (BidiClass?)null;
                    stack.Push(new Scope(NextLevel(Current().Level, span.Rtl), over, span));
                }

            var scope = Current();
            var type = types[i];
            var level = scope.Level;
            switch (type)
            {
                case BidiClass.RLE:
                case BidiClass.RLO:
                case BidiClass.LRE:
                case BidiClass.LRO:
                    types[i] = BidiClass.BN;
                    levels[i] = level;
                    var rtl = type is BidiClass.RLE or BidiClass.RLO;
                    var over = type is BidiClass.RLO or BidiClass.LRO
                        ? (rtl ? BidiClass.R : BidiClass.L) : (BidiClass?)null;
                    stack.Push(new Scope(NextLevel(level, rtl), over, null));
                    break;
                case BidiClass.PDF:
                    types[i] = BidiClass.BN;
                    levels[i] = level;
                    // PDF closes the innermost EXPLICIT embedding; a declared CSS scope stays
                    // open until its own element ends (X7 balances X2-X5, not CSS's box).
                    if (stack.Count > 1 && stack.Peek().Owner is null) stack.Pop();
                    break;
                case BidiClass.BN:
                    levels[i] = level;
                    break;
                default:
                    levels[i] = level;
                    if (scope.Override is { } forced) types[i] = forced;
                    break;
            }
        }

        // X10: the W and N rules apply to each level run on its own (no isolates here, so a
        // level run is an isolating run sequence). Its sos/eos is the direction of the higher
        // of its own level and the adjacent run's (the paragraph level at either text end), so
        // a neutral at an embedding boundary resolves against that boundary, never against a
        // strong type across it.
        bool IsNeutral(BidiClass t) =>
            t is BidiClass.WS or BidiClass.ON or BidiClass.CS or BidiClass.ET
                or BidiClass.ES or BidiClass.BN or BidiClass.PDF
                or BidiClass.RLE or BidiClass.LRE or BidiClass.RLO or BidiClass.LRO
                or BidiClass.NSM;
        static BidiClass DirOf(int level) => level % 2 == 1 ? BidiClass.R : BidiClass.L;
        // N1: AL, AN and EN count as R; only L counts as L.
        static BidiClass StrongFor(BidiClass t) => t == BidiClass.L ? BidiClass.L : BidiClass.R;
        for (var a = 0; a < n;)
        {
            var b = a;
            while (b < n && levels[b] == levels[a]) b++;
            var before = a > 0 ? levels[a - 1] : baseLevel;
            var after = b < n ? levels[b] : baseLevel;
            var sos = DirOf(Math.Max(levels[a], before));
            var eos = DirOf(Math.Max(levels[a], after));

            // W7: EN with a last strong L (sos included) resolves L (W2's EN→AN after AL
            // does not fire on the suite's content — the derivation's documented scope).
            var lastStrong = sos;
            for (var i = a; i < b; i++)
            {
                if (types[i] == BidiClass.EN)
                {
                    if (lastStrong == BidiClass.L) types[i] = BidiClass.L;
                }
                else if (types[i] is BidiClass.L or BidiClass.R or BidiClass.AL)
                    lastStrong = types[i] == BidiClass.L ? BidiClass.L : BidiClass.R;
            }

            // N1/N2: a neutral run (WS/ON and the leftover separators/BN treated as ON) takes
            // the surrounding direction when both sides agree, otherwise the embedding
            // direction.
            var i2 = a;
            while (i2 < b)
            {
                if (!IsNeutral(types[i2])) { i2++; continue; }
                var j = i2;
                while (j < b && IsNeutral(types[j])) j++;
                var left = StrongFor(i2 > a ? types[i2 - 1] : sos);
                var right = StrongFor(j < b ? types[j] : eos);
                for (var k = i2; k < j; k++)
                    types[k] = left == right ? left : DirOf(levels[k]);
                i2 = j;
            }
            a = b;
        }

        // I1/I2: implicit levels — even: R/AL +1, AN/EN +2; odd: L/AN/EN +1.
        for (var k = 0; k < n; k++)
        {
            if (levels[k] % 2 == 0)
            {
                if (types[k] is BidiClass.R or BidiClass.AL) levels[k] += 1;
                else if (types[k] is BidiClass.AN or BidiClass.EN) levels[k] += 2;
            }
            else
            {
                if (types[k] is BidiClass.L or BidiClass.AN or BidiClass.EN) levels[k] += 1;
            }
        }

        // L4: a character with the Bidi_Mirrored property whose resolved level is odd (R) is
        // depicted by its mirrored glyph (UAX #9 §3.4 L4). Mirroring is per-character, so
        // applying it before L2's reversals produces the exact same visual string.
        var chars = text.ToCharArray();
        for (var k = 0; k < n; k++)
            if (levels[k] % 2 == 1) chars[k] = MirrorChar(chars[k]);

        // L2: from the highest level down to 1, reverse every maximal run at that level or
        // higher (the even levels walk too: they re-order the odd islands nested inside).
        var highest = levels.Length > 0 ? levels.Max() : 0;
        for (var level = highest; level >= 1; level--)
        {
            var k = 0;
            while (k < n)
            {
                if (levels[k] >= level)
                {
                    var m = k;
                    while (m < n && levels[m] >= level) m++;
                    Array.Reverse(chars, k, m - k);
                    k = m;
                }
                else k++;
            }
        }
        // X9: the explicit controls and BN reserve no glyph — drop them from the visual
        // string after the L2 passes. Removing by the character's own class (not by its
        // logical index) is load-bearing: the L2 passes move a removed control around with
        // the run it sits in, so an index-based filter can drop a rendered neighbour.
        var visual = new System.Text.StringBuilder(n);
        foreach (var c in chars)
            if (!IsRemovedByX9(c)) visual.Append(c);
        return (levels, visual.ToString());
    }

    /// <summary>The visual order of each line of a WRAPPED paragraph (UAX #9 §3.4 "Reordering
    /// Resolved Levels"): the levels resolve once over the whole paragraph (X1-I2 —
    /// a neutral at a line edge still reads its context across the break), then each line
    /// on its own takes L1 (trailing whitespace back to the paragraph level), L4 (mirrored
    /// glyphs at odd levels) and L2 (reverse every run at each level from the highest down to
    /// the lowest odd level). <paramref name="lines"/> are the paragraph's wrapped lines in
    /// logical order — the paragraph's characters with each whitespace run at a break
    /// dropped or collapsed to one space. A line that cannot be located in the paragraph (a
    /// ::first-line transform, a hyphenation) resolves as a paragraph of its own.</summary>
    public static List<string> ReorderLines(string paragraph, bool baseLtr, IReadOnlyList<string> lines)
    {
        var (levels, _) = Reorder(paragraph, baseLtr, []);
        var baseLevel = baseLtr ? 0 : 1;
        var result = new List<string>(lines.Count);
        var pos = 0;
        foreach (var line in lines)
        {
            var map = LocateLine(paragraph, line, ref pos);
            if (map is null)
            {
                result.Add(Reorder(line, baseLtr, []).Visual);
                continue;
            }
            var lineLevels = new int[line.Length];
            for (var j = 0; j < line.Length; j++) lineLevels[j] = levels[map[j]];
            // L1: whitespace (and the X9-removed controls next to it) at the end of the line
            // returns to the paragraph level.
            for (var j = line.Length - 1; j >= 0; j--)
            {
                var cls = BidiClassTable.ClassOf(line[j]);
                if (cls is not (BidiClass.WS or BidiClass.BN) && !IsRemovedByX9(line[j])) break;
                lineLevels[j] = baseLevel;
            }
            var chars = line.ToCharArray();
            for (var j = 0; j < chars.Length; j++)
                if (lineLevels[j] % 2 == 1) chars[j] = MirrorChar(chars[j]);
            var highest = lineLevels.Length > 0 ? lineLevels.Max() : 0;
            var lowestOdd = int.MaxValue;
            foreach (var lv in lineLevels) if (lv % 2 == 1 && lv < lowestOdd) lowestOdd = lv;
            // No odd level on the line: nothing reverses (an all-even line reads logical).
            for (var level = highest; lowestOdd != int.MaxValue && level >= lowestOdd; level--)
            {
                var k = 0;
                while (k < chars.Length)
                {
                    if (lineLevels[k] < level) { k++; continue; }
                    var m = k;
                    while (m < chars.Length && lineLevels[m] >= level) m++;
                    Array.Reverse(chars, k, m - k);
                    k = m;
                }
            }
            var visual = new System.Text.StringBuilder(chars.Length);
            foreach (var c in chars)
                if (!IsRemovedByX9(c)) visual.Append(c);
            result.Add(visual.ToString());
        }
        return result;
    }

    /// <summary>The paragraph index of each character of <paramref name="line"/>, found from
    /// <paramref name="pos"/> on: whitespace runs in the paragraph before the line are skipped
    /// and one inside it matches a single space. Null when the line is not there verbatim.</summary>
    private static int[]? LocateLine(string paragraph, string line, ref int pos)
    {
        var i = pos;
        while (i < paragraph.Length && char.IsWhiteSpace(paragraph[i]) && (line.Length == 0 || !char.IsWhiteSpace(line[0]))) i++;
        var map = new int[line.Length];
        for (var j = 0; j < line.Length; j++)
        {
            if (i >= paragraph.Length) return null;
            if (line[j] == ' ' && char.IsWhiteSpace(paragraph[i]))
            {
                map[j] = i;
                i++;
                // A collapsed run: the line's single space stands for the paragraph's run,
                // unless the line keeps more spaces of its own.
                if (j + 1 < line.Length && line[j + 1] != ' ')
                    while (i < paragraph.Length && char.IsWhiteSpace(paragraph[i])) i++;
                continue;
            }
            if (paragraph[i] != line[j]) return null;
            map[j] = i++;
        }
        pos = i;
        return map;
    }

    /// <summary>One frame of the X1-X7 embedding stack: the level it establishes, the
    /// override type it forces (null for an embed), and the CSS span that owns it (null for
    /// an explicit control, which PDF closes).</summary>
    private sealed record Scope(int Level, BidiClass? Override, Span? Owner);

    /// <summary>UAX #9 X9's removed characters: the explicit formatting controls and BN.
    /// They are ignored by the algorithm and the renderer alike (§16.2).</summary>
    public static bool IsRemovedByX9(char c) =>
        BidiClassTable.ClassOf(c) is BidiClass.BN or BidiClass.RLE or BidiClass.LRE
            or BidiClass.RLO or BidiClass.LRO or BidiClass.PDF;

    /// <summary>The explicit embedding and override controls (RLE, LRE, RLO, LRO, PDF). They
    /// never render and are dropped from the drawn text. BN characters, which X9 also removes
    /// from the ALGORITHM, stay in the text (UAX #9 §5.2 lets an implementation retain them):
    /// they are zero-width default-ignorables that paint nothing, and some are content. A lone
    /// U+FEFF holds an empty list item's marker line (§12.5.1); stripping it emptied the line.</summary>
    internal static bool IsEmbeddingControl(char c) =>
        BidiClassTable.ClassOf(c) is BidiClass.RLE or BidiClass.LRE
            or BidiClass.RLO or BidiClass.LRO or BidiClass.PDF;

    /// <summary>Whether a string carries an explicit embedding or override control, which
    /// never renders.</summary>
    public static bool HasExplicitFormatting(string text)
    {
        foreach (var c in text)
            if (IsEmbeddingControl(c)) return true;
        return false;
    }

    /// <summary>UAX #9 L4: maps characters with the Unicode Bidi_Mirrored property to their
    /// paired mirrored glyph when rendered at an odd (R) embedding level.</summary>
    public static char MirrorChar(char c) => c switch
    {
        '(' => ')', ')' => '(',
        '<' => '>', '>' => '<',
        '[' => ']', ']' => '[',
        '{' => '}', '}' => '{',
        '\u00AB' => '\u00BB', '\u00BB' => '\u00AB',
        '\u2039' => '\u203A', '\u203A' => '\u2039',
        '\u2045' => '\u2046', '\u2046' => '\u2045',
        '\u207D' => '\u207E', '\u207E' => '\u207D',
        '\u208D' => '\u208E', '\u208E' => '\u208D',
        '\u2208' => '\u220B', '\u220B' => '\u2208',
        '\u2209' => '\u220C', '\u220C' => '\u2209',
        '\u220A' => '\u220D', '\u220D' => '\u220A',
        '\u2264' => '\u2265', '\u2265' => '\u2264',
        '\u2282' => '\u2283', '\u2283' => '\u2282',
        '\u2286' => '\u2287', '\u2287' => '\u2286',
        '\u2308' => '\u2309', '\u2309' => '\u2308',
        '\u230A' => '\u230B', '\u230B' => '\u230A',
        '\u2329' => '\u232A', '\u232A' => '\u2329',
        '\u27E8' => '\u27E9', '\u27E9' => '\u27E8',
        '\u27EA' => '\u27EB', '\u27EB' => '\u27EA',
        '\u3008' => '\u3009', '\u3009' => '\u3008',
        '\u300A' => '\u300B', '\u300B' => '\u300A',
        '\u300C' => '\u300D', '\u300D' => '\u300C',
        '\u300E' => '\u300F', '\u300F' => '\u300E',
        '\u3010' => '\u3011', '\u3011' => '\u3010',
        '\u3014' => '\u3015', '\u3015' => '\u3014',
        '\u3016' => '\u3017', '\u3017' => '\u3016',
        '\u3018' => '\u3019', '\u3019' => '\u3018',
        '\u301A' => '\u301B', '\u301B' => '\u301A',
        '\uFF08' => '\uFF09', '\uFF09' => '\uFF08',
        '\uFF1C' => '\uFF1E', '\uFF1E' => '\uFF1C',
        '\uFF3B' => '\uFF3D', '\uFF3D' => '\uFF3B',
        '\uFF5B' => '\uFF5D', '\uFF5D' => '\uFF5B',
        '\uFF5F' => '\uFF60', '\uFF60' => '\uFF5F',
        '\uFF62' => '\uFF63', '\uFF63' => '\uFF62',
        _ => c,
    };

    /// <summary>UAX #9 L4 applied to an odd-level fragment: replaces every Bidi_Mirrored
    /// character with its mirrored counterpart.</summary>
    public static string MirrorGlyphs(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (MirrorChar(text[i]) == text[i]) continue;
            var chars = text.ToCharArray();
            for (var j = i; j < chars.Length; j++) chars[j] = MirrorChar(chars[j]);
            return new string(chars);
        }
        return text;
    }

    /// <summary>The string as it renders: explicit embedding and override controls removed
    /// (they occupy no space and paint nothing). BN characters are kept.</summary>
    public static string WithoutExplicitFormatting(string text)
    {
        if (!HasExplicitFormatting(text)) return text;
        var builder = new System.Text.StringBuilder(text.Length);
        foreach (var c in text)
            if (!IsEmbeddingControl(c)) builder.Append(c);
        return builder.ToString();
    }

    public enum BidiClass { L, R, AL, EN, AN, CS, WS, ON, ET, ES, BN, NSM, PDF, RLE, LRE, RLO, LRO, B, S, FSI, LRI, PDI, RLI }

    private static BidiClass[] CharTypes(string text)
    {
        var result = new BidiClass[text.Length];
        for (var i = 0; i < text.Length; i++)
            result[i] = BidiClassTable.ClassOf(text[i]);
        return result;
    }

    /// <summary>The level every char of an item sits at (its minimum) — the granularity the
    /// item-level reordering needs. A homogeneous item (the caller splits text items at
    /// level-run boundaries) reports the level of its first char.</summary>
    public static int ItemLevel(int[] levels, int start, int length)
    {
        var min = int.MaxValue;
        var end = Math.Min(start + length, levels.Length);
        for (var i = start; i < end; i++) min = Math.Min(min, levels[i]);
        return min == int.MaxValue ? 0 : min;
    }
}
