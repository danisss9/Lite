namespace Lite.Media;

/// <summary>The kind of a WebVTT cue text token.</summary>
public enum CueTextTokenKind { Text, StartTag, EndTag, Timestamp }

/// <summary>One token of WebVTT cue text: a text run, a start tag (with annotation and
/// classes), an end tag, or a timestamp tag.</summary>
public sealed record CueTextToken(
    CueTextTokenKind Kind,
    string Text,
    string TagName = "",
    string Annotation = "",
    IReadOnlyList<string>? Classes = null);

/// <summary>
/// WebVTT cue text tokenizer — the payload-level parse that <c>TextTrackCue.getCueAsHTML()</c>
/// (HTML 5.0 §4.7.10.12.5) consumes. Pure functions over the payload string.
///
/// Recognizes text runs, start tags (&lt;b&gt;, &lt;i&gt;, &lt;u&gt;, &lt;ruby&gt;, &lt;rt&gt;,
/// &lt;v&gt; voice, &lt;c&gt; class, &lt;lang&gt;), end tags, timestamp tags
/// (&lt;00:00:01.000&gt;) and the five WebVTT character references (amp, lt, gt, lrm, rlm,
/// nbsp). Anything else inside &lt;...&gt; is treated as an unsupported tag and dropped, per
/// the WebVTT cue text parsing rules.
/// </summary>
public static class WebVttCueText
{
    /// <summary>Tokenizes a cue payload. Text tokens carry the entity-decoded text.</summary>
    public static List<CueTextToken> Tokenize(string payload)
    {
        var tokens = new List<CueTextToken>();
        if (string.IsNullOrEmpty(payload)) return tokens;

        var text = new System.Text.StringBuilder();
        var i = 0;
        void FlushText()
        {
            if (text.Length > 0) { tokens.Add(new CueTextToken(CueTextTokenKind.Text, text.ToString())); text.Clear(); }
        }

        while (i < payload.Length)
        {
            var c = payload[i];
            if (c == '&')
            {
                var semi = payload.IndexOf(';', i + 1);
                if (semi > i && semi - i <= 6)
                {
                    var entity = payload[(i + 1)..semi];
                    var decoded = entity switch
                    {
                        "amp" => "&", "lt" => "<", "gt" => ">",
                        "lrm" => "\u200E", "rlm" => "\u200F", "nbsp" => "\u00A0",
                        _ => null
                    };
                    if (decoded is not null) { text.Append(decoded); i = semi + 1; continue; }
                }
                text.Append(c);
                i++;
                continue;
            }
            if (c != '<') { text.Append(c); i++; continue; }

            // A '<' starts a tag only when a '>' follows before any '<'.
            var close = payload.IndexOf('>', i + 1);
            var nextOpen = payload.IndexOf('<', i + 1);
            if (close < 0 || (nextOpen >= 0 && nextOpen < close))
            {
                text.Append(c);
                i++;
                continue;
            }

            var inner = payload[(i + 1)..close];
            FlushText();
            if (inner.StartsWith("/", StringComparison.Ordinal))
            {
                var name = inner[1..].Trim();
                if (name.Length > 0) tokens.Add(new CueTextToken(CueTextTokenKind.EndTag, "", TagName: name));
            }
            else if (TryParseTag(inner, out var tagName, out var annotation, out var classes))
            {
                if (WebVttParser.TryParseTimestamp(tagName, out _))
                    tokens.Add(new CueTextToken(CueTextTokenKind.Timestamp, ""));
                else
                    tokens.Add(new CueTextToken(CueTextTokenKind.StartTag, "", tagName, annotation, classes));
            }
            // Unparseable tag content: dropped (unsupported markup).
            i = close + 1;
        }
        FlushText();
        return tokens;
    }

