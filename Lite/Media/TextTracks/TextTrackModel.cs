namespace Lite.Media;

/// <summary>Text track mode (HTML 5.0 §4.7.10.12.5's TextTrackMode enum).</summary>
public enum TextTrackMode { Disabled, Hidden, Showing }

/// <summary>Text track kind (HTML 5.0 §4.7.10.12.5's TextTrackKind enum).</summary>
public enum TextTrackKind { Subtitles, Captions, Descriptions, Chapters, Metadata }

/// <summary>HTMLTrackElement.readyState values (HTML 5.0 §4.7.9: NONE/LOADING/LOADED/ERROR).</summary>
public enum TextTrackReadiness { None = 0, Loading = 1, Loaded = 2, Error = 3 }

/// <summary>
/// A text track cue (HTML 5.0 §4.7.10.12.5's TextTrackCue). Engine-level model: no engine
/// references, no JS wrappers — the script surface lives in <see cref="JsTextTrackCue"/>.
/// Times are seconds. The WebVTT rendering settings (line/position/size/align/vertical/
/// snapToLines) are parsed and stored but carry no 2014 IDL surface (they arrived with the
/// post-REC VTTCue split); they are kept so the parser's output is not lost.
/// </summary>
public sealed class TextTrackCueModel
{
    private static long _nextSequence;

    public TextTrackCueModel(double startTime, double endTime, string text)
    {
        StartTime = startTime;
        EndTime = endTime;
        Text = text ?? string.Empty;
        Sequence = ++_nextSequence;
    }

    /// <summary>Creation order, the final cue-order tiebreak (stable for equal times).</summary>
    public long Sequence { get; }

    public string Id { get; set; } = string.Empty;
    public double StartTime { get; set; }
    public double EndTime { get; set; }
    public bool PauseOnExit { get; set; }
    public string Text { get; set; }

    /// <summary>The track this cue is listed in, or null when standalone.</summary>
    public TextTrackModel? Track { get; internal set; }

    /// <summary>WebVTT cue settings parsed from the resource (empty for script-created cues).</summary>
    public IReadOnlyDictionary<string, string> Settings { get; set; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>True while the cue's active interval contains the current playback position.</summary>
    public bool Active { get; internal set; }

    /// <summary>Text track cue order (WPT track-cue-order vectors): start time ascending, then
    /// end time DESCENDING, then creation sequence. The descending end time is what the WPT
    /// mutation tests pin: with equal start times a cue whose endTime grows moves FIRST.</summary>
    public int CompareTo(TextTrackCueModel other)
    {
        var byStart = StartTime.CompareTo(other.StartTime);
        if (byStart != 0) return byStart;
        var byEnd = other.EndTime.CompareTo(EndTime); // descending
        if (byEnd != 0) return byEnd;
        return Sequence.CompareTo(other.Sequence);
    }
}

/// <summary>
/// A text track cue list (HTML 5.0 §4.7.10.12.5's TextTrackCueList). A stable, live view over
/// a backing list: the same object answers every read (WPT asserts t.cues === t.cues), and
/// mutations through the track are visible through it.
/// </summary>
public sealed class TextTrackCueListModel
{
    private readonly List<TextTrackCueModel> _backing;

    public TextTrackCueListModel(List<TextTrackCueModel> backing) => _backing = backing;

    public int Length => _backing.Count;

    public TextTrackCueModel? this[int index] =>
        index >= 0 && index < _backing.Count ? _backing[index] : null;

    /// <summary>getCueById: the first cue whose identifier matches; the empty string never
    /// matches (WPT TextTrackCueList/getCueById asserts "" → null even when a cue has no id).</summary>
    public TextTrackCueModel? GetCueById(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (var cue in _backing)
            if (string.Equals(cue.Id, id, StringComparison.Ordinal)) return cue;
        return null;
    }
}

/// <summary>
/// A text track (HTML 5.0 §4.7.10.12.5's TextTrack). Either script-created (addTextTrack:
/// fixed kind/label/language, empty id) or backed by a &lt;track&gt; element (kind/label/
/// language/id read live from the element's content attributes, so attribute mutations show
/// through — WPT TextTrack/label asserts track.label = 'baz' changes t2.label).
/// </summary>
public sealed class TextTrackModel
{
    private readonly List<TextTrackCueModel> _cues = new();
    private readonly List<TextTrackCueModel> _activeCues = new();
    private readonly TextTrackCueListModel _cuesView;
    private readonly TextTrackCueListModel _activeCuesView;
    private TextTrackMode _mode = TextTrackMode.Hidden;

