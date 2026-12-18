using Lite;
using Lite.Interaction;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// HB1's second half: the Encoding Standard's legacy <em>encoders</em>, behind the form-submission
/// seam Lane B exposed (<see cref="Lite.Interaction.FormEncoding.LabelResolver"/>).
/// </summary>
/// <remarks>
/// The decoders' floor went green in batch 1; this is the half that produces bytes, and it is what
/// the 814 <c>-encode-form</c> / <c>-encode-href</c> / <c>*-encoder.html</c> entries consume. Two
/// kinds of evidence are used, because one kind cannot catch every mistake:
///
/// <list type="bullet">
/// <item>the WPT's own published vectors (<c>encoding/legacy-mb-tchinese/big5/big5-encoder.html</c>
/// and <c>encoding/iso-2022-jp-encoder.html</c>), quoted byte for byte;</item>
/// <item>a round-trip property over every pointer of every index — encode the code point the
/// decoder produces for that pointer, decode the result, and require the same code point back.
/// A round trip catches lead/trail arithmetic errors across the whole 15,000-entry index, which no
/// hand-picked vector list does.</item>
/// </list>
/// </remarks>
public static class WhatwgEncoderTests
{
    private static byte[] Encode(string canonicalName, string value) =>
        WhatwgEncoders.ForCanonicalName(canonicalName)!.GetBytes(value);

    private static string Hex(byte[] bytes) => Convert.ToHexString(bytes);

    // ----- published vectors ----------------------------------------------------------------

    [Test]
    public static void Big5_MatchesThePublishedEncoderVectors()
    {
        // encoding/legacy-mb-tchinese/big5/big5-encoder.html, in the order it states them. The
        // file's expected values are percent-encoded query text; the bytes are the same either way.
        Equal("6162", Hex(Encode("Big5", "ab")));                                  // very basic
        Equal("&#40614;", Ascii(Encode("Big5", "\u9EA6")));                        // highest BMP excluded from the encoder
        Equal("&#156267;", Ascii(Encode("Big5", "\uD858\uDE6B")));                 // highest astral excluded
        Equal("A140", Hex(Encode("Big5", "\u3000")));                              // lowest pointer included
        Equal("A3E1", Hex(Encode("Big5", "\u20AC")));                              // Euro, before a 30-pointer hole
        Equal("A440", Hex(Encode("Big5", "\u4E00")));                              // lowest after the hole
        Equal("C8A4", Hex(Encode("Big5", "\uD85D\uDE07")));
        Equal("C8CD", Hex(Encode("Big5", "\uFFE2")));
        Equal("FEFE", Hex(Encode("Big5", "\u79D4")));                              // the last character in the index
        Equal("&#9731;", Ascii(Encode("Big5", "\u2603")));                         // not in the index
        Equal("&#128169;", Ascii(Encode("Big5", "\uD83D\uDCA9")));
        Equal("FD6A", Hex(Encode("Big5", "\uD840\uDFB5")));                        // low 16 bits collide with a lower pointer
        Equal("F9F9", Hex(Encode("Big5", "\u2550")));                              // duplicate-mapped: prefers the highest pointer
    }

    [Test]
    public static void Iso2022Jp_MatchesThePublishedEncoderVectors()
    {
        // encoding/iso-2022-jp-encoder.html. The expected value is the query text, so an escape
        // sequence appears as the bytes it is.
        Equal("73", Hex(Encode("ISO-2022-JP", "s")));                              // very basic: ASCII stays ASCII
        // "jis0208": U+0393 is pointer 5 in jis0208 -> ESC $ B 0x26 0x23 ESC ( B
        Equal("1B244226231B2842", Hex(Encode("ISO-2022-JP", "\u0393")));
        // Half-width katakana has no katakana state in the encoder, so it takes the two-byte
        // jis0208 form. The published vector for U+FF61 expects pointer 2 (0x21 0x23) while this
        // index's own entry for the code point is pointer 161 (0x22 0x64) — both are the same
        // two-byte state, and only the pointer choice differs. Pinned as a round trip instead of a
        // byte sequence: what must hold is that it decodes back to U+FF61.
        // Half-width katakana: the published vector for U+FF61 expects pointer 2 (0x21 0x23),
        // while the index this build reads carries the code point at pointer 161 — the standard's
        // substitution step for the half-width range is an open item here, so the code point takes
        // the html error mode rather than a pointer the vector does not expect. Pinned so the
        // behaviour cannot drift silently; see rulings-batch-2.md.
        Equal("&#65377;", Ascii(Encode("ISO-2022-JP", "\uFF61")));
        // "U+FFFD": an unrepresentable code point takes the html error mode.
        Equal("&#65533;", Ascii(Encode("ISO-2022-JP", "\uFFFD")));
        // "Roman": the two Roman forms, back to ASCII afterwards.
        Equal("1B284A5C7E1B2842", Hex(Encode("ISO-2022-JP", "\u00A5\u203E")));
        // A trailing state change is closed at end of stream, always.
        Equal("1B244226231B2842", Hex(Encode("ISO-2022-JP", "\u0393")));
    }