    /// <summary>
    /// Tag content parsing: name up to the first of whitespace, '.', or '/'; then either
    /// classes (dot-separated, for &lt;c&gt;) or a free-form annotation (for &lt;v&gt; and
    /// &lt;lang&gt;). Returns false when the name is empty.
    /// </summary>
    private static bool TryParseTag(string inner, out string tagName, out string annotation, out IReadOnlyList<string> classes)
    {
        tagName = ""; annotation = ""; classes = Array.Empty<string>();
        var trimmed = inner.Trim();
        if (trimmed.Length == 0) return false;

        var nameEnd = 0;
        while (nameEnd < trimmed.Length && trimmed[nameEnd] is not (' ' or '\t' or '.' or '/')) nameEnd++;
        tagName = trimmed[..nameEnd];
        if (tagName.Length == 0) return false;

        var rest = trimmed[nameEnd..];
        if (rest.StartsWith(".", StringComparison.Ordinal))
        {
            // Class list: .class1.class2 — only meaningful on <c>, kept for any tag.
            var classText = rest[1..];
            var space = classText.IndexOfAny(new[] { ' ', '\t' });
            if (space >= 0) classText = classText[..space];
            classes = classText.Split('.', StringSplitOptions.RemoveEmptyEntries);
        }
        else if (rest.Length > 0)
        {
            annotation = rest.TrimStart(' ', '\t', '/');
        }
        return true;
    }

    /// <summary>
    /// The WebVTT cue text DOM construction rules, flattened: walks the tokens and yields the
    /// nodes to materialize — text runs (entity-decoded), elements for the supported tags, and
    /// nothing for timestamps and unsupported tags. Voice tags become a span carrying the
    /// annotation as its title; class tags a span carrying the classes; lang tags a span
    /// carrying the annotation as lang. End tags close the nearest matching open element.
    /// </summary>
    public static List<CueDomNode> BuildDomNodes(string payload)
    {
        var nodes = new List<CueDomNode>();
        var openElements = new Stack<(string Tag, int NodeIndex)>();
        foreach (var token in Tokenize(payload))
        {
            switch (token.Kind)
            {
                case CueTextTokenKind.Text:
                    nodes.Add(new CueDomNode(CueDomNodeKind.Text, token.Text, Depth: openElements.Count));
                    break;
                case CueTextTokenKind.Timestamp:
                    // Timestamp tags are WebVTT timestamp objects; the HTML construction
                    // ignores them, so they contribute no text (WPT track-webvtt-timestamp).
                    break;
                case CueTextTokenKind.StartTag:
                    var (elementTag, title, className, lang) = token.TagName switch
                    {
                        "b" => ("b", "", "", ""),
                        "i" => ("i", "", "", ""),
                        "u" => ("u", "", "", ""),
                        "ruby" => ("ruby", "", "", ""),
                        "rt" => ("rt", "", "", ""),
                        "v" => ("span", token.Annotation, "", ""),
                        "c" => ("span", "", string.Join(" ", token.Classes ?? Array.Empty<string>()), ""),
                        "lang" => ("span", "", "", token.Annotation),
                        _ => ("", "", "", "") // unsupported tag: ignored, contents still parse
                    };
                    if (elementTag.Length == 0) break;
                    nodes.Add(new CueDomNode(CueDomNodeKind.ElementStart, "", elementTag,
                        title, className, lang, Depth: openElements.Count));
                    openElements.Push((token.TagName, nodes.Count - 1));
                    break;
                case CueTextTokenKind.EndTag:
                    // Close the nearest matching open element; unmatched end tags are ignored.
                    while (openElements.Count > 0)
                    {
                        var top = openElements.Pop();
                        nodes.Add(new CueDomNode(CueDomNodeKind.ElementEnd, "", top.Tag, Depth: openElements.Count));
                        if (top.Tag == token.TagName) break;
                    }
                    break;
            }
        }
        while (openElements.Count > 0)
        {
            var top = openElements.Pop();
            nodes.Add(new CueDomNode(CueDomNodeKind.ElementEnd, "", top.Tag, Depth: openElements.Count));
        }
        return nodes;
    }
}

/// <summary>The kind of a flattened cue DOM node.</summary>
public enum CueDomNodeKind { Text, ElementStart, ElementEnd }

/// <summary>A flattened node from <see cref="WebVttCueText.BuildDomNodes"/>: text runs and
/// explicit element start/end markers with the depth at which they occur, so a consumer can
/// rebuild the tree without re-implementing the token rules.</summary>
public sealed record CueDomNode(
    CueDomNodeKind Kind,
    string Text,
    string TagName = "",
    string Title = "",
    string ClassName = "",
    string Lang = "",
    int Depth = 0);
