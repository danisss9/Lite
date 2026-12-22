using System.Runtime.CompilerServices;
using Lite.Models;

namespace Lite.Media;

/// <summary>Per-node text track state for one layout node.</summary>
internal sealed class TextTrackNodeState
{
    /// <summary>The media element's list of text tracks (AUDIO/VIDEO nodes).</summary>
    public TextTrackListModel? TextTracks;

    /// <summary>The track element's corresponding text track (TRACK nodes).</summary>
    public TextTrackModel? TrackElementTrack;

    /// <summary>HTMLTrackElement.readyState (NONE/LOADING/LOADED/ERROR).</summary>
    public TextTrackReadiness Readiness = TextTrackReadiness.None;
}

/// <summary>
/// Owns the text track state attached to layout nodes (HTML 5.0 §4.7.10.12.3's "text track"
/// corresponding to a <c>track</c> element, and §4.7.10's media element list of text tracks).
/// State lives in a <see cref="ConditionalWeakTable"/> keyed by the node — the same pattern
/// <c>JsElement</c> uses for its wrappers — so no edit to <c>LayoutNode</c> (another agent's
/// custody) is needed. Element-backed tracks read kind/label/language/id live from the
/// content attributes, so attribute mutations show through the TextTrack object (WPT
/// TextTrack/label, TextTrack/language).
/// </summary>
public static class TextTrackSurface
{
    private static readonly ConditionalWeakTable<LayoutNode, TextTrackNodeState> _states = new();

    private static TextTrackNodeState State(LayoutNode node) => _states.GetValue(node, _ => new TextTrackNodeState());

    /// <summary>The media element's list of text tracks, created on first use.</summary>
    public static TextTrackListModel ForMediaElement(LayoutNode node)
        => State(node).TextTracks ??= new TextTrackListModel();

    /// <summary>The track element's corresponding text track, created on first use. The same
    /// object answers every read (WPT HTMLTrackElement/track asserts track.track === track.track).</summary>
    public static TextTrackModel ForTrackElement(LayoutNode node)
    {
        var state = State(node);
        return state.TrackElementTrack ??= new TextTrackModel(
            kind: () => ParseKindReflected(node.Attributes.GetValueOrDefault("kind", null)),
            label: () => node.Attributes.GetValueOrDefault("label", string.Empty),
            language: () => node.Attributes.GetValueOrDefault("srclang", string.Empty),
            id: () => node.Attributes.GetValueOrDefault("id", string.Empty));
    }

    public static TextTrackReadiness GetReadiness(LayoutNode node) => State(node).Readiness;

    public static void SetReadiness(LayoutNode node, TextTrackReadiness readiness)
        => State(node).Readiness = readiness;

    // ---- kind parsing (HTML 5.0 §4.7.9's "limited to only known values" reflection) ----

    private static readonly (string Name, TextTrackKind Kind)[] KindNames =
    {
        ("subtitles", TextTrackKind.Subtitles),
        ("captions", TextTrackKind.Captions),
        ("descriptions", TextTrackKind.Descriptions),
        ("chapters", TextTrackKind.Chapters),
        ("metadata", TextTrackKind.Metadata),
    };

    /// <summary>The canonical lowercase name of a kind (the IDL string form).</summary>
    public static string KindToString(TextTrackKind kind) => kind switch
    {
        TextTrackKind.Subtitles => "subtitles",
        TextTrackKind.Captions => "captions",
        TextTrackKind.Descriptions => "descriptions",
        TextTrackKind.Chapters => "chapters",
        _ => "metadata"
    };

    /// <summary>
    /// addTextTrack's kind argument: an exact (case-sensitive) match against the five enum
    /// values; anything else is a TypeError (WPT HTMLMediaElement/addTextTrack asserts
    /// 'foo', 'SUBTITLES', null and undefined all throw).
    /// </summary>
    public static bool TryParseKindExact(string value, out TextTrackKind kind)
    {
        foreach (var (name, k) in KindNames)
            if (string.Equals(value, name, StringComparison.Ordinal)) { kind = k; return true; }
        kind = default;
        return false;
    }

    /// <summary>
    /// The track element's kind content attribute, reflected "limited to only known values":
    /// missing → subtitles; an ASCII case-insensitive match wins ('CAPTIONS' → captions);
    /// anything else → metadata. The fold is ASCII-only: Turkish dotted/dotless i do not match
    /// (WPT HTMLTrackElement/kind's \u0130/\u0131 cases assert metadata).
    /// </summary>
    public static TextTrackKind ParseKindReflected(string? attributeValue)
    {
        if (attributeValue is null) return TextTrackKind.Subtitles;
        foreach (var (name, k) in KindNames)
            if (AsciiEqualsIgnoreCase(attributeValue, name)) return k;
        return TextTrackKind.Metadata;
    }

    /// <summary>ASCII-only case-insensitive equality (no invariant-culture folding).</summary>
    private static bool AsciiEqualsIgnoreCase(string a, string b)
    {
        if (a.Length != b.Length) return false;
        for (var i = 0; i < a.Length; i++)
        {
            var ca = a[i];
            var cb = b[i];
            if (ca == cb) continue;
            if (ca is >= 'A' and <= 'Z') ca = (char)(ca + ('a' - 'A'));
            if (cb is >= 'A' and <= 'Z') cb = (char)(cb + ('a' - 'A'));
            if (ca != cb) return false;
        }
        return true;
    }
}
