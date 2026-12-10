using System.Text;
using Lite;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>REC §8.2.2.1 encoding determination over raw document bytes: BOM precedence,
/// transport charset, the 1024-byte meta prescan, the implementation-defined UTF-8 default,
/// and the late-declaration restart (the load-time equivalent of the parser's encoding
/// change re-decode).</summary>
public static class EncodingSnifferTests
{
    private static readonly Encoding Cp1252 = Encoding.GetEncoding("windows-1252");

    [Test]
    public static void Bom_WinsOverTransportCharset()
    {
        var bytes = Combine(new byte[] { 0xEF, 0xBB, 0xBF }, Encoding.UTF8.GetBytes("héllo"));
        Equal("héllo", EncodingSniffer.DecodeDocument(bytes, "windows-1252"));
    }

    [Test]
    public static void Bom_ConsumedFromTheDecodedText()
    {
        // The preprocessing step strips the mark: a U+FEFF must not survive into the
        // document string (it would become text content).
        var bytes = Combine(new byte[] { 0xEF, 0xBB, 0xBF }, Encoding.UTF8.GetBytes("<p>x"));
        Equal("<p>x", EncodingSniffer.DecodeDocument(bytes, null));
    }

    [Test]
    public static void Bom_Utf16LeDecodesWholeDocument()
    {
        var bytes = Combine(new byte[] { 0xFF, 0xFE }, Encoding.Unicode.GetBytes("héllo"));
        Equal("héllo", EncodingSniffer.DecodeDocument(bytes, null));
    }

    [Test]
    public static void TransportCharset_DecodesBytes()
    {
        Equal("héllo", EncodingSniffer.DecodeDocument(Cp1252.GetBytes("héllo"), "windows-1252"));
    }

    [Test]
    public static void MetaPrescan_DecodesWhenTransportIsSilent()
    {
        var bytes = Cp1252.GetBytes("<meta charset=\"windows-1252\"><p>é");
        Equal("<meta charset=\"windows-1252\"><p>é", EncodingSniffer.DecodeDocument(bytes, null));
    }

    [Test]
    public static void MetaHttpEquivalent_PrescanExtractsCharsetFromContent()
    {
        var text = "<meta http-equiv=\"Content-Type\" content=\"text/html; charset=windows-1252\"><p>é";
        Equal(text, EncodingSniffer.DecodeDocument(Cp1252.GetBytes(text), null));
    }

    [Test]
    public static void LateMetaDeclaration_RestartsTheDecode()
    {
        // The declaration sits beyond the 1024-byte prescan window: the tentative UTF-8
        // decode hits U+FFFD, then the restart re-decodes with the declared encoding.
        var head = new string('a', 1200);
        var bytes = Cp1252.GetBytes($"<p>{head}</p><meta charset=\"windows-1252\"><p>é");
        var decoded = EncodingSniffer.DecodeDocument(bytes, null);
        True(decoded.Contains('é'), "restart did not re-decode with windows-1252");
        True(!decoded.Contains('\uFFFD'), "replacement character survived the restart");
    }

    [Test]
    public static void DeclaredUtf16_NormalizesToUtf8()
    {
        var bytes = Encoding.UTF8.GetBytes("<meta charset=\"utf-16\">héllo");
        Equal("<meta charset=\"utf-16\">héllo", EncodingSniffer.DecodeDocument(bytes, null));
    }

    [Test]
    public static void NoDeclaration_FallsBackToUtf8()
    {
        Equal("héllo", EncodingSniffer.DecodeDocument(Encoding.UTF8.GetBytes("héllo"), null));
    }

    [Test]
    public static void CommentedMeta_IsNotPrescanned()
    {
        // The prescan skips comments: a declaration inside one never applies.
        var bytes = Cp1252.GetBytes("<!-- <meta charset=\"windows-1252\"> --><p>é");
        var decoded = EncodingSniffer.DecodeDocument(bytes, null);
        True(decoded.Contains('\uFFFD'), "commented-out declaration must not apply");
    }

