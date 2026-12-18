using System.Text;
using Lite;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// The Encoding Standard label table's column-to-name mapping, and the three encodings whose
/// decoder cannot be a framework code page. These are the resolutions the HTML prescan, the
/// transport charset and <c>document.characterSet</c> all read, so a wrong row here is wrong
/// output on every document that names it.
///
/// Pinned here after the HB1 label audit: the table carried four rows that contradicted the
/// standard (UTF-16 folded into UTF-8, x-user-defined folded into windows-1252) and was missing
/// ten labels of the standard's 228, and the replacement encoding decoded its bytes as UTF-8
/// instead of a single U+FFFD.
/// </summary>
public static class EncodingLabelResolutionTests
{
    [Test]
    public static void LabelTable_CoversEveryLabelOfTheStandard()
    {
        // The label table is the standard's table: 228 labels. It held 218 before the HB1 audit,
        // and a missing row is invisible until a page uses that spelling — so the count is a test.
        Equal(228, EncodingLabels.LabelCount);
    }

    [Test]
    public static void ReplacementFamilysLabels_AllNameTheReplacementEncoding()
    {
        // §14.1: the four Korean/Chinese-escape labels plus the encoding's own name.
        foreach (var label in new[] { "csiso2022kr", "hz-gb-2312", "iso-2022-cn", "iso-2022-cn-ext", "iso-2022-kr", "replacement" })
            Equal("replacement", EncodingLabels.CanonicalName(label));
    }

    [Test]
    public static void ReplacementEncoding_DecodesToExactlyOneReplacementCharacter()
    {
        // §14.1 decoder: a non-empty input produces one U+FFFD and the decoder stops — the
        // remaining bytes are not consumers of width, they are dropped with the stream.
        Equal("\uFFFD", EncodingLabels.Decode("replacement", [0x41, 0x42, 0x43, 0xA0]));
        // ...and an empty input produces nothing at all.
        Equal(string.Empty, EncodingLabels.Decode("replacement", []));
    }

    [Test]
    public static void XUserDefined_IsItsOwnEncodingNotWindows1252()
    {
        // §15.1: x-user-defined is a distinct encoding. Folding it into windows-1252 made
        // document.characterSet lie (it reported "windows-1252") and decoded 0x80 as €.
        Equal("x-user-defined", EncodingLabels.CanonicalName("x-user-defined"));
        // ASCII bytes are themselves; the high half lands in U+F780..U+F7FF so the byte value
        // stays recoverable.
        Equal("A\uF780", EncodingLabels.Decode("x-user-defined", [0x41, 0x80]));
        Equal("\uF7FF", EncodingLabels.Decode("x-user-defined", [0xFF]));
        // The ASCII range is not shifted into private use.
        Equal(" ~", EncodingLabels.Decode("x-user-defined", [0x20, 0x7E]));
    }

    [Test]
    public static void Utf16Labels_ResolveToUtf16Encodings()
    {
        // The UTF-16 family is a real part of the standard's table. Folding the labels into
        // UTF-8 made a transport-declared utf-16 decode its bytes as UTF-8 and report the
        // wrong characterSet. (The *meta*-declaration remap to UTF-8 is a separate rule,
        // applied by the prescan resolver — see MetaDeclaredUtf16_StillDecodesAsUtf8.)
        foreach (var label in new[] { "utf-16", "utf-16le", "csunicode", "iso-10646-ucs-2", "ucs-2", "unicode", "unicodefeff" })
            Equal("UTF-16LE", EncodingLabels.CanonicalName(label));
        foreach (var label in new[] { "utf-16be", "unicodefffe" })
            Equal("UTF-16BE", EncodingLabels.CanonicalName(label));
    }

    [Test]
    public static void Utf8Spellings_IncludeTheUnicodeVersionAliases()
    {
        // The three labels the table was missing on the UTF-8 row.
        foreach (var label in new[] { "unicode-1-1-utf-8", "unicode11utf8", "unicode20utf8", "x-unicode20utf8", "utf-8", "utf8" })
            Equal("UTF-8", EncodingLabels.CanonicalName(label));
    }

