using System.Text;
using Lite.Models;
using Lite.Scripting.Dom;

namespace Lite.Interaction;

/// <summary>
/// A byte encoder for form submission: the Encoding Standard's encoder narrowed to what
/// application/x-www-form-urlencoded and multipart/form-data serialisation need.
/// </summary>
/// <remarks>
/// <see cref="GetBytes"/> implements the Encoding Standard's <c>encode</c> algorithm in its
/// <c>html</c> error mode, which is the mode the URL-encoded serialiser uses: a code point the
/// selected encoding cannot represent is emitted as the ASCII sequence
/// <c>&amp;#</c> <i>decimal code point</i> <c>;</c> rather than dropped or replaced. A UTF-8
/// encoder never hits that path (every code point is representable), but a legacy encoder does,
/// so the contract is stated here rather than left to each implementation to invent.
/// </remarks>
internal interface IFormEncoding
{
    /// <summary>The Encoding Standard's canonical (name-column) spelling, e.g. <c>UTF-8</c>.</summary>
    string CanonicalName { get; }

    /// <summary>The string's bytes in this encoding, with the <c>html</c> error mode applied.</summary>
    byte[] GetBytes(string value);
}

/// <summary>UTF-8, the only encoding this build can currently encode forms with.</summary>
internal sealed class Utf8FormEncoding : IFormEncoding
{
    internal static readonly Utf8FormEncoding Instance = new();

    private Utf8FormEncoding() { }

    public string CanonicalName => EncodingNames.Utf8;

    public byte[] GetBytes(string value) =>
        // The Encoding Standard's UTF-8 encoder replaces a lone surrogate with U+FFFD rather than
        // failing, which is the same conversion the Blob constructor applies to its parts.
        Encoding.UTF8.GetBytes(JsBlob.ToUsvString(value ?? string.Empty));
}

/// <summary>
/// Form-submission encoding selection (HTML §4.10.22.5) and the percent-encoding step of the
/// URL-encoded serialiser (§4.10.22.6).
/// </summary>
/// <remarks>
/// <para>
/// The extension seam is <see cref="LabelResolver"/>: given an Encoding Standard label (the thing
/// an <c>accept-charset</c> attribute holds, e.g. <c>windows-1252</c>) it returns an encoder, or
/// null when this build cannot encode with that encoding. Today the default resolver answers for
/// UTF-8's labels only, which is exactly what the default build can encode; when the WHATWG legacy
/// encoders land, replacing this one function is the whole integration, and the 584 accept-charset
/// entries need no second rewrite of <see cref="FormSubmitter"/>.
/// </para>
/// <para>
/// Selection follows the REC in order: with no <c>accept-charset</c> (or an empty one) the form
/// takes the node document's encoding; otherwise the first token whose encoding this build can
/// encode with wins, and an attribute whose tokens are all unsupported falls back to UTF-8.
/// </para>
/// </remarks>
internal static class FormEncoding
{
    /// <summary>ASCII whitespace and comma, the separators §4.10.22.5 splits on.</summary>
    private static readonly char[] Separators = [' ', '\t', '\n', '\f', '\r', ','];

    private static readonly char[] HexDigits = "0123456789ABCDEF".ToCharArray();

    /// <summary>
    /// The label → encoder seam. Assign to plug in the Encoding Standard's encoders; return null
    /// (never throw) for a label this build cannot encode with, so one unknown token cannot break
    /// a submission that has another usable one.
    /// </summary>
    internal static Func<string, IFormEncoding?> LabelResolver { get; set; } = DefaultLabelResolver;

    private static IFormEncoding? DefaultLabelResolver(string label)
    {
        // The Encoding Standard's UTF-8 labels (§5 "Names and labels").
        if (Matches(label, "utf-8") || Matches(label, "utf8") || Matches(label, "unicode-1-1-utf-8"))
            return Utf8FormEncoding.Instance;
        return null;
    }