    /// <summary>Script-created track.</summary>
    public TextTrackModel(TextTrackKind kind, string label, string language)
    {
        _kind = kind;
        _label = label ?? string.Empty;
        _language = language ?? string.Empty;
        _id = string.Empty;
        _cuesView = new TextTrackCueListModel(_cues);
        _activeCuesView = new TextTrackCueListModel(_activeCues);
    }

    /// <summary>Element-backed track: the accessors read the content attributes live. A track
    /// element's text track starts <b>disabled</b> (WPT TextTrack/mode asserts
    /// createElement('track').track.mode === 'disabled' initially), unlike addTextTrack's
    /// hidden — the field default below is overridden here.</summary>
    public TextTrackModel(Func<TextTrackKind> kind, Func<string> label, Func<string> language, Func<string> id)
    {
        _kindReader = kind;
        _labelReader = label;
        _languageReader = language;
        _idReader = id;
        _mode = TextTrackMode.Disabled;
        _cuesView = new TextTrackCueListModel(_cues);
        _activeCuesView = new TextTrackCueListModel(_activeCues);
    }

    private readonly TextTrackKind _kind;
    private readonly string _label = string.Empty;
    private readonly string _language = string.Empty;
    private readonly string _id = string.Empty;
    private readonly Func<TextTrackKind>? _kindReader;
    private readonly Func<string>? _labelReader;
    private readonly Func<string>? _languageReader;
    private readonly Func<string>? _idReader;

    public TextTrackKind Kind => _kindReader?.Invoke() ?? _kind;
    public string Label => _labelReader?.Invoke() ?? _label;
    public string Language => _languageReader?.Invoke() ?? _language;
    public string Id => _idReader?.Invoke() ?? _id;

    /// <summary>In-band metadata dispatch type: always empty for out-of-band/script tracks.</summary>
    public string InBandMetadataTrackDispatchType => string.Empty;

    /// <summary>The current playback position, supplied by the owning media element.</summary>
    public Func<double>? CurrentTime { get; set; }

    /// <summary>Raised when the active cue set may have changed (cuechange notification).</summary>
    public Action? ActiveCuesChanged { get; set; }

    public TextTrackMode Mode
    {
        get => _mode;
        set
        {
            if (_mode == value) return;
            _mode = value;
            RecomputeActiveCues();
            ModeChanged?.Invoke();
        }
    }

    /// <summary>Raised when the mode changed (the list's change event, §4.7.10.12.7).</summary>
    public Action? ModeChanged { get; set; }

    /// <summary>Cue times mutated through the script surface: re-sort into cue order and
    /// recompute the active set (WPT track-cue-order's startTime/endTime mutation vectors).</summary>
    internal void NotifyCueTimesChanged()
    {
        _cues.Sort(TextTrackCueModelComparer.Instance);
        RecomputeActiveCues();
    }

    /// <summary>mode setter from script: only the three exact enum strings take effect; any
    /// other value is ignored (WPT TextTrack/mode's wrong-value matrix).</summary>
    public void SetModeFromString(string value)
    {
        switch (value)
        {
            case "disabled": Mode = TextTrackMode.Disabled; break;
            case "hidden": Mode = TextTrackMode.Hidden; break;
            case "showing": Mode = TextTrackMode.Showing; break;
            // anything else: ignored, mode unchanged
        }
    }

    public string ModeString => _mode switch
    {
        TextTrackMode.Disabled => "disabled",
        TextTrackMode.Hidden => "hidden",
        _ => "showing"
    };

    /// <summary>cues: null while the mode is disabled (the REC IDL types it nullable; WPT
    /// TextTrack/cues asserts null at disabled), else the stable live view.</summary>
    public TextTrackCueListModel? Cues => _mode == TextTrackMode.Disabled ? null : _cuesView;

    /// <summary>activeCues: null while disabled, else the stable live view of the cues whose
    /// interval contains the current playback position.</summary>
    public TextTrackCueListModel? ActiveCues => _mode == TextTrackMode.Disabled ? null : _activeCuesView;

    /// <summary>All cues regardless of mode (engine-internal use).</summary>
    public IReadOnlyList<TextTrackCueModel> AllCues => _cues;