    [Test]
    public static void LabelsOutsideTheTable_NameNoEncoding()
    {
        // A label the standard does not list is not an encoding: the prescan ignores the
        // declaration and the document inherits the tentative default (the same contract
        // encoding/unsupported-labels.window.js asserts through an iframe's characterSet).
        foreach (var label in new[] { "utf-7", "utf-32", "utf-32le", "iso-2022-jp-2", "x-mac-ce", "cp437", "johab", "cesu-8" })
            Equal(null, EncodingLabels.CanonicalName(label));
        Equal(null, EncodingLabels.CanonicalName(null));
        // Resolution is on the trimmed label, case-insensitively.
        Equal("windows-1252", EncodingLabels.CanonicalName("  latin1 "));
        Equal("Shift_JIS", EncodingLabels.CanonicalName("X-SJIS"));
    }

    [Test]
    public static void MetaDeclaredUtf16_StillDecodesAsUtf8()
    {
        // The encoding-change rule (§8.2.2.2): bytes that reached the meta tokenizer were
        // decoded with the tentative encoding, so a declared UTF-16 cannot have produced them.
        // The declaration is therefore ignored and the document keeps the UTF-8 tentative
        // decode — the reported name follows the decoder.
        var (text, charset) = EncodingSniffer.DecodeDocumentWithEncoding(
            Encoding.UTF8.GetBytes("<meta charset=\"utf-16\"><p>h\u00E9llo"), null);
        Equal("<meta charset=\"utf-16\"><p>h\u00E9llo", text);
        Equal("UTF-8", charset);
        // The same for the byte-order-mark spelling of the label.
        Equal("UTF-8", EncodingSniffer.DecodeDocumentWithEncoding(
            Encoding.UTF8.GetBytes("<meta charset=\"unicodefffe\"><p>x"), null).Charset);
    }

    [Test]
    public static void TransportDeclaredUtf16_DecodesAsUtf16Le()
    {
        // A transport charset is certain, so its label means what the label table says: utf-16
        // is UTF-16LE here, and document.characterSet reports it. (No BOM in these bytes, so
        // the BOM rule cannot be the thing that decided.)
        var bytes = Encoding.Unicode.GetBytes("<p>h\u00E9llo");
        var (text, charset) = EncodingSniffer.DecodeDocumentWithEncoding(bytes, "utf-16");
        Equal("<p>h\u00E9llo", text);
        Equal("UTF-16LE", charset);
    }

    [Test]
    public static void MetaDeclaredReplacement_ReportsItsNameAndOneReplacementCharacter()
    {
        // characterSet keeps the canonical name even though the bytes decode to U+FFFD.
        var (text, charset) = EncodingSniffer.DecodeDocumentWithEncoding(
            Encoding.ASCII.GetBytes("<meta charset=\"iso-2022-kr\"><p>x"), null);
        Equal("replacement", charset);
        Equal("\uFFFD", text);
    }

    [Test]
    // Batch 3 corrected this test's premise: the label table maps the label to its own canonical
    // name (still asserted), but a meta declaration may not select the user-override encoding — the
    // declaration step rewrites it to windows-1252 (rulings-batch-3.md §1, and the 339 subtests of
    // dom/nodes/Document-characterSet-normalization-2.html). Two steps, asserted separately.
    public static void MetaDeclaredXUserDefined_IsRewrittenToWindows1252()
    {
        Equal("x-user-defined", EncodingLabels.CanonicalName("x-user-defined"));

        var bytes = new List<byte>(Encoding.ASCII.GetBytes("<meta charset=\"x-user-defined\">"));
        bytes.Add(0x80);
        var (text, charset) = EncodingSniffer.DecodeDocumentWithEncoding(bytes.ToArray(), null);
        Equal("windows-1252", charset);
        True(text.EndsWith("\u20AC", StringComparison.Ordinal),
            "0x80 under a declaration rewritten to windows-1252 is the euro sign");
    }
}
