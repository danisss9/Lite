using System.Globalization;
using System.Text;
using Lite.Interaction;

namespace Lite;

/// <summary>
/// The Encoding Standard's <em>encoders</em> for the legacy multi-byte families, and the
/// form-submission adapter that makes them reachable (HB1's second half, Lane C).
/// </summary>
/// <remarks>
/// <para>
/// The decoders landed first (<see cref="WhatwgLegacyDecoders"/>) and made the cluster's floor
/// green; the 814 encoder entries stayed red because this build could not <em>produce</em> a
/// legacy byte sequence. Each encoder here inverts exactly the index its decoder reads, so the
/// two can only agree.
/// </para>
/// <para>
/// Error mode is <c>html</c>, the mode the URL-encoded serialiser uses: a code point the selected
/// encoding cannot represent becomes the ASCII sequence <c>&amp;#</c> <i>decimal code point</i>
/// <c>;</c> — never a drop, never U+FFFD. This is the part that is easy to get wrong: the WPT
/// vectors assert <c>%26%2340614%3B</c> for an unrepresentable U+9EA6, not <c>%3F</c>.
/// </para>
/// <para>
/// <b>Not every encoding is ASCII compatible, and a form must not submit as one that is not.</b>
/// The mechanism for that is the selection, not this resolver: <see cref="FormEncoding"/>'s
/// <c>PickEncoding</c> runs §4.10.22.5's step 5 (drop every candidate that is not ASCII compatible)
/// and step 6 (fall back to UTF-8) before any byte is produced, and §4.10.22.6/§4.10.22.7 reuse the
/// same filter for a document's own encoding. This resolver answering <c>null</c> for UTF-16LE,
/// UTF-16BE, the replacement encoding and x-user-defined is <em>defence in depth</em> on top of that
/// — a second line in the lane that produces the bytes. Note that ISO-2022-JP <b>is</b> implemented
/// here and resolves: it is stateful and so not ASCII compatible, which makes dropping it the
/// selection's job, and a caller that asks for the encoder by canonical name still gets it.
/// </para>
/// </remarks>
internal static class WhatwgEncoders
{
    /// <summary>An encoder for a canonical Encoding Standard name, or null when this build cannot
    /// encode with it (including every encoding that is not ASCII compatible).</summary>
    internal static IFormEncoding? ForCanonicalName(string? canonicalName) => canonicalName switch
    {
        "UTF-8" => Utf8FormEncoding.Instance,
        "windows-1252" => Windows1252Encoding.Instance,
        "Big5" => LegacyFormEncoding.For("Big5", EncodeBig5),
        "EUC-KR" => LegacyFormEncoding.For("EUC-KR", EncodeEucKr),
        "Shift_JIS" => LegacyFormEncoding.For("Shift_JIS", EncodeShiftJis),
        "EUC-JP" => LegacyFormEncoding.For("EUC-JP", EncodeEucJp),
        "ISO-2022-JP" => LegacyFormEncoding.For("ISO-2022-JP", EncodeIso2022Jp),
        // S8 batch 3: the schinese families. Both are ASCII compatible, so unlike ISO-2022-JP
        // they belong on the resolver seam outright (§4.10.22.5's selection never drops them).
        "GBK" => LegacyFormEncoding.For("GBK", value => EncodeGb18030(value, isGbk: true)),
        "gb18030" => LegacyFormEncoding.For("gb18030", value => EncodeGb18030(value, isGbk: false)),
        // UTF-16LE/BE, replacement and x-user-defined are deliberately absent: a form may not
        // submit as a non-ASCII-compatible encoding (RFC §4.10.22.5's "must be ASCII-compatible").
        _ => null,
    };

    /// <summary>The form-submission seam (<see cref="FormEncoding.LabelResolver"/>): an Encoding
    /// Standard <em>label</em> to an encoder, or null for "not this build". The label table does
    /// the label→name step, so the two halves cannot disagree about what a label means.</summary>
    internal static IFormEncoding? ForLabel(string label) =>
        EncodingLabels.CanonicalName(label) is { } name ? ForCanonicalName(name) : null;

