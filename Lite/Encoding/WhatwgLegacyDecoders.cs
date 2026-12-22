using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Lite;

/// <summary>
/// Spec-exact WHATWG Encoding Standard decoders for the five legacy multi-byte encodings
/// whose Windows/.NET codepage tables diverge from the standard:
/// Big5, EUC-KR, Shift_JIS, EUC-JP, and ISO-2022-JP.
///
/// Index tables are embedded as gzipped little-endian int32 arrays generated from the pinned
/// WHATWG/WPT tables by <c>scripts/gen-whatwg-encoding-tables.py</c> and loaded lazily on
/// first use.
/// </summary>
internal static class WhatwgLegacyDecoders
{
    private const char ReplacementChar = '\uFFFD';
    private const int Eof = -1;

    private static readonly Lazy<int[]> Big5Index = new(() => LoadTable("big5.bin.gz"));
    private static readonly Lazy<int[]> EucKrIndex = new(() => LoadTable("euckr.bin.gz"));
    private static readonly Lazy<int[]> Jis0208Index = new(() => LoadTable("jis0208.bin.gz"));
    private static readonly Lazy<int[]> Jis0212Index = new(() => LoadTable("jis0212.bin.gz"));

    // The decoders' own tables, exposed as pointer → code point arrays so the encoders in
    // WhatwgEncoders can invert exactly the index the standard pairs each encoder with (rather
    // than a second copy that could drift).
    internal static int[] Big5 => Big5Index.Value;
    internal static int[] EucKr => EucKrIndex.Value;
    internal static int[] Jis0208 => Jis0208Index.Value;
    internal static int[] Jis0212 => Jis0212Index.Value;

    internal static bool TryDecode(string canonicalName, ReadOnlySpan<byte> bytes, out string text)
    {
        switch (canonicalName)
        {
            case "Big5":
                text = DecodeBig5(bytes);
                return true;
            case "EUC-KR":
                text = DecodeEucKr(bytes);
                return true;
            case "Shift_JIS":
                text = DecodeShiftJis(bytes);
                return true;
            case "EUC-JP":
                text = DecodeEucJp(bytes);
                return true;
            case "ISO-2022-JP":
                text = DecodeIso2022Jp(bytes);
                return true;
            default:
                text = string.Empty;
                return false;
        }
    }

    /// <summary>WHATWG Encoding Standard §11.2.1 Big5 decoder.</summary>
    internal static string DecodeBig5(ReadOnlySpan<byte> bytes)
    {
        var table = Big5Index.Value;
        var sb = new StringBuilder(bytes.Length);
        var lead = 0;
        var i = 0;

        while (true)
        {
            var b = i < bytes.Length ? bytes[i++] : Eof;

            if (b == Eof)
            {
                if (lead != 0) sb.Append(ReplacementChar);
                break;
            }

            if (lead != 0)
            {
                var prevLead = lead;
                lead = 0;
                var ptr = -1;
                var offset = b < 0x7F ? 0x40 : 0x62;
                if ((b >= 0x40 && b <= 0x7E) || (b >= 0xA1 && b <= 0xFE))
                    ptr = (prevLead - 0x81) * 157 + (b - offset);

                // Special two-code-point mappings in the WHATWG Big5 decoder.
                switch (ptr)
                {
                    case 1133: sb.Append("\u00CA\u0304"); continue;
                    case 1135: sb.Append("\u00CA\u030C"); continue;
                    case 1164: sb.Append("\u00EA\u0304"); continue;
                    case 1166: sb.Append("\u00EA\u030C"); continue;
                }

                var cp = (uint)ptr < (uint)table.Length ? table[ptr] : 0;
                if (cp != 0)
                {
                    AppendCodePoint(sb, cp);
                    continue;
                }

                if (b <= 0x7F) i--;
                sb.Append(ReplacementChar);
                continue;
            }

            if (b <= 0x7F)
            {
                sb.Append((char)b);
                continue;
            }

            if (b >= 0x81 && b <= 0xFE)
            {
                lead = b;
                continue;
            }

            sb.Append(ReplacementChar);
        }

        return sb.ToString();
    }