    private static bool Matches(string token, string label) =>
        string.Equals(token.Trim(), label, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A label → encoder lookup that keeps the built-in UTF-8 labels working under a plugged-in
    /// resolver. Replacement encoders are additive: an implementation's table will answer for
    /// UTF-8 as well, but a resolver that only answers for its own encodings must not be able to
    /// make a <c>utf-8</c> token unsupported.
    /// </summary>
    private static IFormEncoding? Resolve(string label) => LabelResolver(label) ?? DefaultLabelResolver(label);

    /// <summary>Resolves a canonical Encoding Standard name (<c>UTF-8</c>, <c>windows-1252</c>…).</summary>
    internal static IFormEncoding? ForCanonicalName(string? canonicalName)
    {
        if (string.IsNullOrEmpty(canonicalName)) return null;
        return Resolve(canonicalName);
    }

    /// <summary>The encoding a form submits with (§4.10.22.5).</summary>
    internal static IFormEncoding Select(LayoutNode form) =>
        Select(form.Attributes.GetValueOrDefault("accept-charset"), form.DocumentState?.Charset);

    /// <summary>
    /// The same selection, over the two inputs the algorithm actually reads, so it can be tested
    /// and reused without a rendered node.
    /// </summary>
    internal static IFormEncoding Select(string? acceptCharset, string? documentCharset)
    {
        if (string.IsNullOrEmpty(acceptCharset))
            return ForCanonicalName(documentCharset) ?? Utf8FormEncoding.Instance;

        var tokens = acceptCharset.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return Utf8FormEncoding.Instance;

        foreach (var token in tokens)
        {
            var encoding = Resolve(token);
            if (encoding is not null) return encoding;
        }
        return Utf8FormEncoding.Instance;
    }

    /// <summary>
    /// One name or value as the URL-encoded serialiser writes it (§4.10.22.6): the text becomes
    /// bytes in the selected encoding, U+0020 becomes <c>+</c>, and every byte outside the
    /// serialiser's set — ASCII alphanumerics plus <c>*</c>, <c>-</c>, <c>.</c> and <c>_</c> — is
    /// percent-encoded with uppercase hex. Note the two spots a generic URI escaper gets wrong for
    /// forms: <c>*</c> stays literal and <c>~</c> is encoded as <c>%7E</c>.
    /// </summary>
    internal static string SerializeUrlEncoded(string? value, IFormEncoding encoding)
    {
        var bytes = encoding.GetBytes(value ?? string.Empty);
        var sb = new StringBuilder(bytes.Length);
        foreach (var b in bytes)
        {
            if (b == 0x20) { sb.Append('+'); continue; }
            if (IsUrlEncodedSafe(b)) { sb.Append((char)b); continue; }
            sb.Append('%').Append(HexDigits[b >> 4]).Append(HexDigits[b & 0xF]);
        }
        return sb.ToString();
    }

    /// <summary>
    /// A multipart/form-data part name as RFC 7578 §5.1 requires it (§4.10.22.7): the three
    /// characters that would break the Content-Disposition header — CR, LF and the double quote —
    /// are written as <c>%0D</c>, <c>%0A</c> and <c>%22</c>. Nothing else is touched, so a name with
    /// a space or a non-ASCII code point survives intact.
    /// </summary>
    internal static string EscapeMultipartName(string? name) =>
        (name ?? string.Empty)
            .Replace("\r", "%0D", StringComparison.Ordinal)
            .Replace("\n", "%0A", StringComparison.Ordinal)
            .Replace("\"", "%22", StringComparison.Ordinal);

    /// <summary>
    /// A multipart/form-data part value with its line breaks normalised to CRLF, as §4.10.22.7
    /// requires before the value is written: a lone CR, a lone LF and an existing CRLF pair each
    /// come out as exactly one CRLF.
    /// </summary>
    internal static string NormalizeMultipartValue(string? value)
    {
        var text = value ?? string.Empty;
        var sb = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\r')
            {
                sb.Append("\r\n");
                if (i + 1 < text.Length && text[i + 1] == '\n') i++;
            }
            else if (c == '\n')
            {
                sb.Append("\r\n");
            }
            else
            {
                sb.Append(c);
            }
        }
        return sb.ToString();
    }

    private static bool IsUrlEncodedSafe(byte b) =>
        (uint)(b - '0') <= 9 || (uint)(b - 'A') <= 25 || (uint)(b - 'a') <= 25 ||
        b is (byte)'*' or (byte)'-' or (byte)'.' or (byte)'_';
}
