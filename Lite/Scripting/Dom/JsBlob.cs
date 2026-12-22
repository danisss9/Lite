using System.Collections.Concurrent;
using System.Text;
using Lite.Scripting.Runtime;

namespace Lite.Scripting.Dom;

/// <summary>The Blob interface (File API dependency referenced by HTML 5.0 §2.7.5): immutable
/// byte sequence assembled from string/blob/file parts. Text is stored UTF-8; binary parts
/// beyond blob/file passthrough are not modeled.</summary>
public class JsBlob
{
    private readonly string _content;
    private readonly byte[] _bytes;
    private readonly string _type;

    public JsBlob(JsValue[]? parts = null, JsValue? options = null)
    {
        var sb = new StringBuilder();
        using var ms = new MemoryStream();
        foreach (var part in parts ?? [])
        {
            if (part.IsString())
            {
                var text = ToUsvString(part.AsString());
                sb.Append(text);
                var bytes = Encoding.UTF8.GetBytes(text);
                ms.Write(bytes, 0, bytes.Length);
            }
            else if (part.ToObject() is JsBlob inner)
            {
                sb.Append(inner._content);
                ms.Write(inner._bytes, 0, inner._bytes.Length);
            }
            else if (part.ToObject() is JsFile file)
            {
                // Use the file's raw bytes, not its text() — a binary File part must
                // not be round-tripped through a string (File API §5.1 BlobPart).
                var fileBytes = file.Bytes;
                ms.Write(fileBytes, 0, fileBytes.Length);
                sb.Append(Encoding.UTF8.GetString(fileBytes));
            }
            else
            {
                // ArrayBuffer / typed-array view (Uint8Array etc.) — File API §5.1
                // accepts BufferSource parts. Detect and extract via a JS helper,
                // because the host interop materialises a typed array as a JSON
                // object (numeric keys), not as a byte array.
                var extracted = TryExtractBytes(part);
                if (extracted is not null)
                {
                    ms.Write(extracted, 0, extracted.Length);
                    sb.Append(Encoding.UTF8.GetString(extracted));
                }
            }
        }
        _content = sb.ToString();
        _bytes = ms.ToArray();
        _type = NormalizeType(options);
    }