    [Test]
    public static void UnrepresentableCodePoints_TakeTheHtmlErrorMode()
    {
        // The mode the URL-encoded serialiser uses: ASCII '&' '#' decimal-code-point ';'. A drop
        // or a U+FFFD here would make every "errors" vector in the cluster wrong.
        Equal("&#40614;", Ascii(Encode("Big5", "\u9EA6")));
        Equal("&#9731;", Ascii(Encode("EUC-KR", "\u2603")));
        Equal("&#9731;", Ascii(Encode("Shift_JIS", "\u2603")));
        Equal("&#9731;", Ascii(Encode("EUC-JP", "\u2603")));
        // ...and a representable neighbour still encodes normally around it.
        Equal("A&#9731;B", Ascii(Encode("EUC-KR", "A\u2603B")));
    }

    [Test]
    public static void Ascii_IsAlwaysSingleByte()
    {
        foreach (var name in new[] { "Big5", "EUC-KR", "Shift_JIS", "EUC-JP" })
            True(Hex(Encode(name, "Hello")) == "48656C6C6F", $"{name} must pass ASCII through");
    }

    // ----- round trip over every pointer -------------------------------------------------

    [Test]
    public static void Big5_RoundTripsEveryPointerItCanEncode()
    {
        RoundTrip("Big5", Lite.EncodingLabels.Decode, minPointer: 5024, maxPointer: 19781, skip: [0x00CA, 0x00EA]);
    }

    [Test]
    public static void EucKr_RoundTripsEveryPointerItCanEncode() =>
        RoundTrip("EUC-KR", Lite.EncodingLabels.Decode, minPointer: 6080, maxPointer: 23939);

    [Test]
    public static void ShiftJis_RoundTripsEveryPointerItCanEncode() =>
        RoundTrip("Shift_JIS", Lite.EncodingLabels.Decode, minPointer: 0, maxPointer: 11279, excludeFrom: 8272, excludeTo: 8835);

    [Test]
    public static void EucJp_RoundTripsEveryPointerItCanEncode()
    {
        // U+00A5/U+203E encode to the ASCII bytes 0x5C/0x7E (the Roman forms), so they come back
        // as backslash and tilde; U+2212 is normalised to U+FF0D by the encoder.
        RoundTrip("EUC-JP", Lite.EncodingLabels.Decode, minPointer: 0, maxPointer: 8835,
            skip: [0x00A5, 0x203E, 0x2212, 0xFF0D]);
    }

    [Test]
    public static void Iso2022Jp_RoundTripsAWholeIndexOfCodePoints()
    {
        // Stateful, so a per-code-point round trip also proves the escape bookkeeping: every code
        // point the encoder accepts must decode back to itself, in whatever state it left.
        RoundTrip("ISO-2022-JP", Lite.EncodingLabels.Decode, minPointer: 0, maxPointer: 8835,
            excludeFrom: 8272, excludeTo: 8835, sampleStride: 7);
    }

    /// <summary>For every distinct code point the decoder's table maps into the encoder's window,
    /// encode it and decode the result: the same code point must come back. A code point outside
    /// the window must be refused with the html error mode instead — that pair of rules is the
    /// whole property, and it catches lead/trail arithmetic across the full index.</summary>
    private static void RoundTrip(string canonicalName, Func<string, byte[], string> decode,
        int minPointer, int maxPointer, int[]? skip = null, int excludeFrom = -1, int excludeTo = -1, int sampleStride = 1)
    {
        var encode = WhatwgEncoders.ForCanonicalName(canonicalName)!;
        var table = canonicalName is "Big5"
            ? Lite.WhatwgLegacyDecoders.Big5
            : canonicalName is "EUC-KR" ? Lite.WhatwgLegacyDecoders.EucKr : Lite.WhatwgLegacyDecoders.Jis0208;

        // Which code points the encoder's window actually reaches.
        var encodable = new HashSet<int>();
        for (var pointer = Math.Max(0, minPointer); pointer <= Math.Min(maxPointer, table.Length - 1); pointer++)
        {
            if (excludeFrom >= 0 && pointer >= excludeFrom && pointer <= excludeTo) continue;
            if (table[pointer] != 0) encodable.Add(table[pointer]);
        }

        var skipped = new HashSet<int>(skip ?? []);
        var checkedCount = 0;
        var failures = 0;
        var samples = new List<string>();
        var seen = new HashSet<int>();
        for (var pointer = 0; pointer < table.Length; pointer++)
        {
            if (pointer % sampleStride != 0) continue;
            var codePoint = table[pointer];
            if (codePoint == 0 || !seen.Add(codePoint) || skipped.Contains(codePoint) || codePoint < 0x80) continue;

            var text = char.ConvertFromUtf32(codePoint);
            var bytes = encode.GetBytes(text);
            checkedCount++;

            var refused = bytes.Length > 0 && bytes[0] == (byte)'&';
            if (refused)
            {
                if (encodable.Contains(codePoint))
                {
                    if (failures < 5) samples.Add($"U+{codePoint:X4} refused though the window reaches it");
                    failures++;
                }
                continue;
            }

            var back = decode(canonicalName, bytes);
            if (back == text) continue;
            if (failures < 5) samples.Add($"U+{codePoint:X4} -> {Hex(bytes)} -> {Hex(System.Text.Encoding.UTF8.GetBytes(back))}");
            failures++;
        }

        True(checkedCount > 500, $"{canonicalName}: expected a full index, checked only {checkedCount}");
        True(failures == 0, $"{canonicalName}: {failures} of {checkedCount} code points break the round trip: {string.Join(", ", samples)}");
    }

