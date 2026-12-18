using AngleSharp.Text;
using System.Text;
using System.Text.RegularExpressions;

namespace Lite;

/// <summary>
/// REC §8.2.2.1 (determining the character encoding) over a fetched byte stream: BOM first
/// (a willful override of the transport layer), then the HTTP Content-Type charset, then a
/// prescan of the first 1024 bytes for a <c>&lt;meta charset&gt;</c> / <c>http-equiv</c>
/// declaration, then the implementation-defined default. Lite's default is UTF-8 — the 2014
/// Recommendation leaves the final fallback implementation-defined (windows-1252 is only the
/// suggested locale default), and a UTF-8 default keeps undeclared ASCII documents
/// byte-faithful.
///
/// When the confidence is tentative (prescan or default), the decoded text is also scanned
/// for a declaration beyond the prescan window: a browser's parser restarts on a late meta
/// (§8.2.5.4's meta handling re-decodes the raw bytes and re-parses the document), and the
/// load-time equivalent is re-decoding before the string pipeline starts — the observable
/// end state (the document text) is what a browser's restart converges to. A meta-declared
/// UTF-16 is normalized to UTF-8 per the encoding-change rules: bytes that reached the meta
/// tokenized as the tentative encoding, so they cannot be UTF-16.
/// </summary>
internal static class EncodingSniffer
{
    private const int PrescanLimit = 1024;