    /// <summary>
    /// addCue (HTML 5.0 §4.7.10.12.5): a cue already listed in another track is removed from
    /// that track first (move semantics — WPT TextTrack/addCue asserts c1.track follows the
    /// second addCue); adding to the same track twice is a no-op. The list re-sorts into cue
    /// order and the active set is recomputed.
    /// </summary>
    public void AddCue(TextTrackCueModel cue)
    {
        if (cue.Track == this && _cues.Contains(cue)) return;
        cue.Track?.RemoveCueInternal(cue);
        cue.Track = this;
        _cues.Add(cue);
        _cues.Sort(TextTrackCueModelComparer.Instance);
        RecomputeActiveCues();
    }

    /// <summary>
    /// removeCue: removes the cue if listed; the caller maps a miss to NotFoundError
    /// (WPT TextTrack/removeCue asserts NOT_FOUND_ERR for a cue not in this track).
    /// </summary>
    public bool RemoveCue(TextTrackCueModel cue)
    {
        if (!RemoveCueInternal(cue)) return false;
        RecomputeActiveCues();
        return true;
    }

    private bool RemoveCueInternal(TextTrackCueModel cue)
    {
        if (!_cues.Remove(cue)) return false;
        if (ReferenceEquals(cue.Track, this)) cue.Track = null;
        cue.Active = false;
        _activeCues.Remove(cue);
        return true;
    }

    /// <summary>Recomputes the active set from the current playback position and raises
    /// <see cref="ActiveCuesChanged"/> when membership changed (the cuechange trigger).</summary>
    public void RecomputeActiveCues()
    {
        var now = CurrentTime?.Invoke() ?? 0.0;
        var changed = false;
        if (_mode == TextTrackMode.Disabled)
        {
            if (_activeCues.Count > 0) { _activeCues.Clear(); changed = true; }
            foreach (var cue in _cues) cue.Active = false;
        }
        else
        {
            var next = _cues.Where(c => c.StartTime <= now && now < c.EndTime).ToList();
            if (!next.SequenceEqual(_activeCues))
            {
                foreach (var cue in _activeCues) cue.Active = false;
                _activeCues.Clear();
                _activeCues.AddRange(next);
                foreach (var cue in _activeCues) cue.Active = true;
                changed = true;
            }
        }
        if (changed) ActiveCuesChanged?.Invoke();
    }

    private sealed class TextTrackCueModelComparer : IComparer<TextTrackCueModel>
    {
        public static readonly TextTrackCueModelComparer Instance = new();
        public int Compare(TextTrackCueModel? x, TextTrackCueModel? y) =>
            x is null ? (y is null ? 0 : -1) : y is null ? 1 : x.CompareTo(y);
    }
}

/// <summary>
/// A media element's list of text tracks (HTML 5.0 §4.7.10.12.5's TextTrackList). Stable
/// identity across reads; add/remove raise the addtrack/removetrack notifications through
/// <see cref="TrackAdded"/>/<see cref="TrackRemoved"/> (the REC fires them as trusted
/// TrackEvent-interface events at this list object, §4.7.10.12.3).
/// </summary>
public sealed class TextTrackListModel
{
    private readonly List<TextTrackModel> _tracks = new();

    public int Length => _tracks.Count;

    public TextTrackModel? this[int index] =>
        index >= 0 && index < _tracks.Count ? _tracks[index] : null;

    public IReadOnlyList<TextTrackModel> Tracks => _tracks;

    /// <summary>Fired after a track is added; the argument is the added track.</summary>
    public Action<TextTrackModel>? TrackAdded { get; set; }

    /// <summary>Fired after a track is removed; the argument is the removed track.</summary>
    public Action<TextTrackModel>? TrackRemoved { get; set; }

    /// <summary>Fired when a track's mode changed (the change event, §4.7.10.12.7).</summary>
    public Action? Changed { get; set; }

    public void Add(TextTrackModel track)
    {
        if (_tracks.Contains(track)) return;
        _tracks.Add(track);
        // A member track's mode change is this list's change event (§4.7.10.12.7).
        track.ModeChanged = () => Changed?.Invoke();
        TrackAdded?.Invoke(track);
    }

    public bool Remove(TextTrackModel track)
    {
        if (!_tracks.Remove(track)) return false;
        TrackRemoved?.Invoke(track);
        return true;
    }

    /// <summary>getTrackById: the first track whose id matches — the empty string matches the
    /// first id-less track (WPT TextTrackList/getTrackById asserts getTrackById('') → track1).</summary>
    public TextTrackModel? GetTrackById(string id)
    {
        foreach (var track in _tracks)
            if (string.Equals(track.Id, id, StringComparison.Ordinal)) return track;
        return null;
    }
}