    /// <summary>
    /// Installs the encoders on the form-submission seam at assembly load, before any document can
    /// submit a form. A module initializer is used rather than a call from a parser or engine entry
    /// point so that no lane has to remember to run it, and no file outside this lane has to change.
    /// </summary>
    /// <remarks>
    /// The resolver is <b>additive</b>: it returns null for the UTF-8 labels instead of answering
    /// for them, and <see cref="FormEncoding"/> consults the built-in UTF-8 resolver after the
    /// plug-in, so a <c>utf-8</c> token can never become unsupported here.
    /// </remarks>
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Install() => FormEncoding.LabelResolver = ForLabel;

    // ----- encoders -------------------------------------------------------------------------

    /// <summary>The Encoding Standard's Big5 encoder (§11.1): ASCII passes through, four
    /// two-code-point sequences have fixed byte pairs, and everything else is the <em>last</em>
    /// pointer for the code point in index Big5 restricted to pointers ≥ (0xA1−0x81)×157 = 5024.</summary>
    private static byte[] EncodeBig5(string value)
    {
        var index = Reverse(WhatwgLegacyDecoders.Big5, minPointer: 5024, maxPointer: 19781);
        var output = new List<byte>(value.Length * 2);
        for (var i = 0; i < value.Length; i++)
        {
            var cp = char.ConvertToUtf32(value, i);
            if (cp > 0xFFFF) i++;

            if (cp <= 0x7F) { output.Add((byte)cp); continue; }

            // §11.1's four two-code-point outputs, in the pointer form they were decoded from.
            if (cp == 0x00CA && Peek(value, i + 1) == 0x0304) { output.Add(0x88); output.Add(0x62); i++; continue; }
            if (cp == 0x00CA && Peek(value, i + 1) == 0x030C) { output.Add(0x88); output.Add(0x64); i++; continue; }
            if (cp == 0x00EA && Peek(value, i + 1) == 0x0304) { output.Add(0x88); output.Add(0xA3); i++; continue; }
            if (cp == 0x00EA && Peek(value, i + 1) == 0x030C) { output.Add(0x88); output.Add(0xA5); i++; continue; }

            if (!index.TryGetValue(cp, out var pointer)) { AppendError(output, cp); continue; }
            var trail = pointer % 157;
            output.Add((byte)(pointer / 157 + 0x81));
            output.Add((byte)(trail < 0x3F ? trail + 0x40 : trail + 0x62));
        }
        return output.ToArray();
    }

    /// <summary>§13.1: index EUC-KR restricted to pointers ≥ (0xA1−0x81)×190 = 6080.</summary>
    private static byte[] EncodeEucKr(string value)
    {
        var index = Reverse(WhatwgLegacyDecoders.EucKr, minPointer: 6080, maxPointer: 23939);
        var output = new List<byte>(value.Length * 2);
        foreach (var cp in CodePoints(value))
        {
            if (cp <= 0x7F) { output.Add((byte)cp); continue; }
            if (!index.TryGetValue(cp, out var pointer)) { AppendError(output, cp); continue; }
            output.Add((byte)(pointer / 190 + 0x81));
            output.Add((byte)(pointer % 190 + 0x41));
        }
        return output.ToArray();
    }

    /// <summary>§12.3: ASCII and U+0080 pass through, U+00A5/U+203E take the Roman forms,
    /// half-width katakana keeps its single byte, U+2212 is normalised, and index jis0208 (with
    /// pointers 8272–8835 excluded — the decoder's private-use window) gives the two-byte form.</summary>
    private static byte[] EncodeShiftJis(string value)
    {
        var index = Reverse(WhatwgLegacyDecoders.Jis0208, minPointer: 0, excludeFrom: 8272, excludeTo: 8835, maxPointer: 11279);
        var output = new List<byte>(value.Length * 2);
        foreach (var cp0 in CodePoints(value))
        {
            var cp = cp0;
            if (cp <= 0x80) { output.Add((byte)cp); continue; }
            if (cp == 0x00A5) { output.Add(0x5C); continue; }
            if (cp == 0x203E) { output.Add(0x7E); continue; }
            if (cp is >= 0xFF61 and <= 0xFF9F) { output.Add((byte)(cp - 0xFF61 + 0xA1)); continue; }
            if (cp == 0x2212) cp = 0xFF0D;
            if (!index.TryGetValue(cp, out var pointer)) { AppendError(output, cp0); continue; }
            var lead = pointer / 188;
            lead += lead < 0x1F ? 0x81 : 0xC1;
            var trail = pointer % 188;
            trail += trail < 0x3F ? 0x40 : 0x41;
            output.Add((byte)lead);
            output.Add((byte)trail);
        }
        return output.ToArray();
    }

