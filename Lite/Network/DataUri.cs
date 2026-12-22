namespace Lite.Network;

/// <summary>Decodes <c>data:[&lt;mediatype&gt;][;base64],&lt;data&gt;</c> URIs.</summary>
internal static class DataUri
{
    public static bool IsDataUri(string url) =>
        url.StartsWith("data:", StringComparison.OrdinalIgnoreCase);

    /// <summary>Decodes a data: URI to its text payload. Returns false if malformed.
    /// Default media type per RFC 2397 §3: text/plain;charset=US-ASCII when no
    /// media type is specified. An explicit media type is used verbatim.</summary>
    public static bool TryDecodeText(string dataUri, out string text, out string mediaType)
    {
        text = "";
        mediaType = "text/plain;charset=US-ASCII";
        if (!IsDataUri(dataUri)) return false;

        var comma = dataUri.IndexOf(',');
        if (comma < 0) return false;

        var meta = dataUri[5..comma];
        var data = dataUri[(comma + 1)..];
        if (meta.Length > 0)
        {
            var semi = meta.IndexOf(';');
            var explicitType = semi < 0 ? meta : meta[..semi];
            // Only override the default when an explicit non-empty media type is given.
            // "data:;base64,..." has empty type → keep the RFC 2397 default.
            if (explicitType.Length > 0) mediaType = explicitType;
        }

        text = meta.Contains("base64", StringComparison.OrdinalIgnoreCase)
            ? System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(data))
            : Uri.UnescapeDataString(data);
        return true;
    }

    /// <summary>Decodes a data: URI to raw bytes (for images). Returns false if malformed.</summary>
    public static bool TryDecodeBytes(string dataUri, out byte[] bytes, out string mediaType)
    {
        bytes = [];
        mediaType = "application/octet-stream";
        if (!IsDataUri(dataUri)) return false;

        var comma = dataUri.IndexOf(',');
        if (comma < 0) return false;

        var meta = dataUri[5..comma];
        var data = dataUri[(comma + 1)..];
        if (meta.Length > 0)
        {
            var semi = meta.IndexOf(';');
            mediaType = semi < 0 ? meta : meta[..semi];
        }

        try
        {
            // The data portion may itself be percent-encoded even inside a base64 payload
            // (Acid2 encodes '/' as %2F and '=' as %3D). Percent-decode first, then base64-decode.
            bytes = meta.Contains("base64", StringComparison.OrdinalIgnoreCase)
                ? Convert.FromBase64String(Uri.UnescapeDataString(data))
                : System.Text.Encoding.UTF8.GetBytes(Uri.UnescapeDataString(data));
        }
        catch (FormatException) { return false; }
        return true;
    }
}
