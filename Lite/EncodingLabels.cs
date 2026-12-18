using System.Text;

namespace Lite;

/// <summary>
/// The Encoding Standard's label table (labels column to name column): every legacy spelling a
/// platform might not know natively ? "koi8-ru", "csisolatin6", "x-sjis", "gb_2312-80" ? resolves
/// to the canonical name the standard gives it, which is what document.characterSet reports and
/// what the decoder is chosen by. A label outside the table is not an encoding (the HTML
/// prescan ignores the declaration), so resolution returns null.
/// </summary>
internal static class EncodingLabels
{
    private static readonly Dictionary<string, string> CanonicalByLabel = new(StringComparer.OrdinalIgnoreCase)
    {
        ["big5"] = "Big5",
        ["big5-hkscs"] = "Big5",
        ["cn-big5"] = "Big5",
        ["csbig5"] = "Big5",
        ["x-x-big5"] = "Big5",
        ["cseucpkdfmtjapanese"] = "EUC-JP",
        ["euc-jp"] = "EUC-JP",
        ["x-euc-jp"] = "EUC-JP",
        ["cseuckr"] = "EUC-KR",
        ["csksc56011987"] = "EUC-KR",
        ["euc-kr"] = "EUC-KR",
        ["iso-ir-149"] = "EUC-KR",
        ["korean"] = "EUC-KR",
        ["ks_c_5601-1987"] = "EUC-KR",
        ["ks_c_5601-1989"] = "EUC-KR",
        ["ksc5601"] = "EUC-KR",
        ["ksc_5601"] = "EUC-KR",
        ["windows-949"] = "EUC-KR",
        ["chinese"] = "GBK",
        ["csgb2312"] = "GBK",
        ["csiso58gb231280"] = "GBK",
        ["gb2312"] = "GBK",
        ["gb_2312"] = "GBK",
        ["gb_2312-80"] = "GBK",
        ["gbk"] = "GBK",
        ["iso-ir-58"] = "GBK",
        ["x-gbk"] = "GBK",
        ["866"] = "IBM866",
        ["cp866"] = "IBM866",
        ["csibm866"] = "IBM866",
        ["ibm866"] = "IBM866",
        ["csiso2022jp"] = "ISO-2022-JP",
        ["iso-2022-jp"] = "ISO-2022-JP",
        ["csisolatin6"] = "ISO-8859-10",
        ["iso-8859-10"] = "ISO-8859-10",
        ["iso-ir-157"] = "ISO-8859-10",
        ["iso8859-10"] = "ISO-8859-10",
        ["iso885910"] = "ISO-8859-10",
        ["l6"] = "ISO-8859-10",
        ["latin6"] = "ISO-8859-10",
        ["iso-8859-13"] = "ISO-8859-13",
        ["iso8859-13"] = "ISO-8859-13",
        ["iso885913"] = "ISO-8859-13",
        ["iso-8859-14"] = "ISO-8859-14",
        ["iso8859-14"] = "ISO-8859-14",
        ["iso885914"] = "ISO-8859-14",
        ["csisolatin9"] = "ISO-8859-15",
        ["iso-8859-15"] = "ISO-8859-15",
        ["iso8859-15"] = "ISO-8859-15",
        ["iso885915"] = "ISO-8859-15",
        ["iso_8859-15"] = "ISO-8859-15",
        ["l9"] = "ISO-8859-15",
        ["iso-8859-16"] = "ISO-8859-16",
        ["csisolatin2"] = "ISO-8859-2",
        ["iso-8859-2"] = "ISO-8859-2",
        ["iso-ir-101"] = "ISO-8859-2",
        ["iso8859-2"] = "ISO-8859-2",
        ["iso88592"] = "ISO-8859-2",
        ["iso_8859-2"] = "ISO-8859-2",
        ["iso_8859-2:1987"] = "ISO-8859-2",
        ["l2"] = "ISO-8859-2",
        ["latin2"] = "ISO-8859-2",
        ["csisolatin3"] = "ISO-8859-3",
        ["iso-8859-3"] = "ISO-8859-3",
        ["iso-ir-109"] = "ISO-8859-3",
        ["iso8859-3"] = "ISO-8859-3",
        ["iso88593"] = "ISO-8859-3",
        ["iso_8859-3"] = "ISO-8859-3",
        ["iso_8859-3:1988"] = "ISO-8859-3",
        ["l3"] = "ISO-8859-3",
        ["latin3"] = "ISO-8859-3",
        ["csisolatin4"] = "ISO-8859-4",
        ["iso-8859-4"] = "ISO-8859-4",
        ["iso-ir-110"] = "ISO-8859-4",
        ["iso8859-4"] = "ISO-8859-4",
        ["iso88594"] = "ISO-8859-4",
        ["iso_8859-4"] = "ISO-8859-4",
        ["iso_8859-4:1988"] = "ISO-8859-4",
        ["l4"] = "ISO-8859-4",
        ["latin4"] = "ISO-8859-4",
        ["csisolatincyrillic"] = "ISO-8859-5",
        ["cyrillic"] = "ISO-8859-5",
        ["iso-8859-5"] = "ISO-8859-5",
        ["iso-ir-144"] = "ISO-8859-5",
        ["iso8859-5"] = "ISO-8859-5",
        ["iso88595"] = "ISO-8859-5",
        ["iso_8859-5"] = "ISO-8859-5",
        ["iso_8859-5:1988"] = "ISO-8859-5",
        ["arabic"] = "ISO-8859-6",
        ["asmo-708"] = "ISO-8859-6",
        ["csiso88596e"] = "ISO-8859-6",
        ["csiso88596i"] = "ISO-8859-6",
        ["csisolatinarabic"] = "ISO-8859-6",
        ["ecma-114"] = "ISO-8859-6",
        ["iso-8859-6"] = "ISO-8859-6",
        ["iso-8859-6-e"] = "ISO-8859-6",
        ["iso-8859-6-i"] = "ISO-8859-6",
        ["iso-ir-127"] = "ISO-8859-6",
        ["iso8859-6"] = "ISO-8859-6",
        ["iso88596"] = "ISO-8859-6",
        ["iso_8859-6"] = "ISO-8859-6",
        ["iso_8859-6:1987"] = "ISO-8859-6",
        ["csisolatingreek"] = "ISO-8859-7",
        ["ecma-118"] = "ISO-8859-7",
        ["elot_928"] = "ISO-8859-7",
        ["greek"] = "ISO-8859-7",
        ["greek8"] = "ISO-8859-7",
        ["iso-8859-7"] = "ISO-8859-7",
        ["iso-ir-126"] = "ISO-8859-7",
        ["iso8859-7"] = "ISO-8859-7",
        ["iso88597"] = "ISO-8859-7",
        ["iso_8859-7"] = "ISO-8859-7",
        ["iso_8859-7:1987"] = "ISO-8859-7",
        ["sun_eu_greek"] = "ISO-8859-7",
        ["csiso88598e"] = "ISO-8859-8",
        ["csisolatinhebrew"] = "ISO-8859-8",
        ["hebrew"] = "ISO-8859-8",
        ["iso-8859-8"] = "ISO-8859-8",
        ["iso-8859-8-e"] = "ISO-8859-8",
        ["iso-ir-138"] = "ISO-8859-8",
        ["iso8859-8"] = "ISO-8859-8",
        ["iso88598"] = "ISO-8859-8",
        ["iso_8859-8"] = "ISO-8859-8",
        ["iso_8859-8:1988"] = "ISO-8859-8",
        ["visual"] = "ISO-8859-8",
        ["csiso88598i"] = "ISO-8859-8-I",
        ["iso-8859-8-i"] = "ISO-8859-8-I",
        ["logical"] = "ISO-8859-8-I",
        ["cskoi8r"] = "KOI8-R",
        ["koi"] = "KOI8-R",
        ["koi8"] = "KOI8-R",
        ["koi8-r"] = "KOI8-R",
        ["koi8_r"] = "KOI8-R",
        ["koi8-ru"] = "KOI8-U",
        ["koi8-u"] = "KOI8-U",
        ["csshiftjis"] = "Shift_JIS",
        ["ms932"] = "Shift_JIS",
        ["ms_kanji"] = "Shift_JIS",
        ["shift-jis"] = "Shift_JIS",
        ["shift_jis"] = "Shift_JIS",
        ["sjis"] = "Shift_JIS",
        ["windows-31j"] = "Shift_JIS",
        ["x-sjis"] = "Shift_JIS",
        ["unicode-1-1-utf-8"] = "UTF-8",
        ["unicode11utf8"] = "UTF-8",
        ["unicode20utf8"] = "UTF-8",
        ["x-unicode20utf8"] = "UTF-8",
        ["utf-8"] = "UTF-8",
        ["utf8"] = "UTF-8",
        // UTF-16 is a real encoding of the standard, not a UTF-8 spelling: only the *meta*
        // declaration is normalized to UTF-8 (the encoding-change rule), which is applied by
        // the prescan resolver, not here. A transport charset that says utf-16 decodes as
        // UTF-16LE exactly as its label says.
        ["utf-16"] = "UTF-16LE",
        ["utf-16le"] = "UTF-16LE",
        ["csunicode"] = "UTF-16LE",
        ["iso-10646-ucs-2"] = "UTF-16LE",
        ["ucs-2"] = "UTF-16LE",
        ["unicode"] = "UTF-16LE",
        ["unicodefeff"] = "UTF-16LE",
        ["utf-16be"] = "UTF-16BE",
        ["unicodefffe"] = "UTF-16BE",
        ["gb18030"] = "gb18030",
        ["csmacintosh"] = "macintosh",
        ["mac"] = "macintosh",
        ["macintosh"] = "macintosh",
        ["x-mac-roman"] = "macintosh",
        ["csiso2022kr"] = "replacement",
        ["hz-gb-2312"] = "replacement",
        ["iso-2022-cn"] = "replacement",
        ["iso-2022-cn-ext"] = "replacement",
        ["iso-2022-kr"] = "replacement",
        ["replacement"] = "replacement",
        ["cp1250"] = "windows-1250",
        ["windows-1250"] = "windows-1250",
        ["x-cp1250"] = "windows-1250",
        ["cp1251"] = "windows-1251",
        ["windows-1251"] = "windows-1251",
        ["x-cp1251"] = "windows-1251",
        ["ansi_x3.4-1968"] = "windows-1252",
        ["ascii"] = "windows-1252",
        ["cp1252"] = "windows-1252",
        ["cp819"] = "windows-1252",
        ["csisolatin1"] = "windows-1252",
        ["ibm819"] = "windows-1252",
        ["iso-8859-1"] = "windows-1252",
        ["iso-ir-100"] = "windows-1252",
        ["iso8859-1"] = "windows-1252",
        ["iso88591"] = "windows-1252",
        ["iso_8859-1"] = "windows-1252",
        ["iso_8859-1:1987"] = "windows-1252",
        ["l1"] = "windows-1252",
        ["latin1"] = "windows-1252",
        ["us-ascii"] = "windows-1252",
        ["windows-1252"] = "windows-1252",
        ["x-cp1252"] = "windows-1252",
        ["cp1253"] = "windows-1253",
        ["windows-1253"] = "windows-1253",
        ["x-cp1253"] = "windows-1253",
        ["cp1254"] = "windows-1254",
        ["csisolatin5"] = "windows-1254",
        ["iso-8859-9"] = "windows-1254",
        ["iso-ir-148"] = "windows-1254",
        ["iso8859-9"] = "windows-1254",
        ["iso88599"] = "windows-1254",
        ["iso_8859-9"] = "windows-1254",
        ["iso_8859-9:1989"] = "windows-1254",
        ["l5"] = "windows-1254",
        ["latin5"] = "windows-1254",
        ["windows-1254"] = "windows-1254",
        ["x-cp1254"] = "windows-1254",
        ["cp1255"] = "windows-1255",
        ["windows-1255"] = "windows-1255",
        ["x-cp1255"] = "windows-1255",
        ["cp1256"] = "windows-1256",
        ["windows-1256"] = "windows-1256",
        ["x-cp1256"] = "windows-1256",
        ["cp1257"] = "windows-1257",
        ["windows-1257"] = "windows-1257",
        ["x-cp1257"] = "windows-1257",
        ["cp1258"] = "windows-1258",
        ["windows-1258"] = "windows-1258",
        ["x-cp1258"] = "windows-1258",
        ["dos-874"] = "windows-874",
        ["iso-8859-11"] = "windows-874",
        ["iso8859-11"] = "windows-874",
        ["iso885911"] = "windows-874",
        ["tis-620"] = "windows-874",
        ["windows-874"] = "windows-874",
        ["x-mac-cyrillic"] = "x-mac-cyrillic",
        ["x-mac-ukrainian"] = "x-mac-cyrillic",
        // x-user-defined is its own encoding of the standard (U+F780..U+F7FF for the high
        // half), not a spelling of windows-1252; document.characterSet must say so.
        ["x-user-defined"] = "x-user-defined",
    };