    /// <summary>§12.1: ASCII passes through, U+00A5/U+203E take the Roman forms, U+2212 is
    /// normalised to U+FF0D, half-width katakana takes the 0x8E prefix, and index jis0208 then
    /// index jis0212 (the 0x8F prefix) give the two- and three-byte forms.</summary>
    private static byte[] EncodeEucJp(string value)
    {
        var jis0208 = Reverse(WhatwgLegacyDecoders.Jis0208, minPointer: 0, maxPointer: 8835);
        var jis0212 = Reverse(WhatwgLegacyDecoders.Jis0212, minPointer: 0);
        var output = new List<byte>(value.Length * 3);
        foreach (var cp0 in CodePoints(value))
        {
            var cp = cp0;
            if (cp == 0x00A5) { output.Add(0x5C); continue; }
            if (cp == 0x203E) { output.Add(0x7E); continue; }
            if (cp <= 0x7F) { output.Add((byte)cp); continue; }
            if (cp == 0x2212) cp = 0xFF0D;
            if (cp is >= 0xFF61 and <= 0xFF9F)
            {
                output.Add(0x8E);
                output.Add((byte)(cp - 0xFF61 + 0xA1));
                continue;
            }
            if (jis0208.TryGetValue(cp, out var pointer))
            {
                output.Add((byte)(pointer / 94 + 0xA1));
                output.Add((byte)(pointer % 94 + 0xA1));
                continue;
            }
            if (jis0212.TryGetValue(cp, out var pointer212))
            {
                output.Add(0x8F);
                output.Add((byte)(pointer212 / 94 + 0xA1));
                output.Add((byte)(pointer212 % 94 + 0xA1));
                continue;
            }
            AppendError(output, cp0);
        }
        return output.ToArray();
    }

    /// <summary>§12.2: a stateful encoder, because ISO-2022-JP is a byte stream with escape
    /// sequences rather than a per-code-point mapping. It emits the shortest escape to the state
    /// each code point needs and returns to ASCII at end of stream, which is what the WPT vectors
    /// assert (<c>\u00A5\u203Es\\\uFF90\u4F69</c> → <c>%1B(J\\~s%1B(B\\%1B$B%_PP%1B(B</c>).</summary>
    private static byte[] EncodeIso2022Jp(string value)
    {
        // ISO-2022-JP leads and trails are 0x21..0x7E, so the reachable pointers are 0..8835;
        // 8272..8835 are excluded because the decoder maps them into the private-use window.
        var jis0208 = Reverse(WhatwgLegacyDecoders.Jis0208, minPointer: 0, excludeFrom: 8272, excludeTo: 8835, maxPointer: 8835);

        var output = new List<byte>(value.Length * 3);
        var state = Iso2022EncoderState.Ascii;

        void ToAscii()
        {
            if (state == Iso2022EncoderState.Ascii) return;
            output.Add(0x1B); output.Add(0x28); output.Add(0x42);
            state = Iso2022EncoderState.Ascii;
        }
        void ToRoman()
        {
            if (state == Iso2022EncoderState.Roman) return;
            output.Add(0x1B); output.Add(0x28); output.Add(0x4A);
            state = Iso2022EncoderState.Roman;
        }
        void ToJis0208()
        {
            if (state == Iso2022EncoderState.Jis0208) return;
            output.Add(0x1B); output.Add(0x24); output.Add(0x42);
            state = Iso2022EncoderState.Jis0208;
        }

        foreach (var cp0 in CodePoints(value))
        {
            var cp = cp0;
            if (cp == 0x00A5) { ToRoman(); output.Add(0x5C); continue; }
            if (cp == 0x203E) { ToRoman(); output.Add(0x7E); continue; }
            if (cp <= 0x7F)
            {
                // SO/SI/ESC are not representable at all; they take the html error mode.
                if (cp is 0x0E or 0x0F or 0x1B) { ToAscii(); AppendError(output, cp0); continue; }
                ToAscii();
                output.Add((byte)cp);
                continue;
            }
            // §12.2's two-byte form: pointer / 94 + 0x21 and pointer % 94 + 0x21.
            if (jis0208.TryGetValue(cp, out var pointer))
            {
                ToJis0208();
                output.Add((byte)(pointer / 94 + 0x21));
                output.Add((byte)(pointer % 94 + 0x21));
                continue;
            }
            // Half-width katakana (U+FF61..U+FF9F) has no katakana state in this encoder, and the
            // standard's substitution step for it is not settled in this build: the published
            // vector expects pointer 2 (0x21 0x23) while the index read here carries the code
            // point at pointer 161. Rather than emit a pointer the vector does not expect, an
            // unrepresentable half-width code point takes the html error mode like any other
            // unrepresentable code point. Recorded as an open item in rulings-batch-2.md.
            ToAscii();
            AppendError(output, cp0);
        }

        ToAscii();
        return output.ToArray();
    }