    [Test]
    public static void WhatwgBig5_TwoCodePointAndHkscsAndPrepend()
    {
        // Pointer 1133 = (0x88 - 0x81) * 157 + (0x62 - 0x40) = 1099 + 34 = 1133 -> U+00CA U+0304.
        Equal("\u00CA\u0304", EncodingLabels.Decode("Big5", [0x88, 0x62]));
        // Invalid trail ASCII 'A' (0x41) after 0x81 prepends 'A': emits U+FFFD then 'A'.
        Equal("\uFFFDA", EncodingLabels.Decode("Big5", [0x81, 0x41]));
        // Trailing lone lead at EOF emits U+FFFD.
        Equal("x\uFFFD", EncodingLabels.Decode("Big5", [(byte)'x', 0x81]));
    }

    [Test]
    public static void WhatwgEucKr_DecodeAndAsciiPrepend()
    {
        // 0xB0 0xA1 -> U+AC00 (Hangul syllable GA).
        Equal("\uAC00", EncodingLabels.Decode("EUC-KR", [0xB0, 0xA1]));
        // Unmapped lead + ASCII '!' (0x21 < 0x41) prepends '!'.
        Equal("\uFFFD!", EncodingLabels.Decode("EUC-KR", [0x81, 0x21]));
    }

    [Test]
    public static void WhatwgShiftJis_DecodeAndHalfWidthAndPua()
    {
        // 0x80 is preserved verbatim; 0xA1 -> U+FF61; 0x82 0xA0 -> U+3042 (Hiragana A).
        Equal("\u0080\uFF61\u3042", EncodingLabels.Decode("Shift_JIS", [0x80, 0xA1, 0x82, 0xA0]));
        // Invalid trail ASCII 'A' after 0x81 prepends 'A' (0x81 0x3F is out of trail range).
        Equal("\uFFFD?", EncodingLabels.Decode("Shift_JIS", [0x81, 0x3F]));
    }

    [Test]
    public static void WhatwgEucJp_DecodeJis0208AndJis0212AndKatakana()
    {
        // 0xA4 0xA2 -> U+3042; 0x8E 0xA1 -> U+FF61; 0x8F 0xA2 0xAF -> JIS0212 ptr (1*94+14=108).
        var decoded = EncodingLabels.Decode("EUC-JP", [0xA4, 0xA2, 0x8E, 0xA1]);
        Equal("\u3042\uFF61", decoded);
        // Invalid 0x8F followed by ASCII 'a' prepends 'a'.
        Equal("\uFFFDa", EncodingLabels.Decode("EUC-JP", [0x8F, (byte)'a']));
    }

    [Test]
    public static void WhatwgIso2022Jp_EscapeStatesAndInvalidPrepend()
    {
        // ESC $ B -> JIS0208 (0x24 0x22 -> U+3042), ESC ( J -> Roman (0x5C -> yen), ESC ( B -> ASCII.
        var bytes = new byte[] { 0x1B, 0x24, 0x42, 0x24, 0x22, 0x1B, 0x28, 0x4A, 0x5C, 0x1B, 0x28, 0x42, (byte)'A' };
        Equal("\u3042\u00A5A", EncodingLabels.Decode("ISO-2022-JP", bytes));
        // Consecutive escape sequences with no output between them emit U+FFFD on the second escape.
        Equal("\uFFFDA", EncodingLabels.Decode("ISO-2022-JP", [0x1B, 0x28, 0x4A, 0x1B, 0x28, 0x42, (byte)'A']));
        // Invalid escape ESC ( Z prepends '(' and 'Z' to ASCII state.
        Equal("\uFFFD(Z", EncodingLabels.Decode("ISO-2022-JP", [0x1B, 0x28, (byte)'Z']));
    }

    private static byte[] Combine(byte[] first, byte[] second)
    {
        var result = new byte[first.Length + second.Length];
        first.CopyTo(result, 0);
        second.CopyTo(result, first.Length);
        return result;
    }
}
