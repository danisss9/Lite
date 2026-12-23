namespace Lite.Network;

/// <summary>The HTTP <c>Link</c> response header (RFC 8288), read for the style sheets it names:
/// HTML 4.01 §14.6 gives <c>Link: &lt;a.css&gt;; rel="stylesheet"</c> the same effect as a
/// <c>&lt;link&gt;</c> element placed before every one the document holds.</summary>
internal static class LinkHeader
{
    internal readonly record struct Sheet(string Href, string? Media);

    /// <summary>The persistent or preferred style sheets the header values name, in order. An
    /// alternate sheet applies only when the user selects it, so it is left out.</summary>
    internal static List<Sheet> StyleSheets(IEnumerable<string> values)
    {
        var sheets = new List<Sheet>();
        foreach (var value in values)
            foreach (var link in Split(value, ','))
            {
                var parts = Split(link, ';');
                var target = parts[0].Trim();
                if (target.Length < 3 || target[0] != '<' || target[^1] != '>') continue;
                string? rel = null, media = null;
                foreach (var part in parts.Skip(1))
                {
                    var eq = part.IndexOf('=');
                    if (eq < 0) continue;
                    var parameter = part[(eq + 1)..].Trim().Trim('"');
                    // RFC 8288 §3.3: only the first 'rel' of a link counts.
                    switch (part[..eq].Trim().ToLowerInvariant())
                    {
                        case "rel": rel ??= parameter; break;
                        case "media": media ??= parameter; break;
                    }
                }
                var types = (rel ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (types.Contains("stylesheet", StringComparer.OrdinalIgnoreCase) &&
                    !types.Contains("alternate", StringComparer.OrdinalIgnoreCase))
                    sheets.Add(new Sheet(target[1..^1].Trim(), media));
            }
        return sheets;
    }

    /// <summary>Splits on a separator that is outside a <c>&lt;target&gt;</c> and a quoted string.</summary>
    private static List<string> Split(string text, char separator)
    {
        var parts = new List<string>();
        var (start, quoted, inTarget) = (0, false, false);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted) { if (c == '\\') i++; else if (c == '"') quoted = false; }
            else if (inTarget) inTarget = c != '>';
            else if (c == '"') quoted = true;
            else if (c == '<') inTarget = true;
            else if (c == separator) { parts.Add(text[start..i]); start = i + 1; }
        }
        parts.Add(text[start..]);
        return parts;
    }
}