    /// <summary>WHATWG Encoding Standard §13.1.1 EUC-KR decoder.</summary>
    internal static string DecodeEucKr(ReadOnlySpan<byte> bytes)
    {
        var table = EucKrIndex.Value;
        var sb = new StringBuilder(bytes.Length);
        var lead = 0;
        var i = 0;

        while (true)
        {
            var b = i < bytes.Length ? bytes[i++] : Eof;

            if (b == Eof)
            {
                if (lead != 0) sb.Append(ReplacementChar);
                break;
            }

            if (lead != 0)
            {
                var prevLead = lead;
                lead = 0;
                var ptr = b >= 0x41 && b <= 0xFE
                    ? (prevLead - 0x81) * 190 + (b - 0x41)
                    : -1;

                var cp = (uint)ptr < (uint)table.Length ? table[ptr] : 0;
                if (cp != 0)
                {
                    AppendCodePoint(sb, cp);
                    continue;
                }

                if (b <= 0x7F) i--;
                sb.Append(ReplacementChar);
                continue;
            }

            if (b <= 0x7F)
            {
                sb.Append((char)b);
                continue;
            }

            if (b >= 0x81 && b <= 0xFE)
            {
                lead = b;
                continue;
            }

            sb.Append(ReplacementChar);
        }

        return sb.ToString();
    }

    /// <summary>WHATWG Encoding Standard §12.3.1 Shift_JIS decoder.</summary>
    internal static string DecodeShiftJis(ReadOnlySpan<byte> bytes)
    {
        var table = Jis0208Index.Value;
        var sb = new StringBuilder(bytes.Length);
        var lead = 0;
        var i = 0;

        while (true)
        {
            var b = i < bytes.Length ? bytes[i++] : Eof;

            if (b == Eof)
            {
                if (lead != 0) sb.Append(ReplacementChar);
                break;
            }

            if (lead != 0)
            {
                var prevLead = lead;
                lead = 0;
                var ptr = -1;
                var offset = b < 0x7F ? 0x40 : 0x41;
                var leadOffset = prevLead < 0xA0 ? 0x81 : 0xC1;
                if ((b >= 0x40 && b <= 0x7E) || (b >= 0x80 && b <= 0xFC))
                    ptr = (prevLead - leadOffset) * 188 + (b - offset);

                if (ptr >= 8836 && ptr <= 10715)
                {
                    sb.Append((char)(0xE000 + ptr - 8836));
                    continue;
                }

                var cp = (uint)ptr < (uint)table.Length ? table[ptr] : 0;
                if (cp != 0)
                {
                    AppendCodePoint(sb, cp);
                    continue;
                }

                if (b <= 0x7F) i--;
                sb.Append(ReplacementChar);
                continue;
            }

            if (b <= 0x80)
            {
                sb.Append((char)b);
                continue;
            }

            if (b >= 0xA1 && b <= 0xDF)
            {
                sb.Append((char)(0xFF61 + b - 0xA1));
                continue;
            }

            if ((b >= 0x81 && b <= 0x9F) || (b >= 0xE0 && b <= 0xFC))
            {
                lead = b;
                continue;
            }

            sb.Append(ReplacementChar);
        }

        return sb.ToString();
    }