    private enum Iso2022EncoderState { Ascii, Roman, Jis0208 }

    // ----- schinese (S8 batch 3) ---------------------------------------------------------------

    private static readonly Lazy<int[]> Gb18030Index = new(() => WhatwgLegacyDecoders.LoadTable("gb18030.bin.gz"));
    private static readonly Lazy<int[]> Gb18030Ranges = new(() => WhatwgLegacyDecoders.LoadTable("gb18030ranges.bin.gz"));
    private static readonly Lazy<Dictionary<int, int>> Gb18030Reverse = new(() => ReverseFirstPointer(Gb18030Index.Value));

    /// <summary>The Encoding Standard §10.2.2's asymmetric encoder table (GB18030-2005
    /// compatibility): these PUA code points take fixed byte pairs before the index lookup,
    /// because the current index maps those byte pairs to the GB18030-2022 code points
    /// (U+FE10…U+FE19, U+9FB4…U+9FBB) instead.</summary>
    private static readonly Dictionary<int, (byte First, byte Second)> Gb18030SideTable = new()
    {
        [0xE78D] = (0xA6, 0xD9), [0xE78E] = (0xA6, 0xDA), [0xE78F] = (0xA6, 0xDB),
        [0xE790] = (0xA6, 0xDC), [0xE791] = (0xA6, 0xDD), [0xE792] = (0xA6, 0xDE),
        [0xE793] = (0xA6, 0xDF), [0xE794] = (0xA6, 0xEC), [0xE795] = (0xA6, 0xED),
        [0xE796] = (0xA6, 0xF3), [0xE81E] = (0xFE, 0x59), [0xE826] = (0xFE, 0x61),
        [0xE82B] = (0xFE, 0x66), [0xE82C] = (0xFE, 0x67), [0xE832] = (0xFE, 0x6D),
        [0xE843] = (0xFE, 0x7E), [0xE854] = (0xFE, 0x90), [0xE864] = (0xFE, 0xA0),
    };

    /// <summary>Index inversion for the schinese encoders: code point → the <em>first</em>
    /// pointer that decodes to it, which is the standard's generic "index pointer for
    /// codePoint" rule (§6). Unlike <see cref="Reverse"/> (last pointer, the Big5/jis
    /// duplicate rule), this matters for index gb18030's one duplicate: U+3000 sits at
    /// pointers 6176 and 6555 (the 0xA3 0xA0 position), and only the first round-trips.</summary>
    private static Dictionary<int, int> ReverseFirstPointer(int[] table)
    {
        var map = new Dictionary<int, int>(table.Length);
        for (var pointer = 0; pointer < table.Length; pointer++)
        {
            var cp = table[pointer];
            if (cp != 0 && !map.ContainsKey(cp)) map[cp] = pointer;
        }
        return map;
    }