    static EncodingSniffer()
    {
        // The code-pages encodings (windows-125x, shift_jis, ...) are not part of the Linux
        // default encoding set; without the provider, TextEncoding's static fields silently
        // bake in UTF-8 fallbacks for every one of those labels. Registering here (before
        // the first TextEncoding touch through this class) keeps the sniff identical on the
        // Linux CI job.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    /// <summary>Extracts a charset label from a Content-Type-style content attribute value.</summary>
    private static readonly Regex CharsetInContentType =
        new(@"charset\s*=\s*[""']?([A-Za-z0-9_.:\-]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    internal static string DecodeDocument(byte[] bytes, string? transportCharset) =>
        DecodeDocumentWithEncoding(bytes, transportCharset).Text;

    /// <summary>The §8.2.2.1 algorithm plus the encoding it decided on: document.characterSet
    /// reports the canonical name of whatever actually decoded the bytes (BOM, transport
    /// charset, meta prescan, or the UTF-8 default with its late-declaration restart).</summary>
    internal static (string Text, string Charset) DecodeDocumentWithEncoding(byte[] bytes, string? transportCharset)
    {
        // BOM (certain): UTF-8, UTF-16 LE/BE. The mark is consumed — input preprocessing
        // drops it from the stream.
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return (TextEncoding.Utf8.GetString(bytes, 3, bytes.Length - 3), "UTF-8");
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return (TextEncoding.Utf16Le.GetString(bytes, 2, bytes.Length - 2), "UTF-16LE");
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return (TextEncoding.Utf16Be.GetString(bytes, 2, bytes.Length - 2), "UTF-16BE");

        // Transport layer (certain), when the label resolves.
        if (ResolveTransport(transportCharset) is { } transport)
            return (DecodeResolved(transport, bytes), transport.Name);

        // Prescan of the first 1024 bytes (tentative). A meta-declared UTF-16 decodes as
        // UTF-8 (the encoding-change rule), so the reported name follows the decode.
        if (PrescanCharset(bytes, PrescanLimit) is { } sniffed && ResolveMeta(sniffed) is { } metaEncoding)
            return (DecodeResolved(metaEncoding, bytes), metaEncoding.Name);

        // Implementation-defined default (tentative): UTF-8, with the late-declaration
        // restart applied over the full byte walk (the same comment-aware walker, so a
        // declaration inside <!-- ... --> never applies — the same discrimination a
        // browser's tokenizer makes before its encoding change). A late declaration that
        // resolves to UTF-8 is the tentative decode itself, so no restart is needed.
        var html = TextEncoding.Utf8.GetString(bytes);
        if (PrescanCharset(bytes, bytes.Length) is { } declared &&
            ResolveMeta(declared) is { } declaredEncoding &&
            declaredEncoding.Name != EncodingNames.Utf8)
        {
            return (DecodeResolved(declaredEncoding, bytes), declaredEncoding.Name);
        }

        return (html, EncodingNames.Utf8);
    }

    private static string DecodeResolved(ResolvedEncoding resolved, byte[] bytes) =>
        EncodingLabels.Decode(resolved.Name, bytes);

    /// <summary>A resolved declaration: the canonical Encoding Standard name that
    /// document.characterSet reports, and the decoder for it.</summary>
    private readonly record struct ResolvedEncoding(string Name);

    /// <summary>Resolves a transport-layer label through the standard's label table (a
    /// "utf-16" Content-Type decodes as UTF-16LE per its label; the UTF-16 to UTF-8 remap is a
    /// meta-declaration rule, not a transport one).</summary>
    private static ResolvedEncoding? ResolveTransport(string? label)
    {
        if (EncodingLabels.CanonicalName(label) is not { } name) return null;
        return new ResolvedEncoding(name);
    }

    /// <summary>Resolves a meta-declared label: the canonical name plus its decoder, with the
    /// encoding-change rules that a meta declaration has to obey — a declared UTF-16 decodes as
    /// UTF-8, and a declared <c>x-user-defined</c> decodes as windows-1252. Unknown labels yield
    /// null (the declaration is ignored); the replacement encoding keeps its name (characterSet
    /// reports "replacement") while its decoder emits a single replacement character.</summary>
    private static ResolvedEncoding? ResolveMeta(string? label)
    {
        if (EncodingLabels.CanonicalName(label) is not { } name) return null;
        if (name is "UTF-16LE" or "UTF-16BE") return new ResolvedEncoding(EncodingNames.Utf8);

        // x-user-defined is the standard's <em>user override</em> encoding: it exists so a person
        // can force a byte-preserving 0x80..0xFF mapping from a browser menu, and it is not
        // selectable from in-band content. Both the prescan and the "change the encoding" step
        // therefore rewrite it to windows-1252 (the fallback encoding), which is why
        // dom/nodes/Document-characterSet-normalization-2.html lists "x-user-defined" among
        // windows-1252's <meta> labels. The rule is about the <b>declaration</b> only: a transport
        // label of x-user-defined still decodes as x-user-defined (U+F780..U+F7FF), which is what
        // ResolveTransport does and what EncodingSnifferTests pins.
        if (name == "x-user-defined") return new ResolvedEncoding("windows-1252");

        return new ResolvedEncoding(name);
    }

    // ----- the prescan: a byte-level walk that honors comments, bogus comments, quoted
    // ----- attribute values and non-meta tags, returning the first resolvable charset
    // ----- declaration within <paramref name="limit"/> bytes. Known simplification vs the
    // ----- parser's own meta discovery: markup-looking text inside script/textarea content
    // ----- is not discriminated (the full-document restart pass walks the same way).

    private static string? PrescanCharset(byte[] bytes, int limit)
    {
        limit = Math.Min(bytes.Length, limit);
        var position = 0;
        while (position < limit)
        {
            if (bytes[position] != (byte)'<')
            {
                position++;
                continue;
            }

            if (position + 1 >= limit) return null;
            var next = bytes[position + 1];
            if (next == (byte)'!')
            {
                if (ContinuesWith(bytes, limit, position + 2, "--"))
                {
                    var end = IndexOfMarker(bytes, limit, position + 4, "-->");
                    if (end < 0) return null;
                    position = end + 3;
                }
                else
                {
                    var end = IndexOfMarker(bytes, limit, position + 2, ">");
                    if (end < 0) return null;
                    position = end + 1;
                }
            }
            else if (next == (byte)'?' || next == (byte)'/')
            {
                // <? and </ both run to the next > (end tags carry no attribute values the
                // prescan reads; a quoted > inside one only delays the walk).
                var end = IndexOfMarker(bytes, limit, position + 1, ">");
                if (end < 0) return null;
                position = end + 1;
            }
            else if (IsAsciiAlpha(next))
            {
                var tag = ReadTagName(bytes, ref position, limit);
                if (tag is null) return null;
                var isMeta = tag.Equals("meta", StringComparison.OrdinalIgnoreCase);
                string? content = null, httpEquiv = null;
                while (true)
                {
                    SkipAttributeSeparators(bytes, ref position, limit);
                    if (position >= limit) return null;
                    if (bytes[position] == (byte)'>') { position++; break; }
                    if (bytes[position] == (byte)'=') position++; // stray equals before a name
                    var name = ReadAttributeName(bytes, ref position, limit);
                    if (name is null) return null;
                    SkipAttributeSeparators(bytes, ref position, limit);
                    var value = "";
                    if (position < limit && bytes[position] == (byte)'=')
                    {
                        position++;
                        SkipAttributeSeparators(bytes, ref position, limit);
                        if (position >= limit) return null;
                        value = ReadAttributeValue(bytes, ref position, limit);
                    }
                    if (!isMeta) continue;
                    if (name.Equals("charset", StringComparison.OrdinalIgnoreCase))
                    {
                        if (ResolveMeta(value) is not null) return value;
                    }
                    else if (name.Equals("content", StringComparison.OrdinalIgnoreCase)) content = value;
                    else if (name.Equals("http-equiv", StringComparison.OrdinalIgnoreCase)) httpEquiv = value;
                }
                if (isMeta && content is not null &&
                    httpEquiv?.Trim().Equals("content-type", StringComparison.OrdinalIgnoreCase) == true &&
                    CharsetInContentType.Match(content) is { Success: true } byContent &&
                    ResolveMeta(byContent.Groups[1].Value) is not null)
                {
                    return byContent.Groups[1].Value;
                }
            }
            else
            {
                // < followed by anything else is text: one byte forward.
                position++;
            }
        }

        return null;
    }

    private static bool IsAsciiAlpha(byte b) => b is >= (byte)'a' and <= (byte)'z' or >= (byte)'A' and <= (byte)'Z';

    private static string? ReadTagName(byte[] bytes, ref int position, int limit)
    {
        position++; // past '<'
        var start = position;
        while (position < limit)
        {
            var b = bytes[position];
            if (b is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\f' or (byte)'/' or (byte)'>')
                return Encoding.ASCII.GetString(bytes, start, position - start);
            position++;
        }
        return null;
    }

    private static string? ReadAttributeName(byte[] bytes, ref int position, int limit)
    {
        var start = position;
        while (position < limit)
        {
            var b = bytes[position];
            if (b is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\f' or (byte)'/' or (byte)'=' or (byte)'>')
                break;
            position++;
        }
        return position == start ? null : Encoding.ASCII.GetString(bytes, start, position - start);
    }

    private static string ReadAttributeValue(byte[] bytes, ref int position, int limit)
    {
        var quote = bytes[position] is (byte)'"' or (byte)'\'' ? bytes[position] : (byte)0;
        if (quote != 0) position++;
        var start = position;
        while (position < limit)
        {
            var b = bytes[position];
            if (quote != 0 ? b == quote : b is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\f' or (byte)'>')
                break;
            position++;
        }
        var value = Encoding.ASCII.GetString(bytes, start, position - start);
        if (quote != 0 && position < limit) position++; // past the closing quote
        return value;
    }

    private static void SkipAttributeSeparators(byte[] bytes, ref int position, int limit)
    {
        while (position < limit && bytes[position] is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\f' or (byte)'/')
            position++;
    }

    private static bool ContinuesWith(byte[] bytes, int limit, int at, string marker)
    {
        if (at < 0 || at + marker.Length > limit) return false;
        for (var i = 0; i < marker.Length; i++)
            if (bytes[at + i] != (byte)marker[i]) return false;
        return true;
    }

    private static int IndexOfMarker(byte[] bytes, int limit, int from, string marker)
    {
        for (var i = Math.Max(from, 0); i + marker.Length <= limit; i++)
        {
            var matches = true;
            for (var j = 0; j < marker.Length && matches; j++)
                matches = bytes[i + j] == (byte)marker[j];
            if (matches) return i;
        }
        return -1;
    }
}