    /// <summary>The canonical name for a label, or null when the label names no encoding.</summary>
    internal static string? CanonicalName(string? label) =>
        label is not null && CanonicalByLabel.TryGetValue(label.Trim(), out var name) ? name : null;

    /// <summary>How many labels the table resolves. The standard's table has 228; the number is
    /// asserted by the unit suite so a row cannot go missing silently (it had 218 once).</summary>
    internal static int LabelCount => CanonicalByLabel.Count;

    /// <summary>Decodes <paramref name="bytes"/> using the WHATWG Encoding Standard decoder for
    /// <paramref name="canonicalName"/>. The five legacy multi-byte encodings whose Windows/.NET
    /// codepages diverge from the standard (Big5, EUC-KR, Shift_JIS, EUC-JP, ISO-2022-JP) use
    /// our spec-exact <see cref="Lite.Encoding.WhatwgLegacyDecoders"/> tables; the two encodings
    /// with no code page at all (<c>replacement</c>, <c>x-user-defined</c>) are decoded here;
    /// everything else delegates to <see cref="EncodingFor"/>.</summary>
    internal static string Decode(string canonicalName, byte[] bytes)
    {
        if (WhatwgLegacyDecoders.TryDecode(canonicalName, bytes, out var text))
            return text;
        // §14.1 replacement: every non-empty input decodes to exactly one U+FFFD and stops.
        if (canonicalName == "replacement")
            return bytes.Length == 0 ? string.Empty : "\uFFFD";
        if (canonicalName == "x-user-defined")
            return DecodeXUserDefined(bytes);
        return (EncodingFor(canonicalName) ?? System.Text.Encoding.UTF8).GetString(bytes);
    }