    /// <summary>WHATWG Encoding Standard §12.1.1 EUC-JP decoder.</summary>
    internal static string DecodeEucJp(ReadOnlySpan<byte> bytes)
    {
        var jis0208 = Jis0208Index.Value;
        var jis0212 = Jis0212Index.Value;
        var sb = new StringBuilder(bytes.Length);
        var lead = 0;
        var jis0212Flag = false;
        var i = 0;

        while (true)
        {
            var b = i < bytes.Length ? bytes[i++] : Eof;

            if (b == Eof)
            {
                if (lead != 0) sb.Append(ReplacementChar);
                break;
            }

            if (lead == 0x8E && b >= 0xA1 && b <= 0xDF)
            {
                lead = 0;
                sb.Append((char)(0xFF61 + b - 0xA1));
                continue;
            }

            if (lead == 0x8F && b >= 0xA1 && b <= 0xFE)
            {
                jis0212Flag = true;
                lead = b;
                continue;
            }

            if (lead != 0)
            {
                var prevLead = lead;
                lead = 0;
                var cp = 0;
                if (prevLead >= 0xA1 && prevLead <= 0xFE && b >= 0xA1 && b <= 0xFE)
                {
                    var ptr = (prevLead - 0xA1) * 94 + (b - 0xA1);
                    var table = jis0212Flag ? jis0212 : jis0208;
                    if ((uint)ptr < (uint)table.Length)
                        cp = table[ptr];
                }

                jis0212Flag = false;
                if (cp != 0)
                {
                    AppendCodePoint(sb, cp);
                    continue;
                }

                if (b <= 0x7F) i--;
                sb.Append(ReplacementChar);
                continue;
            }

            if (b <= 0x7F)
            {
                sb.Append((char)b);
                continue;
            }

            if (b == 0x8E || b == 0x8F || (b >= 0xA1 && b <= 0xFE))
            {
                lead = b;
                continue;
            }

            sb.Append(ReplacementChar);
        }

        return sb.ToString();
    }

    private enum Iso2022State
    {
        Ascii,
        Roman,
        Katakana,
        LeadByte,
        TrailByte,
        EscapeStart,
        Escape,
    }