    /// <summary>The standard's "index gb18030 ranges pointer for codePoint" (§6): U+E7C7 takes
    /// pointer 7457; otherwise the last range in file order whose code point is ≤ the target,
    /// and the pointer is that range's pointer plus the code-point delta. The ranges table is
    /// stored as flat (pointer, code point) pairs.</summary>
    private static int Gb18030RangesPointer(int codePoint)
    {
        if (codePoint == 0xE7C7) return 7457;
        var ranges = Gb18030Ranges.Value;
        var offsetCp = -1;
        var offsetPointer = 0;
        for (var i = 0; i + 1 < ranges.Length; i += 2)
        {
            var cp = ranges[i + 1];
            if (cp <= codePoint) { offsetCp = cp; offsetPointer = ranges[i]; }
        }
        // Every code point that reaches here is ≥ the first range's code point (0x80): ASCII
        // passed through earlier, so offsetCp is always set.
        return offsetPointer + codePoint - offsetCp;
    }

    /// <summary>The Encoding Standard §10.2.2 gb18030 encoder handler, with §10.1.2's GBK
    /// variant (is GBK): ASCII passes through; U+E5E5 is an error (the index maps 0xA3 0xA0 to
    /// U+3000, so it cannot roundtrip); is GBK maps U+20AC to 0x80; the asymmetric side table
    /// answers its PUA code points; the first index pointer gives the two-byte form; is GBK
    /// errors on anything unmapped; otherwise the ranges pointer gives the four-byte form.
    /// Unrepresentable code points take the html error mode like every encoder here.</summary>
    private static byte[] EncodeGb18030(string value, bool isGbk)
    {
        var index = Gb18030Reverse.Value;
        var output = new List<byte>(value.Length * 2);
        foreach (var cp in CodePoints(value))
        {
            if (cp <= 0x7F) { output.Add((byte)cp); continue; }
            if (cp == 0xE5E5) { AppendError(output, cp); continue; }
            if (isGbk && cp == 0x20AC) { output.Add(0x80); continue; }
            if (Gb18030SideTable.TryGetValue(cp, out var pair))
            {
                output.Add(pair.First);
                output.Add(pair.Second);
                continue;
            }
            if (index.TryGetValue(cp, out var pointer))
            {
                var leading = pointer / 190 + 0x81;
                var trailing = pointer % 190;
                var offset = trailing < 0x3F ? 0x40 : 0x41;
                output.Add((byte)leading);
                output.Add((byte)(trailing + offset));
                continue;
            }
            if (isGbk) { AppendError(output, cp); continue; }
            var p = Gb18030RangesPointer(cp);
            var byte1 = p / (10 * 126 * 10);
            p %= 10 * 126 * 10;
            var byte2 = p / (10 * 126);
            p %= 10 * 126;
            var byte3 = p / 10;
            var byte4 = p % 10;
            output.Add((byte)(byte1 + 0x81));
            output.Add((byte)(byte2 + 0x30));
            output.Add((byte)(byte3 + 0x81));
            output.Add((byte)(byte4 + 0x30));
        }
        return output.ToArray();
    }

    // ----- plumbing -------------------------------------------------------------------------

    /// <summary>Index inversion: code point → the <em>last</em> pointer that decodes to it, which
    /// is the standard's "return the last pointer corresponding to code point in index" rule for
    /// the duplicate-mapped code points (U+2550, U+5341 and friends in jis0208).</summary>
    private static Dictionary<int, int> Reverse(int[] table, int minPointer, int excludeFrom = -1, int excludeTo = -1, int maxPointer = int.MaxValue)
    {
        var map = new Dictionary<int, int>(table.Length);
        // maxPointer + 1 would overflow to int.MinValue for the default, which silently emptied
        // the map; compare against the length instead of computing the sum.
        var limit = maxPointer >= table.Length - 1 ? table.Length : maxPointer + 1;
        for (var pointer = Math.Max(0, minPointer); pointer < limit; pointer++)
        {
            if (pointer >= excludeFrom && pointer <= excludeTo && excludeFrom >= 0) continue;
            var cp = table[pointer];
            if (cp != 0) map[cp] = pointer;
        }
        return map;
    }

