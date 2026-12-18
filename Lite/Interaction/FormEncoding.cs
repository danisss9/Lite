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
/// <c>&amp;#</c> <i>decimal code point</i> <c>;</c> rather than dropped or replaced — which is
/// also REC §4.10.22.6's own "replace the character by &#nnn;" step, done once here instead of in
/// every caller. A UTF-8 encoder never hits that path (every code point is representable), but a
/// legacy encoder does, so the contract is stated rather than left to each implementation.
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

/// <summary>One entry of a form data set: the name/value pair the encoders serialise, plus what
/// multipart needs to write a file part (REC §4.10.22.4).</summary>
internal readonly record struct FormEntry(
    string Name,
    string Value,
    bool Hidden = false,
    bool IsFile = false,
    string? FileType = null,
    string? FileContent = null);

/// <summary>
/// Form-submission encoding selection (REC §4.10.22.5) and the serialisation steps of §4.10.22.6
/// (URL-encoded) and §4.10.22.7 (multipart).
/// </summary>
/// <remarks>
/// <para>
/// The extension seam is <see cref="LabelResolver"/>: given an Encoding Standard label (what an
/// <c>accept-charset</c> attribute holds, e.g. <c>windows-1252</c>) it returns an encoder, or null
/// when this build cannot encode with that encoding. Today's default answers for UTF-8's labels,
/// which is exactly what the default build can encode; when the WHATWG legacy encoders land,
/// replacing that one function is the whole integration.
/// </para>
/// <para>
/// Selection is <b>not</b> "first supported token". REC §4.10.22.5 picks, among the candidates, the
/// one that can represent the most characters of the submission's own names and values, so a form
/// listing <c>windows-1252 utf-8</c> whose data contains a character outside windows-1252 submits as
/// UTF-8. It also drops non-ASCII-compatible encodings unless the caller set the REC's
/// <i>allow non-ASCII-compatible encodings</i> flag, which form submission never does: a form must
/// not submit as UTF-16 even if <c>accept-charset</c> asks for it or the document was decoded as it.
/// </para>
/// </remarks>
internal static class FormEncoding
{
    private static readonly char[] HexDigits = "0123456789ABCDEF".ToCharArray();

    /// <summary>
    /// The label → encoder seam. Assign to plug in the Encoding Standard's encoders; return null
    /// (never throw) for a label this build cannot encode with, so one unknown token cannot break a
    /// submission that has another usable one.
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
    /// resolver: replacement encoders are additive, so a resolver that only answers for its own
    /// encodings cannot make a <c>utf-8</c> token unsupported.
    /// </summary>
    private static IFormEncoding? Resolve(string label) => LabelResolver(label) ?? DefaultLabelResolver(label);