    /// <summary>
    /// Detects an ArrayBuffer or typed-array view among the constructor parts and
    /// returns its bytes, or null when the part is none of those. Uses a JS round-trip
    /// because the host interop cannot project a typed array as a C# byte array.
    /// </summary>
    private static byte[]? TryExtractBytes(JsValue part)
    {
        var raw = JsEngine.Instance?.RawEngine;
        if (raw is null || part.Native is null) return null;
        try
        {
            var helper = raw.Evaluate(
                "(function(v){if(typeof ArrayBuffer === 'undefined')return null;" +
                "if(v instanceof ArrayBuffer)return Array.prototype.slice.call(new Uint8Array(v));" +
                "if(ArrayBuffer.isView(v))return Array.prototype.slice.call(new Uint8Array(v.buffer,v.byteOffset,v.byteLength));" +
                "return null;})");
            var result = raw.Invoke(helper, part);
            if (result.IsNull() || result.IsUndefined()) return null;
            if (result.ToObject() is object?[] arr)
                return arr.Select(x => System.Convert.ToByte(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        }
        catch { /* not a typed array — fall through */ }
        return null;
    }

    /// <summary>
    /// Web IDL's "convert to a USVString", which the File API applies to every DOMString part of
    /// the Blob constructor (File API §5.1 step 2; HTML 5.0 §2.6 references the resulting Blob).
    /// A lone surrogate cannot be encoded, so it is replaced with U+FFFD rather than truncated or
    /// flushed as a private-use marker: new Blob(['abc\uDC00def\uD800ghi']).text() must read back
    /// "abc\uFFFDdef\uFFFDghi". Pairs are preserved verbatim, and no normalisation happens — the
    /// File API keeps the caller's code points.
    /// </summary>
    internal static string ToUsvString(string value)
    {
        var clean = true;
        for (var i = 0; i < value.Length; i++)
        {
            if (!char.IsSurrogate(value[i])) continue;
            if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                i++;
                continue;
            }
            clean = false;
            break;
        }
        if (clean) return value;

        var sb = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                sb.Append(c).Append(value[i + 1]);
                i++;
            }
            else if (char.IsSurrogate(c)) sb.Append('\uFFFD');
            else sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>Constructs a blob from text with an explicit media type (used by the URL registry).</summary>
    internal JsBlob(string? content, string? type)
    {
        _content = content ?? "";
        _bytes = Encoding.UTF8.GetBytes(_content);
        _type = NormalizeType(type ?? "");
    }

    /// <summary>Constructs a blob from raw bytes with an explicit media type.</summary>
    internal JsBlob(byte[]? bytes, string? type)
    {
        _bytes = bytes ?? [];
        _content = Encoding.UTF8.GetString(_bytes);
        _type = NormalizeType(type ?? "");
    }

    public double size => _bytes.Length;
    public string type => _type;

    /// <summary>Blob.text() — the spec returns a promise; callers only consume the value.</summary>
    public string text() => _content;

    /// <summary>File API §5.2: slice(start, end, contentType) returns a new Blob
    /// containing the specified byte range. Negative indices are relative to the
    /// blob's size. The contentType is normalized per §5.1 (invalid → empty).</summary>
    public JsBlob slice(double start = 0, double end = double.NaN, string? contentType = null)
    {
        var size = _bytes.Length;
        var relativeStart = start < 0 ? Math.Max(size + start, 0) : Math.Min(start, size);
        var relativeEnd = double.IsNaN(end) ? size
            : end < 0 ? Math.Max(size + end, 0) : Math.Min(end, size);
        var span = Math.Max((int)relativeEnd - (int)relativeStart, 0);
        var sliced = new byte[span];
        Array.Copy(_bytes, (int)relativeStart, sliced, 0, span);
        return new JsBlob(sliced, NormalizeType(contentType ?? ""));
    }

    internal string Content => _content;

    /// <summary>The blob's raw bytes — what FileReader reads and what size reports.</summary>
    internal byte[] Bytes => _bytes;

    private static string NormalizeType(JsValue? options)
    {
        if (options is null || !options.IsObject()) return "";
        var raw = options.AsObject().Get("type").AsString() ?? "";
        // ASCII case-insensitive media type; strip trailing parameter-free whitespace only.
        return NormalizeType(raw);
    }

    private static string NormalizeType(string type)
    {
        var trimmed = type.Trim().ToLowerInvariant();
        // File API §5.1: if the type is not a valid MIME type (no "/" separator,
        // or empty parts around the "/"), it is set to the empty string.
        // scheme-blob.sub.any.js: new Blob([], {type: "invalid"}) → Content-Type "".
        if (trimmed.Length == 0) return "";
        var slash = trimmed.IndexOf('/');
        if (slash <= 0 || slash == trimmed.Length - 1) return "";
        return trimmed;
    }
}

/// <summary>Blob URL store backing URL.createObjectURL/revokeObjectURL. URLs are process-wide
/// and unguessable; session partitioning is not modeled.</summary>
public static class BlobUrlRegistry
{
    private static readonly ConcurrentDictionary<string, JsBlob> Blobs = new(StringComparer.Ordinal);

    public static string Create(JsBlob blob, string? origin = null)
    {
        var originPart = string.IsNullOrEmpty(origin) ? "null" : origin;
        var url = $"blob:{originPart}/{Guid.NewGuid():D}";
        Blobs[url] = blob;
        return url;
    }

    public static bool Revoke(string url) => Blobs.TryRemove(url, out _);

    public static bool TryResolve(string url, out JsBlob? blob)
    {
        if (url.StartsWith("blob:", StringComparison.Ordinal))
            return Blobs.TryGetValue(url, out blob) && blob is not null;
        blob = null;
        return false;
    }
}
