using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// The two encoding rules that only a <em>declaration</em> has to obey, and the one encoding that
/// must survive them: <c>x-user-defined</c>.
/// </summary>
/// <remarks>
/// <para>
/// Batch 1's label table made <c>x-user-defined</c> resolve to its own encoding, which is correct —
/// it is the Encoding Standard's user-override encoding, and a document decoded with it must report
/// <c>x-user-defined</c>. What broke is the <em>meta</em> step: an in-band declaration may not turn
/// the user override on, so <c>&lt;meta charset=x-user-defined&gt;</c> has to select windows-1252
/// and leave <c>document.characterSet</c> there. That is the assertion in
/// <c>dom/nodes/Document-characterSet-normalization-2.html</c> line 68 ("As we use &lt;meta&gt;,
/// x-user-defined will map to windows-1252 per …#documentEncoding"), and it has the same shape as
/// the UTF-16 rule that was already implemented — a declared UTF-16 decodes as UTF-8.
/// </para>
/// <para>
/// The pair of claims is what makes this a fix and not a fold-back: <b>declaration</b> remaps,
/// <b>transport</b> does not, and the decoder still maps 0x80..0xFF to U+F780..U+F7FF.
/// </para>
/// </remarks>
public static class EncodingSnifferMetaTests
{
    private static byte[] Bytes(string ascii) => System.Text.Encoding.ASCII.GetBytes(ascii);

    [Test]
    public static void MetaXUserDefined_SelectsWindows1252()
    {
        // 0xE9 is one byte: windows-1252 ends it at U+00E9, x-user-defined at U+F7E9.
        var document = Combine(Bytes("<meta charset=\"x-user-defined\"><p>"), [(byte)0xE9]);

        var (text, charset) = EncodingSniffer.DecodeDocumentWithEncoding(document, null);

        Equal("windows-1252", charset);
        True(text.Contains('\u00E9'), "the byte must decode as windows-1252's U+00E9");
        True(!text.Contains('\uF7E9'), "the user-override mapping must not be selected by a declaration");
    }

    [Test]
    public static void MetaXUserDefined_PastThePrescanWindow_AlsoRemaps()
    {
        // The declaration sits past the 1024-byte prescan window, so only the full-document meta
        // discovery reaches it — the second path through the same rule, which is why the rule lives
        // in ResolveMeta and not in the prescan.
        var head = "<!doctype html><p>" + new string('x', 1200);
        var (_, charset) = EncodingSniffer.DecodeDocumentWithEncoding(
            Bytes(head + "<meta charset=x-user-defined>"), null);

        Equal("windows-1252", charset);
    }

    [Test]
    public static void TransportXUserDefined_StillDecodesAsItself()
    {
        // A transport label is not a declaration: the override encoding stays selectable there, and
        // its decoder is the standard's one. Folding it back to windows-1252 globally was the old
        // bug, and the document.characterSet evidence for it is what batch 1 added.
        var (_, charset) = EncodingSniffer.DecodeDocumentWithEncoding(Bytes("<p>x"), "x-user-defined");
        Equal("x-user-defined", charset);

        Equal("\uF780", EncodingLabels.Decode("x-user-defined", [0x80]));
        Equal("\uF7FF", EncodingLabels.Decode("x-user-defined", [0xFF]));
        Equal("A\uF7E9", EncodingLabels.Decode("x-user-defined", [(byte)'A', (byte)0xE9]));
    }

    [Test]
    public static void MetaUtf16_StillDecodesAsUtf8()
    {
        // The rule x-user-defined now sits beside, kept in the same file so the pair cannot drift: a
        // declared UTF-16 is UTF-8, while the transport label "utf-16" stays UTF-16LE.
        var (_, metaCharset) = EncodingSniffer.DecodeDocumentWithEncoding(
            Bytes("<meta charset=\"utf-16\"><p>x"), null);
        Equal("UTF-8", metaCharset);

        var (_, transportCharset) = EncodingSniffer.DecodeDocumentWithEncoding(
            [0xFF, 0xFE, (byte)'<', 0, (byte)'p', 0], "utf-16");
        Equal("UTF-16LE", transportCharset);
    }

    private static byte[] Combine(byte[] first, byte[] second)
    {
        var result = new byte[first.Length + second.Length];
        first.CopyTo(result, 0);
        second.CopyTo(result, first.Length);
        return result;
    }
}