    /// <summary>
    /// Whether an encoding is an <i>ASCII-compatible character encoding</i> in the Encoding
    /// Standard's sense, which is the filter REC §4.10.22.5 step 5 applies. The Standard's table
    /// marks exactly replacement, UTF-16BE, UTF-16LE and ISO-2022-JP as not ASCII-compatible; the
    /// <c>utf-16</c> spelling is matched by prefix because it is a label for UTF-16LE and a
    /// resolver may hand the label back rather than the canonical name.
    /// </summary>
    internal static bool IsAsciiCompatible(string? canonicalName)
    {
        var name = (canonicalName ?? string.Empty).Trim();
        if (name.Length == 0) return true;
        if (name.StartsWith("utf-16", StringComparison.OrdinalIgnoreCase)) return false;
        return !name.Equals("replacement", StringComparison.OrdinalIgnoreCase)
            && !name.Equals("iso-2022-jp", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Resolves a canonical Encoding Standard name (<c>UTF-8</c>, <c>windows-1252</c>…).</summary>
    internal static IFormEncoding? ForCanonicalName(string? canonicalName)
    {
        if (string.IsNullOrEmpty(canonicalName)) return null;
        return Resolve(canonicalName);
    }

    /// <summary>The encoding a form submits with (REC §4.10.22.5), over its rendered node.</summary>
    internal static IFormEncoding PickEncoding(LayoutNode form, IReadOnlyList<FormEntry> entries) =>
        PickEncoding(form.Attributes.GetValueOrDefault("accept-charset"), form.DocumentState?.Charset, entries);

    /// <summary>
    /// The same selection over the three inputs the algorithm actually reads, so it is testable and
    /// reusable without a rendered node. With no accept-charset the document's encoding is used only
    /// if it is ASCII-compatible, and UTF-8 is the fallback in every other case (§4.10.22.6/§4.10.22.7).
    /// </summary>
    internal static IFormEncoding PickEncoding(string? acceptCharset, string? documentCharset,
        IReadOnlyList<FormEntry>? entries = null)
    {
        entries ??= [];

        if (string.IsNullOrEmpty(acceptCharset))
        {
            var fromDocument = ForCanonicalName(documentCharset);
            return fromDocument is not null && IsAsciiCompatible(fromDocument.CanonicalName)
                ? fromDocument
                : Utf8FormEncoding.Instance;
        }

        // §4.10.22.5 step 2: split on spaces. A comma is NOT a separator in this algorithm, so
        // "utf-8,windows-1252" is one token, which fails to resolve — and the form falls to UTF-8.
        var candidates = new List<IFormEncoding>();
        foreach (var token in acceptCharset.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var encoding = Resolve(token);
            if (encoding is null) continue;                                // step 4: resolution failure
            if (!IsAsciiCompatible(encoding.CanonicalName)) continue;      // step 5: the ACO filter
            candidates.Add(encoding);
        }
        if (candidates.Count == 0) return Utf8FormEncoding.Instance;       // step 6

        // §4.10.22.5 steps 7–10: the candidate that can represent the most characters of the
        // submission wins, first one on a tie. With no entries every candidate represents zero, so
        // the first candidate wins — the plain "first supported token" behaviour.
        var best = candidates[0];
        var bestCount = -1;
        foreach (var candidate in candidates)
        {
            var count = RepresentableCharacters(candidate, entries);
            if (count > bestCount)
            {
                best = candidate;
                bestCount = count;
            }
        }
        return best;
    }

    /// <summary>
    /// How many characters of the entries' names and values the encoding can represent
    /// (§4.10.22.5 step 8), counted by code point and with duplicates kept, as the REC says.
    /// </summary>
    private static int RepresentableCharacters(IFormEncoding encoding, IReadOnlyList<FormEntry> entries)
    {
        var count = 0;
        foreach (var entry in entries)
        {
            count += RepresentableIn(encoding, entry.Name);
            count += RepresentableIn(encoding, entry.IsFile ? entry.FileType ?? string.Empty : entry.Value);
        }
        return count;
    }

    private static int RepresentableIn(IFormEncoding encoding, string text)
    {
        var count = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var length = char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]) ? 2 : 1;
            var codePoint = length == 2 ? text.Substring(i, 2) : text[i].ToString();
            if (!IsUnencodable(encoding.GetBytes(codePoint))) count++;
            i += length - 1;
        }
        return count;
    }

    /// <summary>
    /// Whether <see cref="IFormEncoding.GetBytes"/> answered in the html error mode, i.e. produced
    /// the ASCII escape <c>&amp;#nnn;</c> instead of encoded bytes. A single code point that the
    /// encoding can represent never produces that shape, so the test is exact for the documented
    /// contract and needs no second interface member.
    /// </summary>
    private static bool IsUnencodable(byte[] bytes) =>
        bytes.Length >= 4 && bytes[0] == (byte)'&' && bytes[1] == (byte)'#' && bytes[^1] == (byte)';';

    /// <summary>
    /// The <c>_charset_</c> substitution of REC §4.10.22.6 and §4.10.22.7: a hidden control named
    /// <c>_charset_</c> submits the name of the selected encoding as its value.
    /// </summary>
    internal static IReadOnlyList<FormEntry> ApplyCharsetSubstitution(IReadOnlyList<FormEntry> entries,
        IFormEncoding encoding)
    {
        List<FormEntry>? replaced = null;
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (!entry.Hidden || !entry.Name.Equals("_charset_", StringComparison.Ordinal)) continue;
            replaced ??= [.. entries];
            replaced[i] = entry with { Value = encoding.CanonicalName };
        }
        return replaced ?? entries;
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
    /// are written as <c>%0D</c>, <c>%0A</c> and <c>%22</c> (the REC allows exactly this: "quotes
    /// could be changed to %22"). Nothing else is touched.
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