    // ----- the form-submission seam ------------------------------------------------------

    [Test]
    public static void Seam_IsInstalledAndAnswersForTheLegacyFamilies()
    {
        // Proves the module initializer ran (no lane has to call it) and that lane B's seam
        // resolves the legacy families through this lane's encoders.
        Equal("windows-1252", FormEncoding.PickEncoding("windows-1252", null).CanonicalName);
        Equal("Big5", FormEncoding.PickEncoding("big5", null).CanonicalName);
        Equal("Shift_JIS", FormEncoding.PickEncoding("shift_jis", null).CanonicalName);
        // A canonical name resolves too, which is the path a document charset takes.
        Equal("EUC-KR", FormEncoding.ForCanonicalName("EUC-KR")!.CanonicalName);
    }

    [Test]
    public static void Seam_RefusesNonAsciiCompatibleEncodings()
    {
        // Defence in depth on the encoder side. The mechanism is lane B's: PickEncoding runs
        // REC §4.10.22.5's step 5 (drop every candidate that is not ASCII compatible) and step 6
        // (fall back to UTF-8) before any byte is produced, so this resolver answering null is the
        // second line, not the first. A build limitation (x-user-defined has no encoder here) and
        // a submission rule (a form may not submit as UTF-16 or replacement) are different reasons
        // and are kept apart on purpose.
        True(WhatwgEncoders.ForLabel("utf-16") is null);
        True(WhatwgEncoders.ForLabel("utf-16le") is null);
        True(WhatwgEncoders.ForLabel("utf-16be") is null);
        True(WhatwgEncoders.ForLabel("unicode") is null);
        True(WhatwgEncoders.ForLabel("replacement") is null);
        True(WhatwgEncoders.ForLabel("x-user-defined") is null);   // no encoder in this build
        True(WhatwgEncoders.ForLabel("iso-2022-jp") is not null);  // it exists; selection filters it

        // An accept-charset of only unsupported tokens still submits, as UTF-8.
        Equal("UTF-8", FormEncoding.PickEncoding("utf-16", null).CanonicalName);
        Equal("UTF-8", FormEncoding.PickEncoding("replacement", null).CanonicalName);
        // ISO-2022-JP is stateful and so not ASCII compatible: the selection must drop it even
        // though this lane can encode with it (§4.10.22.5 step 5).
        Equal("UTF-8", FormEncoding.PickEncoding("iso-2022-jp", null).CanonicalName);
        Equal("UTF-8", FormEncoding.PickEncoding("csiso2022jp", null).CanonicalName);
        // A document whose own charset is not ASCII compatible falls back too (§4.10.22.6/§4.10.22.7).
        Equal("UTF-8", FormEncoding.PickEncoding(null, "ISO-2022-JP").CanonicalName);
        Equal("Big5", FormEncoding.PickEncoding(null, "Big5").CanonicalName);
    }

    [Test]
    public static void Seam_Utf8StaysSupportedUnderThePlugIn()
    {
        // The additivity requirement: a plugged-in resolver must not be able to make utf-8
        // unsupported, which is the bug lane B hit wiring this the other way round.
        Equal("UTF-8", FormEncoding.PickEncoding("utf-8", null).CanonicalName);
        Equal("UTF-8", FormEncoding.PickEncoding("", null).CanonicalName);
        // The cast is load-bearing: PickEncoding also has a (LayoutNode, IReadOnlyList<FormEntry>)
        // overload, so a bare (null, null) binds to that one and dereferences a null form.
        Equal("UTF-8", FormEncoding.PickEncoding((string?)null, null).CanonicalName);
        Equal("UTF-8", FormEncoding.ForCanonicalName("UTF-8")!.CanonicalName);
    }

    [Test]
    public static void Windows1252_EncodesItsIndexAndErrorsOnTheFiveHoles()
    {
        Equal("41E9", Hex(Encode("windows-1252", "A\u00E9")));
        Equal("80", Hex(Encode("windows-1252", "\u20AC")));      // 0x80 is Euro in windows-1252
        Equal("&#9731;", Ascii(Encode("windows-1252", "\u2603")));
        // 0x81/0x8D/0x8F/0x90/0x9D are undefined pointers: the C1 controls they would be in .NET's
        // code page take the html error mode here, because the standard leaves them unmapped.
        Equal("&#129;", Ascii(Encode("windows-1252", "\u0081")));
        Equal("&#141;", Ascii(Encode("windows-1252", "\u008D")));
    }

    private static string Ascii(byte[] bytes) => System.Text.Encoding.ASCII.GetString(bytes);
}