    /// <summary>§15.1 x-user-defined: ASCII bytes decode as themselves, 0x80..0xFF become
    /// U+F780..U+F7FF (the private-use window that keeps the byte value recoverable).</summary>
    private static string DecodeXUserDefined(ReadOnlySpan<byte> bytes)
    {
        var chars = new char[bytes.Length];
        for (var i = 0; i < bytes.Length; i++)
            chars[i] = bytes[i] < 0x80 ? (char)bytes[i] : (char)(0xF780 + bytes[i] - 0x80);
        return new string(chars);
    }

    /// <summary>A decoder for a canonical name. <c>replacement</c> and <c>x-user-defined</c> have
    /// no code page (they are decoded by <see cref="Decode"/>); the rare ISO-8859-10/14 pages the
    /// framework does not ship decode as UTF-8: their documents are ASCII in practice, and the
    /// reported characterSet keeps the canonical name either way.</summary>
    internal static Encoding? EncodingFor(string canonicalName)
    {
        var codePage = canonicalName switch
        {
            "UTF-8" => 65001,
            "UTF-16LE" => 1200,
            "UTF-16BE" => 1201,
            "IBM866" => 866,
            "ISO-8859-2" => 28592,
            "ISO-8859-3" => 28593,
            "ISO-8859-4" => 28594,
            "ISO-8859-5" => 28595,
            "ISO-8859-6" => 28596,
            "ISO-8859-7" => 28597,
            "ISO-8859-8" => 28598,
            "ISO-8859-8-I" => 38598,
            "ISO-8859-10" => 28600,
            "ISO-8859-13" => 28603,
            "ISO-8859-14" => 28604,
            "ISO-8859-15" => 28605,
            "ISO-8859-16" => 28606,
            "KOI8-R" => 20866,
            "KOI8-U" => 21866,
            "macintosh" => 10000,
            "windows-874" => 874,
            "windows-1250" => 1250,
            "windows-1251" => 1251,
            "windows-1252" => 1252,
            "windows-1253" => 1253,
            "windows-1254" => 1254,
            "windows-1255" => 1255,
            "windows-1256" => 1256,
            "windows-1257" => 1257,
            "windows-1258" => 1258,
            "x-mac-cyrillic" => 10007,
            "GBK" => 936,
            "gb18030" => 54936,
            "Big5" => 950,
            "EUC-JP" => 51932,
            "ISO-2022-JP" => 50220,
            "Shift_JIS" => 932,
            "EUC-KR" => 949,
            _ => 65001,
        };
        try { return Encoding.GetEncoding(codePage); }
        catch (ArgumentException) { return Encoding.UTF8; }
        catch (NotSupportedException) { return Encoding.UTF8; }
    }
}