    /// <summary>WHATWG Encoding Standard §12.2.1 ISO-2022-JP decoder.</summary>
    internal static string DecodeIso2022Jp(ReadOnlySpan<byte> bytes)
    {
        var jis0208 = Jis0208Index.Value;
        var sb = new StringBuilder(bytes.Length);
        var decState = Iso2022State.Ascii;
        var outState = Iso2022State.Ascii;
        var isoLead = 0;
        var outFlag = false;
        var i = 0;

        // Small LIFO pushback buffer (at most 2 items are ever prepended at once).
        var push0 = 0;
        var push1 = 0;
        var pushCount = 0;

        while (true)
        {
            int b;
            if (pushCount > 0)
            {
                if (pushCount == 2) { b = push1; pushCount = 1; }
                else { b = push0; pushCount = 0; }
            }
            else
            {
                b = i < bytes.Length ? bytes[i++] : Eof;
            }

            switch (decState)
            {
                case Iso2022State.Ascii:
                    if (b == 0x1B)
                    {
                        decState = Iso2022State.EscapeStart;
                    }
                    else if (b >= 0x00 && b <= 0x7F && b != 0x0E && b != 0x0F && b != 0x1B)
                    {
                        outFlag = false;
                        sb.Append((char)b);
                    }
                    else if (b == Eof)
                    {
                        return sb.ToString();
                    }
                    else
                    {
                        outFlag = false;
                        sb.Append(ReplacementChar);
                    }
                    break;

                case Iso2022State.Roman:
                    if (b == 0x1B)
                    {
                        decState = Iso2022State.EscapeStart;
                    }
                    else if (b == 0x5C)
                    {
                        outFlag = false;
                        sb.Append('\u00A5');
                    }
                    else if (b == 0x7E)
                    {
                        outFlag = false;
                        sb.Append('\u203E');
                    }
                    else if (b >= 0x00 && b <= 0x7F && b != 0x0E && b != 0x0F && b != 0x1B && b != 0x5C && b != 0x7E)
                    {
                        outFlag = false;
                        sb.Append((char)b);
                    }
                    else if (b == Eof)
                    {
                        return sb.ToString();
                    }
                    else
                    {
                        outFlag = false;
                        sb.Append(ReplacementChar);
                    }
                    break;

                case Iso2022State.Katakana:
                    if (b == 0x1B)
                    {
                        decState = Iso2022State.EscapeStart;
                    }
                    else if (b >= 0x21 && b <= 0x5F)
                    {
                        outFlag = false;
                        sb.Append((char)(0xFF61 + b - 0x21));
                    }
                    else if (b == Eof)
                    {
                        return sb.ToString();
                    }
                    else
                    {
                        outFlag = false;
                        sb.Append(ReplacementChar);
                    }
                    break;

                case Iso2022State.LeadByte:
                    if (b == 0x1B)
                    {
                        decState = Iso2022State.EscapeStart;
                    }
                    else if (b >= 0x21 && b <= 0x7E)
                    {
                        outFlag = false;
                        isoLead = b;
                        decState = Iso2022State.TrailByte;
                    }
                    else if (b == Eof)
                    {
                        return sb.ToString();
                    }
                    else
                    {
                        outFlag = false;
                        sb.Append(ReplacementChar);
                    }
                    break;

                case Iso2022State.TrailByte:
                    if (b == 0x1B)
                    {
                        decState = Iso2022State.EscapeStart;
                        sb.Append(ReplacementChar);
                    }
                    else if (b >= 0x21 && b <= 0x7E)
                    {
                        decState = Iso2022State.LeadByte;
                        var ptr = (isoLead - 0x21) * 94 + (b - 0x21);
                        var cp = (uint)ptr < (uint)jis0208.Length ? jis0208[ptr] : 0;
                        if (cp != 0) AppendCodePoint(sb, cp);
                        else sb.Append(ReplacementChar);
                    }
                    else if (b == Eof)
                    {
                        decState = Iso2022State.LeadByte;
                        // Prepend EOF so LeadByte terminates cleanly.
                        push0 = Eof;
                        pushCount = 1;
                        sb.Append(ReplacementChar);
                    }
                    else
                    {
                        decState = Iso2022State.LeadByte;
                        sb.Append(ReplacementChar);
                    }
                    break;

                case Iso2022State.EscapeStart:
                    if (b == 0x24 || b == 0x28)
                    {
                        isoLead = b;
                        decState = Iso2022State.Escape;
                    }
                    else
                    {
                        // Prepend b to stream.
                        if (pushCount == 0) { push0 = b; pushCount = 1; }
                        else { push1 = b; pushCount = 2; }
                        outFlag = false;
                        decState = outState;
                        sb.Append(ReplacementChar);
                    }
                    break;

                case Iso2022State.Escape:
                {
                    var prevLead = isoLead;
                    isoLead = 0;
                    Iso2022State? nextState = null;
                    if (prevLead == 0x28 && b == 0x42) nextState = Iso2022State.Ascii;
                    else if (prevLead == 0x28 && b == 0x4A) nextState = Iso2022State.Roman;
                    else if (prevLead == 0x28 && b == 0x49) nextState = Iso2022State.Katakana;
                    else if (prevLead == 0x24 && (b == 0x40 || b == 0x42)) nextState = Iso2022State.LeadByte;

                    if (nextState is { } ns)
                    {
                        decState = ns;
                        outState = ns;
                        var wasOutput = outFlag;
                        outFlag = true;
                        if (wasOutput) sb.Append(ReplacementChar);
                    }
                    else
                    {
                        // Prepend (prevLead, b) so prevLead is read first, then b.
                        push0 = b;
                        push1 = prevLead;
                        pushCount = 2;
                        outFlag = false;
                        decState = outState;
                        sb.Append(ReplacementChar);
                    }
                    break;
                }
            }
        }
    }

    private static void AppendCodePoint(StringBuilder sb, int cp)
    {
        if (cp <= 0xFFFF)
        {
            sb.Append((char)cp);
        }
        else
        {
            cp -= 0x10000;
            sb.Append((char)(0xD800 | (cp >> 10)));
            sb.Append((char)(0xDC00 | (cp & 0x3FF)));
        }
    }

    // Internal so the encoders in WhatwgEncoders can load the schinese tables through the same
    // embedded-resource pipeline (S8 batch 3: gb18030.bin.gz / gb18030ranges.bin.gz).
    internal static int[] LoadTable(string fileName)
    {
        var asm = typeof(WhatwgLegacyDecoders).Assembly;
        var resourceName = $"Lite.Encoding.Tables.{fileName}";
        using var stream = asm.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Missing embedded encoding table resource: {resourceName}");
        using var gz = new GZipStream(stream, CompressionMode.Decompress);
        using var ms = new MemoryStream();
        gz.CopyTo(ms);
        var raw = ms.ToArray();
        var count = raw.Length / 4;
        var table = new int[count];
        var span = raw.AsSpan();
        for (var i = 0; i < count; i++)
            table[i] = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(i * 4, 4));
        return table;
    }
}
