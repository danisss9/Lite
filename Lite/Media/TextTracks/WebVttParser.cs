using System.Text;

namespace Lite.Media;

/// <summary>One cue parsed out of a WebVTT resource: identifier, timings, settings and the raw
/// cue payload text. Rendering-level interpretation of the payload lives in
/// <see cref="WebVttCueText"/>; this type is the format-level parse result only.</summary>
public sealed record WebVttCueData(
    string Id,
    double StartTime,
    double EndTime,
    IReadOnlyDictionary<string, string> Settings,
    string Payload);

/// <summary>The parse result of a WebVTT resource: the cues that survived parsing, in file
/// order. Malformed blocks are dropped per the WebVTT parsing rules (cue recovery) and never
/// surface here.</summary>
public sealed record WebVttDocument(IReadOnlyList<WebVttCueData> Cues);

/// <summary>
/// WebVTT file format parser (the out-of-band text track format HTML 5.0 §4.7.10.12.3 fetches
/// for a <c>track</c> element's <c>src</c>). Pure functions over a decoded string — no engine,
/// no network, no DOM — so the whole format surface is unit-testable without a page.
///
/// Implements the WebVTT parsing algorithm's block level: the WEBVTT magic header, NOTE/STYLE/
/// REGION block skipping, cue identifier lines, the cue timings line ("start --> end" plus
/// settings) and payload collection, with malformed cues dropped and parsing continuing
/// (the spec's cue recovery). Timestamp syntax is [hh:]mm:ss.mmm with the fraction optional.
/// </summary>
public static class WebVttParser
{
    public static WebVttDocument Parse(string text)
    {
        var cues = new List<WebVttCueData>();
        if (text is null) return new WebVttDocument(cues);

        // Input stream preprocessing strips exactly one leading BOM (the same single-strip rule
        // the encoding sniffer applies to documents).
        if (text.Length > 0 && text[0] == '\uFEFF') text = text[1..];

        var lines = SplitLines(text);
        if (lines.Count == 0) return new WebVttDocument(cues);

        // Magic header: "WEBVTT" followed by a space/tab and anything, or the line alone.
        var header = lines[0];
        if (!header.StartsWith("WEBVTT", StringComparison.Ordinal)) return new WebVttDocument(cues);
        if (header.Length > 6 && header[6] is not (' ' or '\t')) return new WebVttDocument(cues);

        var i = 1;
        while (i < lines.Count)
        {
            // Skip blank lines between blocks.
            if (lines[i].Length == 0) { i++; continue; }

            var blockStart = i;
            while (i < lines.Count && lines[i].Length > 0) i++;
            var block = lines.GetRange(blockStart, i - blockStart);

            var first = block[0];
            // Comment blocks: "NOTE" alone or followed by space/tab.
            if (first.Equals("NOTE", StringComparison.Ordinal) ||
                (first.StartsWith("NOTE", StringComparison.Ordinal) && first.Length > 4 && first[4] is ' ' or '\t'))
                continue;
            // STYLE and REGION blocks carry no cues.
            if (first.Equals("STYLE", StringComparison.Ordinal) || first.Equals("REGION", StringComparison.Ordinal))
                continue;

            if (TryParseCue(block, out var cue)) cues.Add(cue);
            // A malformed block is dropped and parsing continues at the next block (cue recovery).
        }
        return new WebVttDocument(cues);
    }

    private static bool TryParseCue(List<string> block, out WebVttCueData cue)
    {
        cue = null!;
        var lineIndex = 0;
        var id = string.Empty;

        // An identifier line is any line before the timings line that does not contain "-->".
        if (!block[0].Contains("-->", StringComparison.Ordinal))
        {
            id = block[0];
            lineIndex = 1;
            if (lineIndex >= block.Count) return false;
        }

        var timings = block[lineIndex];
        var arrow = timings.IndexOf("-->", StringComparison.Ordinal);
        if (arrow < 0) return false;

        var startText = timings[..arrow].Trim();
        var rest = timings[(arrow + 3)..].TrimStart();
        var endLength = rest.IndexOfAny(new[] { ' ', '\t' });
        var endText = endLength < 0 ? rest : rest[..endLength];
        var settingsText = endLength < 0 ? string.Empty : rest[(endLength + 1)..];

        if (!TryParseTimestamp(startText, out var start)) return false;
        if (!TryParseTimestamp(endText, out var end)) return false;
        // WebVTT cue timings: an end earlier than the start makes the cue malformed.
        if (end < start) return false;

        var settings = ParseSettings(settingsText);
        var payload = string.Join("\n", block.GetRange(lineIndex + 1, block.Count - lineIndex - 1));
        cue = new WebVttCueData(id, start, end, settings, payload);
        return true;
    }

    /// <summary>WebVTT cue settings: space-separated tokens, "key:value" or bare "key".</summary>
    private static IReadOnlyDictionary<string, string> ParseSettings(string settingsText)
    {
        var settings = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var token in settingsText.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = token.IndexOf(':');
            if (colon < 0) settings[token] = string.Empty;
            else settings[token[..colon]] = token[(colon + 1)..];
        }
        return settings;
    }

    /// <summary>
    /// WebVTT timestamp: [hh:]mm:ss.mmm — hours optional (two or more digits when present),
    /// minutes two digits (or more when hours are absent, allowing &gt;59), seconds two digits,
    /// fraction one to three digits after a dot. Returns seconds as a double.
    /// </summary>
    public static bool TryParseTimestamp(string text, out double seconds)
    {
        seconds = 0;
        if (string.IsNullOrEmpty(text)) return false;

        var parts = text.Split(':');
        if (parts.Length is < 2 or > 3) return false;

        var hours = 0;
        var minutesPart = parts[^2];
        var secondsPart = parts[^1];
        if (parts.Length == 3)
        {
            if (!TryParseDigits(parts[0], minLength: 2, out hours)) return false;
            if (minutesPart.Length != 2) return false;
        }
        else if (minutesPart.Length < 2) return false;

        if (!TryParseDigits(minutesPart, minLength: 2, out var minutes)) return false;

        var dot = secondsPart.IndexOf('.');
        var secondsDigits = dot < 0 ? secondsPart : secondsPart[..dot];
        var fractionDigits = dot < 0 ? string.Empty : secondsPart[(dot + 1)..];
        if (secondsDigits.Length != 2) return false;
        if (dot >= 0 && (fractionDigits.Length is < 1 or > 3)) return false;
        if (!TryParseDigits(secondsDigits, minLength: 2, out var secs)) return false;

        var millis = 0;
        if (fractionDigits.Length > 0)
        {
            // The fraction is milliseconds, right-padded to three digits (".5" = 500 ms).
            if (!TryParseDigits(fractionDigits, minLength: 1, out millis)) return false;
            while (fractionDigits.Length < 3) { millis *= 10; fractionDigits += "0"; }
        }

        seconds = hours * 3600 + minutes * 60 + secs + millis / 1000.0;
        return true;
    }

    private static bool TryParseDigits(string text, int minLength, out int value)
    {
        value = 0;
        if (text.Length < minLength) return false;
        foreach (var c in text)
        {
            if (c is < '0' or > '9') return false;
            value = value * 10 + (c - '0');
        }
        return true;
    }

    private static List<string> SplitLines(string text)
    {
        var lines = new List<string>();
        var current = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n') i++;
                lines.Add(current.ToString());
                current.Clear();
            }
            else if (c == '\n')
            {
                lines.Add(current.ToString());
                current.Clear();
            }
            else current.Append(c);
        }
        lines.Add(current.ToString());
        return lines;
    }
}