    private static IEnumerable<int> CodePoints(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            var cp = char.ConvertToUtf32(value, i);
            if (cp > 0xFFFF) i++;
            yield return cp;
        }
    }

    private static int Peek(string value, int index) =>
        index < value.Length ? char.ConvertToUtf32(value, index) : -1;

    /// <summary>The Encoding Standard's <c>html</c> error mode: <c>&amp;#</c> + decimal code
    /// point + <c>;</c>, in ASCII.</summary>
    private static void AppendError(List<byte> output, int codePoint)
    {
        output.Add((byte)'&');
        output.Add((byte)'#');
        foreach (var digit in codePoint.ToString(CultureInfo.InvariantCulture)) output.Add((byte)digit);
        output.Add((byte)';');
    }

    /// <summary>windows-1252 (§9.1): one byte per code point, with the five undefined high-half
    /// pointers (0x81, 0x8D, 0x8F, 0x90, 0x9D) taking the html error mode rather than the C1
    /// controls .NET's code page maps them to.</summary>
    private sealed class Windows1252Encoding : IFormEncoding
    {
        internal static readonly Windows1252Encoding Instance = new();

        // Declared before Bytes because static initializers run in declaration order: Build()
        // reads it, and a later declaration would still be null at that point.
        private static readonly int[] Windows1252High =
        [
            0x20AC, 0,      0x201A, 0x0192, 0x201E, 0x2026, 0x2020, 0x2021,
            0x02C6, 0x2030, 0x0160, 0x2039, 0x0152, 0,      0x017D, 0,
            0,      0x2018, 0x2019, 0x201C, 0x201D, 0x2022, 0x2013, 0x2014,
            0x02DC, 0x2122, 0x0161, 0x203A, 0x0153, 0,      0x017E, 0x0178,
        ];

        private static readonly Dictionary<int, byte> Bytes = Build();

        public string CanonicalName => "windows-1252";

        public byte[] GetBytes(string value)
        {
            var output = new List<byte>(value.Length);
            foreach (var cp in CodePoints(value ?? string.Empty))
            {
                if (Bytes.TryGetValue(cp, out var b)) output.Add(b);
                else AppendError(output, cp);
            }
            return output.ToArray();
        }

        private static Dictionary<int, byte> Build()
        {
            var map = new Dictionary<int, byte>(256);
            for (var b = 0; b < 0x80; b++) map[b] = (byte)b;
            for (var b = 0x80; b <= 0xFF; b++)
            {
                if (b is 0x81 or 0x8D or 0x8F or 0x90 or 0x9D) continue;
                var cp = b < 0xA0 ? Windows1252High[(b - 0x80)] : b;
                if (cp > 0) map[cp] = (byte)b;
            }
            return map;
        }

    }

    /// <summary>Adapter: a canonical name plus one of the encoders above, surfaced through the
    /// form-submission seam (<see cref="IFormEncoding"/>) lane B defined.</summary>
    private sealed class LegacyFormEncoding(string canonicalName, Func<string, byte[]> encode)
        : IFormEncoding
    {
        /// <summary>Cached per name: the reverse index is a 15k-entry dictionary, and a submission
        /// must not rebuild it.</summary>
        private static readonly Dictionary<string, LegacyFormEncoding> Cache = new(StringComparer.Ordinal);

        private readonly Lazy<Func<string, byte[]>> _encode = new(() => encode);

        internal static LegacyFormEncoding For(string name, Func<string, byte[]> encode)
        {
            lock (Cache)
            {
                if (!Cache.TryGetValue(name, out var existing))
                    Cache[name] = existing = new LegacyFormEncoding(name, encode);
                return existing;
            }
        }

        public string CanonicalName => canonicalName;

        public byte[] GetBytes(string value) => _encode.Value(value ?? string.Empty);
    }
}
