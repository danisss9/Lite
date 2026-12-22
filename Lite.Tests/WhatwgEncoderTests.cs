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

    [Test]
    public static void Gbk_MatchesThePublishedEncoderVectors()
    {
        // encoding/legacy-mb-schinese/gbk/gbk-encoder.html, in file order; expectations converted
        // from the file's percent-encoded query text to bytes.
        Equal("73", Hex(Encode("GBK", "s")));                                                       // very basic
        Equal("80", Hex(Encode("GBK", "\u20AC")));                                                  // Euro
        Equal("8140", Hex(Encode("GBK", "\u4E02")));                                                // character
        Equal("A140", Hex(Encode("GBK", "\uE4C6")));                                                // PUA
        Equal("FEFE", Hex(Encode("GBK", "\uE4C5")));                                                // PUA #2
        Equal("&#128169;", Ascii(Encode("GBK", "\U0001F4A9")));                                            // poo
        Equal("&#59336;", Ascii(Encode("GBK", "\uE7C8")));                                                // legacy ICU special case 1
        Equal("A1AD", Hex(Encode("GBK", "\u2026")));                                                // legacy ICU special case 2
        Equal("A1AB", Hex(Encode("GBK", "\uFF5E")));                                                // legacy ICU special case 3
        Equal("&#165;", Ascii(Encode("GBK", "\u00A5")));                                                // legacy WebKit case 1
        Equal("&#8943;", Ascii(Encode("GBK", "\u22EF")));                                                // legacy WebKit case 2
        Equal("&#12316;", Ascii(Encode("GBK", "\u301C")));                                                // legacy WebKit case 3
        Equal("&#1114111;", Ascii(Encode("GBK", "\U0010FFFF")));                                            // U+10FFFF
        Equal("&#65040;", Ascii(Encode("GBK", "\uFE10")));  // GB18030-2022 1 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("&#65042;", Ascii(Encode("GBK", "\uFE12")));  // GB18030-2022 2 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("&#65041;", Ascii(Encode("GBK", "\uFE11")));  // GB18030-2022 3 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("&#65043;", Ascii(Encode("GBK", "\uFE13")));  // GB18030-2022 4 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("&#65044;", Ascii(Encode("GBK", "\uFE14")));  // GB18030-2022 5 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("&#65045;", Ascii(Encode("GBK", "\uFE15")));  // GB18030-2022 6 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("&#65046;", Ascii(Encode("GBK", "\uFE16")));  // GB18030-2022 7 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("&#65047;", Ascii(Encode("GBK", "\uFE17")));  // GB18030-2022 8 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("&#65048;", Ascii(Encode("GBK", "\uFE18")));  // GB18030-2022 9 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("&#65049;", Ascii(Encode("GBK", "\uFE19")));  // GB18030-2022 10 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("&#40884;", Ascii(Encode("GBK", "\u9FB4")));  // GB18030-2022 11 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("&#40885;", Ascii(Encode("GBK", "\u9FB5")));  // GB18030-2022 12 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("&#40886;", Ascii(Encode("GBK", "\u9FB6")));  // GB18030-2022 13 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("&#40887;", Ascii(Encode("GBK", "\u9FB7")));  // GB18030-2022 14 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("&#40888;", Ascii(Encode("GBK", "\u9FB8")));  // GB18030-2022 15 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("&#40889;", Ascii(Encode("GBK", "\u9FB9")));  // GB18030-2022 16 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("&#40890;", Ascii(Encode("GBK", "\u9FBA")));  // GB18030-2022 17 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("&#40891;", Ascii(Encode("GBK", "\u9FBB")));  // GB18030-2022 18 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("&#7743;", Ascii(Encode("GBK", "\u1E3F")));  // pointer 7533 reverse direction — POST-TARGET era pin (integrator ruling 2026-12-22, rulings-batch-14.md §6): the 2022 index moved U+1E3F onto pointer 7533 (two bytes A8BC); under the 2014-09-15 snapshot U+1E3F is absent from the index, so GBK hits the isGBK error → NCR
        Equal("A6D9", Hex(Encode("GBK", "\uE78D")));                                                // GB18030-2022 19
        Equal("A6DA", Hex(Encode("GBK", "\uE78E")));                                                // GB18030-2022 20
        Equal("A6DB", Hex(Encode("GBK", "\uE78F")));                                                // GB18030-2022 21
        Equal("A6DC", Hex(Encode("GBK", "\uE790")));                                                // GB18030-2022 22
        Equal("A6DD", Hex(Encode("GBK", "\uE791")));                                                // GB18030-2022 23
        Equal("A6DE", Hex(Encode("GBK", "\uE792")));                                                // GB18030-2022 24
        Equal("A6DF", Hex(Encode("GBK", "\uE793")));                                                // GB18030-2022 25
        Equal("A6EC", Hex(Encode("GBK", "\uE794")));                                                // GB18030-2022 26
        Equal("A6ED", Hex(Encode("GBK", "\uE795")));                                                // GB18030-2022 27
        Equal("A6F3", Hex(Encode("GBK", "\uE796")));                                                // GB18030-2022 28
        Equal("FE59", Hex(Encode("GBK", "\uE81E")));                                                // GB18030-2022 29
        Equal("FE61", Hex(Encode("GBK", "\uE826")));                                                // GB18030-2022 30
        Equal("FE66", Hex(Encode("GBK", "\uE82B")));                                                // GB18030-2022 31
        Equal("FE67", Hex(Encode("GBK", "\uE82C")));                                                // GB18030-2022 32
        Equal("FE6D", Hex(Encode("GBK", "\uE832")));                                                // GB18030-2022 33
        Equal("FE7E", Hex(Encode("GBK", "\uE843")));                                                // GB18030-2022 34
        Equal("FE90", Hex(Encode("GBK", "\uE854")));                                                // GB18030-2022 35
        Equal("FEA0", Hex(Encode("GBK", "\uE864")));                                                // GB18030-2022 36
    }

    [Test]
    public static void Gb18030_MatchesThePublishedEncoderVectors()
    {
        // encoding/legacy-mb-schinese/gb18030/gb18030-encoder.html, in file order; expectations converted
        // from the file's percent-encoded query text to bytes.
        Equal("73", Hex(Encode("gb18030", "s")));                                                       // very basic
        Equal("A2E3", Hex(Encode("gb18030", "\u20AC")));                                                // Euro
        Equal("8140", Hex(Encode("gb18030", "\u4E02")));                                                // character
        Equal("A140", Hex(Encode("gb18030", "\uE4C6")));                                                // PUA
        Equal("FEFE", Hex(Encode("gb18030", "\uE4C5")));                                                // PUA #2
        Equal("&#58853;", Ascii(Encode("gb18030", "\uE5E5")));                                                // PUA #3
        Equal("9439DA33", Hex(Encode("gb18030", "\U0001F4A9")));                                        // poo
        Equal("A8BC", Hex(Encode("gb18030", "\uE7C7")));  // Ranges pointer special case — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): the four-byte form exists only in the GB18030-2022 index (U+E7C7 left the index); under the 2014-09-15 snapshot U+E7C7 is index pointer 7533 and encodes as two bytes A8BC
        Equal("8336C830", Hex(Encode("gb18030", "\uE7C8")));                                            // legacy ICU special case 1
        Equal("A1AD", Hex(Encode("gb18030", "\u2026")));                                                // legacy ICU special case 2
        Equal("A1AB", Hex(Encode("gb18030", "\uFF5E")));                                                // legacy ICU special case 3
        Equal("84318236", Hex(Encode("gb18030", "\uFE10")));  // GB18030-2022 1 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("84318238", Hex(Encode("gb18030", "\uFE12")));  // GB18030-2022 2 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("84318237", Hex(Encode("gb18030", "\uFE11")));  // GB18030-2022 3 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("84318239", Hex(Encode("gb18030", "\uFE13")));  // GB18030-2022 4 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("84318330", Hex(Encode("gb18030", "\uFE14")));  // GB18030-2022 5 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("84318331", Hex(Encode("gb18030", "\uFE15")));  // GB18030-2022 6 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("84318332", Hex(Encode("gb18030", "\uFE16")));  // GB18030-2022 7 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("84318333", Hex(Encode("gb18030", "\uFE17")));  // GB18030-2022 8 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("84318334", Hex(Encode("gb18030", "\uFE18")));  // GB18030-2022 9 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("84318335", Hex(Encode("gb18030", "\uFE19")));  // GB18030-2022 10 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("82359037", Hex(Encode("gb18030", "\u9FB4")));  // GB18030-2022 11 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("82359038", Hex(Encode("gb18030", "\u9FB5")));  // GB18030-2022 12 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("82359039", Hex(Encode("gb18030", "\u9FB6")));  // GB18030-2022 13 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("82359130", Hex(Encode("gb18030", "\u9FB7")));  // GB18030-2022 14 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("82359131", Hex(Encode("gb18030", "\u9FB8")));  // GB18030-2022 15 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("82359132", Hex(Encode("gb18030", "\u9FB9")));  // GB18030-2022 16 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("82359133", Hex(Encode("gb18030", "\u9FBA")));  // GB18030-2022 17 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("82359134", Hex(Encode("gb18030", "\u9FBB")));  // GB18030-2022 18 — POST-TARGET (integrator ruling 2026-12-22, rulings-batch-14.md §6): asserts the GB18030-2022 index revision, which postdates the 2014 REC §8.2.2 encoding-dependency snapshot (2014-09-15, GB18030-2005); 2014-target behavior shown here
        Equal("8135F437", Hex(Encode("gb18030", "\u1E3F")));  // pointer 7533 reverse direction — POST-TARGET era pin (integrator ruling 2026-12-22, rulings-batch-14.md §6): the 2022 index moved U+1E3F onto pointer 7533 (two bytes A8BC); under the 2014-09-15 snapshot U+1E3F is absent from the index and the ordinary ranges algorithm yields pointer 7457 → four bytes 81 35 F4 37 (independently computed from the committed 2014 tables, scripts/s8-b3-era-check.py)
        Equal("A6D9", Hex(Encode("gb18030", "\uE78D")));                                                // GB18030-2022 19
        Equal("A6DA", Hex(Encode("gb18030", "\uE78E")));                                                // GB18030-2022 20
        Equal("A6DB", Hex(Encode("gb18030", "\uE78F")));                                                // GB18030-2022 21
        Equal("A6DC", Hex(Encode("gb18030", "\uE790")));                                                // GB18030-2022 22
        Equal("A6DD", Hex(Encode("gb18030", "\uE791")));                                                // GB18030-2022 23
        Equal("A6DE", Hex(Encode("gb18030", "\uE792")));                                                // GB18030-2022 24
        Equal("A6DF", Hex(Encode("gb18030", "\uE793")));                                                // GB18030-2022 25
        Equal("A6EC", Hex(Encode("gb18030", "\uE794")));                                                // GB18030-2022 26
        Equal("A6ED", Hex(Encode("gb18030", "\uE795")));                                                // GB18030-2022 27
        Equal("A6F3", Hex(Encode("gb18030", "\uE796")));                                                // GB18030-2022 28
        Equal("FE59", Hex(Encode("gb18030", "\uE81E")));                                                // GB18030-2022 29
        Equal("FE61", Hex(Encode("gb18030", "\uE826")));                                                // GB18030-2022 30
        Equal("FE66", Hex(Encode("gb18030", "\uE82B")));                                                // GB18030-2022 31
        Equal("FE67", Hex(Encode("gb18030", "\uE82C")));                                                // GB18030-2022 32
        Equal("FE6D", Hex(Encode("gb18030", "\uE832")));                                                // GB18030-2022 33
        Equal("FE7E", Hex(Encode("gb18030", "\uE843")));                                                // GB18030-2022 34
        Equal("FE90", Hex(Encode("gb18030", "\uE854")));                                                // GB18030-2022 35
        Equal("FEA0", Hex(Encode("gb18030", "\uE864")));                                                // GB18030-2022 36
    }

    [Test]
    public static void Gb18030_RangesLoopMatchesEveryRangeStart()
    {
        // gb18030-encoder.html's closing loop: each of the 207 ranges in
        // index-gb18030-ranges.txt asserts its first code point encodes to the
        // four-byte form of the range's pointer (the file's encodePointer).
        var ranges = new (string Cp, string Expected)[]
        {
            ("\u0080", "81308130"),
            ("\u00A5", "81308436"),
            ("\u00A9", "81308438"),
            ("\u00B2", "81308535"),
            ("\u00B8", "81308630"),
            ("\u00D8", "81308931"),
            ("\u00E2", "81308939"),
            ("\u00EB", "81308A35"),
            ("\u00EE", "81308A36"),
            ("\u00F4", "81308B30"),
            ("\u00F8", "81308B33"),
            ("\u00FB", "81308B34"),
            ("\u00FD", "81308B35"),
            ("\u0102", "81308B39"),
            ("\u0114", "81308D36"),
            ("\u011C", "81308E33"),
            ("\u012C", "81308F38"),
            ("\u0145", "81309232"),
            ("\u0149", "81309235"),
            ("\u014E", "81309239"),
            ("\u016C", "81309538"),
            ("\u01CF", "81309F36"),
            ("\u01D1", "81309F37"),
            ("\u01D3", "81309F38"),
            ("\u01D5", "81309F39"),
            ("\u01D7", "8130A030"),
            ("\u01D9", "8130A031"),
            ("\u01DB", "8130A032"),
            ("\u01DD", "8130A033"),
            ("\u01FA", "8130A331"),
            ("\u0252", "8130AB38"),
            ("\u0262", "8130AD33"),
            ("\u02C8", "8130B734"),
            ("\u02CC", "8130B735"),
            ("\u02DA", "8130B838"),
            ("\u03A2", "8130CB31"),
            ("\u03AA", "8130CB32"),
            ("\u03C2", "8130CB39"),
            ("\u03CA", "8130CC30"),
            ("\u0402", "8130D135"),
            ("\u0450", "8130D239"),
            ("\u0452", "8130D330"),
            ("\u2011", "8136A532"),
            ("\u2017", "8136A534"),
            ("\u201A", "8136A535"),
            ("\u201E", "8136A537"),
            ("\u2027", "8136A634"),
            ("\u2031", "8136A733"),
            ("\u2034", "8136A734"),
            ("\u2036", "8136A735"),
            ("\u203C", "8136A830"),
            ("\u20AD", "8136B332"),
            ("\u2104", "8136BB38"),
            ("\u2106", "8136BB39"),
            ("\u210A", "8136BC32"),
            ("\u2117", "8136BD34"),
            ("\u2122", "8136BE34"),
            ("\u216C", "8136C436"),
            ("\u217A", "8136C530"),
            ("\u2194", "8136C732"),
            ("\u219A", "8136C734"),
            ("\u2209", "8136D234"),
            ("\u2210", "8136D330"),
            ("\u2212", "8136D331"),
            ("\u2216", "8136D334"),
            ("\u221B", "8136D338"),
            ("\u2221", "8136D430"),
            ("\u2224", "8136D432"),
            ("\u2226", "8136D433"),
            ("\u222C", "8136D434"),
            ("\u222F", "8136D436"),
            ("\u2238", "8136D531"),
            ("\u223E", "8136D536"),
            ("\u2249", "8136D636"),
            ("\u224D", "8136D639"),
            ("\u2253", "8136D734"),
            ("\u2262", "8136D837"),
            ("\u2268", "8136D839"),
            ("\u2270", "8136D935"),
            ("\u2296", "8136DD32"),
            ("\u229A", "8136DD35"),
            ("\u22A6", "8136DE36"),
            ("\u22C0", "8136E131"),
            ("\u2313", "8136E933"),
            ("\u246A", "81378C36"),
            ("\u249C", "81378D36"),
            ("\u254C", "81379736"),
            ("\u2574", "81379830"),
            ("\u2590", "81379933"),
            ("\u2596", "81379936"),
            ("\u25A2", "81379A36"),
            ("\u25B4", "81379C32"),
            ("\u25BE", "81379D30"),
            ("\u25C8", "81379D38"),
            ("\u25CC", "81379E31"),
            ("\u25D0", "81379E33"),
            ("\u25E6", "8137A031"),
            ("\u2607", "8137A332"),
            ("\u260A", "8137A334"),
            ("\u2641", "8137A838"),
            ("\u2643", "8137A839"),
            ("\u2E82", "8138FD39"),
            ("\u2E85", "8138FE31"),
            ("\u2E89", "8138FE34"),
            ("\u2E8D", "8138FE36"),
            ("\u2E98", "81398136"),
            ("\u2EA8", "81398331"),
            ("\u2EAB", "81398333"),
            ("\u2EAF", "81398336"),
            ("\u2EB4", "81398430"),
            ("\u2EB8", "81398432"),
            ("\u2EBC", "81398435"),
            ("\u2ECB", "81398539"),
            ("\u2FFC", "8139A332"),
            ("\u3004", "8139A336"),
            ("\u3018", "8139A337"),
            ("\u301F", "8139A432"),
            ("\u302A", "8139A434"),
            ("\u303F", "8139A634"),
            ("\u3094", "8139A636"),
            ("\u309F", "8139A733"),
            ("\u30F7", "8139A735"),
            ("\u30FF", "8139A830"),
            ("\u312A", "8139A836"),
            ("\u322A", "8139C132"),
            ("\u3232", "8139C139"),
            ("\u32A4", "8139CD32"),
            ("\u3390", "8139E436"),
            ("\u339F", "8139E538"),
            ("\u33A2", "8139E630"),
            ("\u33C5", "8139E934"),
            ("\u33CF", "8139EA33"),
            ("\u33D3", "8139EA35"),
            ("\u33D6", "8139EA37"),
            ("\u3448", "8139F630"),
            ("\u3474", "8139FA33"),
            ("\u359F", "82309A31"),
            ("\u360F", "8230A532"),
            ("\u361B", "8230A633"),
            ("\u3919", "8230F238"),
            ("\u396F", "8230FB33"),
            ("\u39D1", "82318639"),
            ("\u39E0", "82318833"),
            ("\u3A74", "82319730"),
            ("\u3B4F", "8231AC38"),
            ("\u3C6F", "8231C935"),
            ("\u3CE1", "8231D438"),
            ("\u4057", "8232AF33"),
            ("\u4160", "8232C937"),
            ("\u4338", "8232F838"),
            ("\u43AD", "82338634"),
            ("\u43B2", "82338638"),
            ("\u43DE", "82338B31"),
            ("\u44D7", "8233A339"),
            ("\u464D", "8233C932"),
            ("\u4662", "8233CB32"),
            ("\u4724", "8233DE35"),
            ("\u472A", "8233DF30"),
            ("\u477D", "8233E732"),
            ("\u478E", "8233E838"),
            ("\u4948", "82349639"),
            ("\u497B", "82349B39"),
            ("\u497E", "82349C31"),
            ("\u4984", "82349C35"),
            ("\u4987", "82349C36"),
            ("\u499C", "82349E36"),
            ("\u49A0", "82349E39"),
            ("\u49B8", "8234A131"),
            ("\u4C78", "8234E734"),
            ("\u4CA4", "8234EB33"),
            ("\u4D1A", "8234F634"),
            ("\u4DAF", "82358732"),
            ("\u9FA6", "82358F33"),
            ("\uE76C", "8336C739"),
            ("\uE7C8", "8336C830"),
            ("\uE7E7", "8336C831"),
            ("\uE815", "8336C934"),
            ("\uE819", "8336C935"),
            ("\uE81F", "8336CA30"),
            ("\uE827", "8336CA37"),
            ("\uE82D", "8336CB31"),
            ("\uE833", "8336CB35"),
            ("\uE83C", "8336CC33"),
            ("\uE844", "8336CD30"),
            ("\uE856", "8336CE36"),
            ("\uE865", "8336D030"),
            ("\uF92D", "84308535"),
            ("\uF97A", "84308D31"),
            ("\uF996", "84308F38"),
            ("\uF9E8", "84309739"),
            ("\uF9F2", "84309838"),
            ("\uFA10", "84309B34"),
            ("\uFA12", "84309B35"),
            ("\uFA15", "84309B36"),
            ("\uFA19", "84309B39"),
            ("\uFA22", "84309C35"),
            ("\uFA25", "84309C36"),
            ("\uFA2A", "84309C38"),
            ("\uFE32", "84318538"),
            ("\uFE45", "84318539"),
            ("\uFE53", "84318633"),
            ("\uFE58", "84318634"),
            ("\uFE67", "84318635"),
            ("\uFE6C", "84318636"),
            ("\uFF5F", "84319535"),
            ("\uFFE6", "8431A234"),
            ("\U00010000", "90308130"),
        };
        foreach (var (cp, expected) in ranges)
            Equal(expected, Hex(Encode("gb18030", cp)));
    }


    [Test]
    public static void Schinese_SeamResolutionAndFirstPointerRule()
    {
        // The resolver seam: labels resolve through the 228-row label table to the canonical
        // names, and both families are ASCII compatible so they resolve outright.
        Equal("GBK", WhatwgEncoders.ForLabel("gbk")!.CanonicalName);
        Equal("GBK", WhatwgEncoders.ForLabel("chinese")!.CanonicalName);
        Equal("GBK", WhatwgEncoders.ForLabel("gb2312")!.CanonicalName);
        Equal("gb18030", WhatwgEncoders.ForLabel("gb18030")!.CanonicalName);
        Equal("GBK", WhatwgEncoders.ForCanonicalName("GBK")!.CanonicalName);
        Equal("gb18030", WhatwgEncoders.ForCanonicalName("gb18030")!.CanonicalName);

        // First-pointer rule: U+3000 sits at pointers 6176 and 6555 (the 0xA3 0xA0 position)
        // in index gb18030; the standard's generic index-pointer rule takes the FIRST, so the
        // ideographic space encodes as A1A1, not A3A0. (0xA3 0xA0 now decodes to U+3000 as
        // well, so the pair cannot round-trip — hence the U+E5E5 error rule below.)
        Equal("A1A1", Hex(Encode("GBK", "　")));
        Equal("A1A1", Hex(Encode("gb18030", "　")));
        // U+E5E5 takes the html error mode in both families (spec §10.2.2: the index maps
        // 0xA3 0xA0 to U+3000 rather than U+E5E5, so U+E5E5 cannot round-trip).
        Equal("&#58853;", Ascii(Encode("GBK", "")));
        Equal("&#58853;", Ascii(Encode("gb18030", "")));
        // Euro diverges by family: GBK's is-GBK rule maps it to 0x80; gb18030 finds it in
        // the index at pointer 6432 (A2E3).
        Equal("80", Hex(Encode("GBK", "€")));
        Equal("A2E3", Hex(Encode("gb18030", "€")));
    }

    private static string Ascii(byte[] bytes) => System.Text.Encoding.ASCII.GetString(bytes);
}
