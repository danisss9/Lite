using Lite.Media;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// S8 batch 1 (P11): the WebVTT text-track capability — the file-format parser, the cue text
/// tokenizer, and the TextTrack/Cue/List models behind the script surface. The WPT entries
/// themselves stay red until the S2/S3 entry-point patch requests land
/// (docs/html5-phase/patches/s8-b1-*.diff); these pins hold the 2014 REC semantics
/// (HTML 5.0 §4.7.10.12.3/§4.7.10.12.5/§4.7.10.12.7) independently of that wiring.
/// </summary>
public static class TextTrackTests
{
    // ----- WebVTT file format parser ---------------------------------------------------------

    [Test]
    public static void WebVtt_ParsesBasicCueWithTimingsAndPayload()
    {
        var doc = WebVttParser.Parse("WEBVTT\n\n00:00:01.000 --> 00:00:02.000\ntest\n");
        Equal(1, doc.Cues.Count);
        EqualDouble(1.0, doc.Cues[0].StartTime);
        EqualDouble(2.0, doc.Cues[0].EndTime);
        Equal("test", doc.Cues[0].Payload);
        Equal("", doc.Cues[0].Id);
    }

    [Test]
    public static void WebVtt_ParsesCueIdentifierAndSettings()
    {
        var doc = WebVttParser.Parse("WEBVTT\n\nmy-id\n00:01.000 --> 00:02.500 line:90% position:10% align:start\npayload\n");
        Equal(1, doc.Cues.Count);
        Equal("my-id", doc.Cues[0].Id);
        EqualDouble(1.0, doc.Cues[0].StartTime);
        EqualDouble(2.5, doc.Cues[0].EndTime);
        Equal("90%", doc.Cues[0].Settings.GetValueOrDefault("line", ""));
        Equal("10%", doc.Cues[0].Settings.GetValueOrDefault("position", ""));
        Equal("start", doc.Cues[0].Settings.GetValueOrDefault("align", ""));
    }

    [Test]
    public static void WebVtt_TimestampFormats()
    {
        True(WebVttParser.TryParseTimestamp("00:01.000", out var a)); EqualDouble(1.0, a);          // mm:ss.mmm
        True(WebVttParser.TryParseTimestamp("01:00:00.000", out var b)); EqualDouble(3600.0, b);    // hh:mm:ss.mmm
        True(WebVttParser.TryParseTimestamp("00:00.5", out var c)); EqualDouble(0.5, c);            // 1-digit fraction pads right
        True(WebVttParser.TryParseTimestamp("00:00.250", out var d)); EqualDouble(0.25, d);
        True(WebVttParser.TryParseTimestamp("60:00.000", out var e)); EqualDouble(3600.0, e);      // minutes > 59 without hours
        True(!WebVttParser.TryParseTimestamp("1:00.000", out _));                            // minutes need 2 digits
        True(!WebVttParser.TryParseTimestamp("00:1.000", out _));                             // seconds need 2 digits
        True(!WebVttParser.TryParseTimestamp("00:00.", out _));                               // empty fraction
        True(!WebVttParser.TryParseTimestamp("00:00.0000", out _));                          // fraction > 3 digits
        True(!WebVttParser.TryParseTimestamp("ab:cd.ef", out _));                            // non-digits
        True(!WebVttParser.TryParseTimestamp("00:00:00:00.000", out _));                     // too many parts
    }

    [Test]
    public static void WebVtt_MagicHeaderIsRequired()
    {
        Equal(0, WebVttParser.Parse("NOTWEBVTT\n\n00:00.000 --> 00:01.000\nx\n").Cues.Count);
        Equal(0, WebVttParser.Parse("WEBVTTX\n\n00:00.000 --> 00:01.000\nx\n").Cues.Count); // header must end at a space/tab/EOL
        Equal(1, WebVttParser.Parse("WEBVTT - comment text\n\n00:00.000 --> 00:01.000\nx\n").Cues.Count);
        Equal(1, WebVttParser.Parse("\uFEFFWEBVTT\n\n00:00.000 --> 00:01.000\nx\n").Cues.Count); // one BOM stripped
    }

    [Test]
    public static void WebVtt_SkipsNoteStyleRegionBlocks()
    {
        var text = "WEBVTT\n\nNOTE this is a comment\nspanning lines\n\nSTYLE\n::cue { color: red }\n\nREGION\nid:fred\n\n00:00.000 --> 00:01.000\nreal cue\n";
        var doc = WebVttParser.Parse(text);
        Equal(1, doc.Cues.Count);
        Equal("real cue", doc.Cues[0].Payload);
    }

    [Test]
    public static void WebVtt_MalformedCuesAreDroppedAndParsingContinues()
    {
        var text = "WEBVTT\n\n00:00.000 --> 00:01.000\nok\n\nbad timestamp here\n\n00:99.000 --> 00:01.000\nend before start\n\n00:02.000 --> 00:03.000\nalso ok\n";
        var doc = WebVttParser.Parse(text);
        Equal(2, doc.Cues.Count);
        Equal("ok", doc.Cues[0].Payload);
        Equal("also ok", doc.Cues[1].Payload);
    }

    [Test]
    public static void WebVtt_PayloadKeepsInteriorBlankLineHandlingAndCrlf()
    {
        var doc = WebVttParser.Parse("WEBVTT\r\n\r\n00:00.000 --> 00:01.000\r\nline one\r\nline two\r\n\r\n00:02.000 --> 00:03.000\r\nsecond\r\n");
        Equal(2, doc.Cues.Count);
        Equal("line one\nline two", doc.Cues[0].Payload);
    }

    // ----- WebVTT cue text tokenizer ----------------------------------------------------------

    [Test]
    public static void CueText_TokenizesTextTagsTimestampsAndEntities()
    {
        var tokens = WebVttCueText.Tokenize("A &amp; B <b>bold</b> <00:00:01.000>tail");
        Equal(7, tokens.Count);
        True(tokens[0].Kind == CueTextTokenKind.Text);
        Equal("A & B ", tokens[0].Text);
        True(tokens[1].Kind == CueTextTokenKind.StartTag);
        Equal("b", tokens[1].TagName);
        True(tokens[2].Kind == CueTextTokenKind.Text);
        Equal("bold", tokens[2].Text);
        True(tokens[3].Kind == CueTextTokenKind.EndTag);
        Equal("b", tokens[3].TagName);
        Equal(" ", tokens[4].Text); // the space between the tags is its own text run
        True(tokens[5].Kind == CueTextTokenKind.Timestamp);
        Equal("tail", tokens[6].Text);
    }

    [Test]
    public static void CueText_VoiceClassAndLangAnnotations()
    {
        var tokens = WebVttCueText.Tokenize("<v Roger Bingham>Hi</v> <c.yellow>there</c> <lang en-US>yo</lang>");
        Equal("v", tokens[0].TagName);
        Equal("Roger Bingham", tokens[0].Annotation);
        Equal("c", tokens[4].TagName);
        Equal("yellow", tokens[4].Classes![0]);
        Equal("lang", tokens[8].TagName);
        Equal("en-US", tokens[8].Annotation);
    }

    [Test]
    public static void CueText_BuildDomNodesDropsTimestampsAndUnsupportedTags()
    {
        // WPT track-webvtt-timestamp: timestamp tags contribute no text.
        var nodes = WebVttCueText.BuildDomNodes("This cue is painted on.<00:00:01.000> But since the last two timestamps are out of order, they are ignored.");
        var text = string.Concat(nodes.Where(n => n.Kind == CueDomNodeKind.Text).Select(n => n.Text));
        Equal("This cue is painted on. But since the last two timestamps are out of order, they are ignored.", text);

        // Unsupported markup: the tag is dropped, its text content stays.
        var unsupported = WebVttCueText.BuildDomNodes("a<blink>beep</blink>c");
        var unsupportedText = string.Concat(unsupported.Where(n => n.Kind == CueDomNodeKind.Text).Select(n => n.Text));
        Equal("abeepc", unsupportedText);
        True(!unsupported.Any(n => n.Kind == CueDomNodeKind.ElementStart));
    }

    [Test]
    public static void CueText_BuildDomNodesMapsSupportedTags()
    {
        var nodes = WebVttCueText.BuildDomNodes("<b>x</b><v Ann>hi</v><c.red>y</c>");
        var starts = nodes.Where(n => n.Kind == CueDomNodeKind.ElementStart).ToList();
        Equal(3, starts.Count);
        Equal("b", starts[0].TagName);
        Equal("span", starts[1].TagName);
        Equal("Ann", starts[1].Title);
        Equal("span", starts[2].TagName);
        Equal("red", starts[2].ClassName);
    }

    // ----- cue order (WPT track/track-element/track-cue-order.html vectors) -------------------

    private static string CueTextOrder(TextTrackModel track) =>
        string.Concat(track.AllCues.Select(c => c.Text));

    [Test]
    public static void CueOrder_StartTimeAscending()
    {
        var track = new TextTrackModel(TextTrackKind.Subtitles, "", "");
        track.AddCue(new TextTrackCueModel(8, 9, "1"));
        track.AddCue(new TextTrackCueModel(4, 5, "2"));
        track.AddCue(new TextTrackCueModel(2, 3, "3"));
        Equal("321", CueTextOrder(track));
    }

    [Test]
    public static void CueOrder_EqualStartTimesEndTimeDescending()
    {
        var track = new TextTrackModel(TextTrackKind.Subtitles, "", "");
        track.AddCue(new TextTrackCueModel(2, 9, "1"));
        track.AddCue(new TextTrackCueModel(2, 3, "2"));
        track.AddCue(new TextTrackCueModel(2, 5, "3"));
        Equal("132", CueTextOrder(track));
    }

    [Test]
    public static void CueOrder_EqualTimesKeepInsertionOrder()
    {
        var track = new TextTrackModel(TextTrackKind.Subtitles, "", "");
        track.AddCue(new TextTrackCueModel(2, 3, "1"));
        track.AddCue(new TextTrackCueModel(2, 3, "2"));
        track.AddCue(new TextTrackCueModel(2, 3, "3"));
        Equal("123", CueTextOrder(track));
    }

    [Test]
    public static void CueOrder_TimeMutationsReSort()
    {
        // WPT track-cue-order's mutation vectors: startTime moves the cue, endTime moves it
        // against the descending-end rule.
        var track = new TextTrackModel(TextTrackKind.Subtitles, "", "");
        var c1 = new TextTrackCueModel(2, 5, "1");
        var c2 = new TextTrackCueModel(2, 5, "2");
        var c3 = new TextTrackCueModel(2, 5, "3");
        track.AddCue(c1); track.AddCue(c2); track.AddCue(c3);
        Equal("123", CueTextOrder(track));

        c1.StartTime = 4;
        track.NotifyCueTimesChanged();
        Equal("231", CueTextOrder(track));

        c1.StartTime = 2;
        track.NotifyCueTimesChanged();
        Equal("123", CueTextOrder(track));

        c3.EndTime = 9;
        track.NotifyCueTimesChanged();
        Equal("312", CueTextOrder(track));

        c1.EndTime = 3;
        track.NotifyCueTimesChanged();
        Equal("321", CueTextOrder(track));
    }

    // ----- TextTrack model --------------------------------------------------------------------

    [Test]
    public static void TextTrack_InitialModeDiffersByOrigin()
    {
        // WPT HTMLMediaElement/addTextTrack asserts 'hidden'; WPT TextTrack/mode asserts a
        // track element's track starts 'disabled'.
        var scripted = new TextTrackModel(TextTrackKind.Subtitles, "", "");
        Equal("hidden", scripted.ModeString);
        var elementBacked = new TextTrackModel(() => TextTrackKind.Subtitles, () => "", () => "", () => "");
        Equal("disabled", elementBacked.ModeString);
    }

    [Test]
    public static void TextTrack_ModeSetterIgnoresInvalidValues()
    {
        var track = new TextTrackModel(TextTrackKind.Subtitles, "", "");
        Equal("hidden", track.ModeString); // script-created tracks start hidden (WPT addTextTrack)
        track.SetModeFromString("showing");
        Equal("showing", track.ModeString);
        foreach (var bad in new[] { "DISABLED", "disabled ", " disabled", "", "null", "1", "d\u0130sabled" })
        {
            track.SetModeFromString(bad);
            Equal("showing", track.ModeString);
        }
        track.SetModeFromString("disabled");
        Equal("disabled", track.ModeString);
    }

    [Test]
    public static void TextTrack_CuesAreNullWhenDisabled()
    {
        var track = new TextTrackModel(TextTrackKind.Subtitles, "", "");
        True(track.Cues is not null);
        True(track.ActiveCues is not null);
        track.Mode = TextTrackMode.Disabled;
        True(track.Cues is null);
        True(track.ActiveCues is null);
        track.Mode = TextTrackMode.Hidden;
        True(track.Cues is not null);
    }

    [Test]
    public static void TextTrack_AddCueMovesBetweenTracksAndRemoveCueReportsMisses()
    {
        var t1 = new TextTrackModel(TextTrackKind.Subtitles, "", "");
        var t2 = new TextTrackModel(TextTrackKind.Subtitles, "", "");
        var cue = new TextTrackCueModel(0, 1, "text1");

        t1.AddCue(cue);
        True(ReferenceEquals(t1, cue.Track));
        t1.AddCue(cue); // no-op
        Equal(1, t1.AllCues.Count);

        t2.AddCue(cue); // move semantics (WPT TextTrack/addCue)
        True(ReferenceEquals(t2, cue.Track));
        Equal(0, t1.AllCues.Count);
        Equal(1, t2.AllCues.Count);

        True(t2.RemoveCue(cue));
        True(cue.Track is null);
        True(!t1.RemoveCue(cue)); // NotFoundError mapped by the wrapper (WPT removeCue)
        True(!t2.RemoveCue(cue));
    }

    [Test]
    public static void TextTrack_ActiveCuesFollowThePlaybackPosition()
    {
        var now = 0.0;
        var track = new TextTrackModel(TextTrackKind.Subtitles, "", "") { CurrentTime = () => now };
        var cue = new TextTrackCueModel(1, 2, "x");
        track.AddCue(cue);
        Equal(0, track.ActiveCues!.Length);

        var changes = 0;
        track.ActiveCuesChanged = () => changes++;
        now = 1.5;
        track.RecomputeActiveCues();
        Equal(1, track.ActiveCues!.Length);
        True(cue.Active);
        Equal(1, changes);

        now = 2.5;
        track.RecomputeActiveCues();
        Equal(0, track.ActiveCues!.Length);
        True(!cue.Active);
        Equal(2, changes);

        // Disabled tracks clear the active set.
        now = 1.5;
        track.RecomputeActiveCues();
        Equal(1, track.ActiveCues!.Length);
        track.Mode = TextTrackMode.Disabled;
        Equal(0, track.AllCues.Count(c => c.Active));
    }

    [Test]
    public static void TextTrack_CueListIsAStableLiveView()
    {
        var track = new TextTrackModel(TextTrackKind.Subtitles, "", "");
        var view = track.Cues!;
        True(ReferenceEquals(view, track.Cues));
        var cue = new TextTrackCueModel(0, 1, "a") { Id = "foo" };
        track.AddCue(cue);
        Equal(1, view.Length);
        True(ReferenceEquals(cue, view[0]));
        True(view[5] is null);
        True(ReferenceEquals(cue, view.GetCueById("foo")));
        True(view.GetCueById("") is null);      // empty never matches (WPT getCueById)
        True(view.GetCueById("missing") is null);
        track.RemoveCue(cue);
        Equal(0, view.Length);                  // live: the same object sees the removal
    }

    // ----- TextTrackList model -----------------------------------------------------------------

    [Test]
    public static void TextTrackList_AddRemoveGetTrackByIdAndEvents()
    {
        var list = new TextTrackListModel();
        var added = new List<TextTrackModel>();
        var removed = new List<TextTrackModel>();
        list.TrackAdded = added.Add;
        list.TrackRemoved = removed.Add;

        var t1 = new TextTrackModel(TextTrackKind.Subtitles, "b", "");
        var t2 = new TextTrackModel(TextTrackKind.Captions, "a", "en");
        list.Add(t1);
        list.Add(t2);
        Equal(2, list.Length);
        Equal(2, added.Count);
        True(ReferenceEquals(t1, list[0]));
        True(list[7] is null);

        // getTrackById: '' matches the first id-less track (WPT TextTrackList/getTrackById).
        True(ReferenceEquals(t1, list.GetTrackById("")));
        True(list.GetTrackById("fake-id") is null);

        // A member track's mode change is the list's change event (§4.7.10.12.7).
        var changes = 0;
        list.Changed = () => changes++;
        t2.Mode = TextTrackMode.Showing;
        Equal(1, changes);

        True(list.Remove(t1));
        Equal(1, removed.Count);
        True(ReferenceEquals(t1, removed[0]));
        True(!list.Remove(t1));
    }

    // ----- kind parsing (HTML 5.0 §4.7.9 reflection + addTextTrack validation) -----------------

    [Test]
    public static void KindParsing_AddTextTrackRequiresExactEnumValues()
    {
        True(TextTrackSurface.TryParseKindExact("subtitles", out var k1)); True(k1 == TextTrackKind.Subtitles);
        True(TextTrackSurface.TryParseKindExact("captions", out var k2)); True(k2 == TextTrackKind.Captions);
        True(TextTrackSurface.TryParseKindExact("descriptions", out _));
        True(TextTrackSurface.TryParseKindExact("chapters", out _));
        True(TextTrackSurface.TryParseKindExact("metadata", out _));
        True(!TextTrackSurface.TryParseKindExact("SUBTITLES", out _)); // WPT addTextTrack: uppercase throws
        True(!TextTrackSurface.TryParseKindExact("foo", out _));
        True(!TextTrackSurface.TryParseKindExact("", out _));
    }

    [Test]
    public static void KindParsing_TrackElementReflectionIsAsciiCaseInsensitive()
    {
        True(TextTrackSurface.ParseKindReflected(null) == TextTrackKind.Subtitles);       // missing → subtitles
        True(TextTrackSurface.ParseKindReflected("CAPTIONS") == TextTrackKind.Captions);   // ASCII fold wins
        True(TextTrackSurface.ParseKindReflected("subtitles") == TextTrackKind.Subtitles);
        True(TextTrackSurface.ParseKindReflected("invalid") == TextTrackKind.Metadata);    // invalid → metadata
        True(TextTrackSurface.ParseKindReflected("CAPT\u0130ONS") == TextTrackKind.Metadata); // dotted İ: no fold
        True(TextTrackSurface.ParseKindReflected("capt\u0131ons") == TextTrackKind.Metadata); // dotless ı: no fold
        Equal("captions", TextTrackSurface.KindToString(TextTrackKind.Captions));
        Equal("metadata", TextTrackSurface.KindToString(TextTrackKind.Metadata));
    }

    // ----- JsTextTrackCue constructor validation (the REC constructor's time rules) ------------

    [Test]
    public static void CueConstructor_AcceptsNegativeAndEndBeforeStart()
    {
        // WPT startTime/endTime vectors construct with negative values and negative duration.
        var cue = new JsTextTrackCue(-1, 1, "text1");
        EqualDouble(-1.0, cue.Model.StartTime);
        var negative = new JsTextTrackCue(1, -10, "Sausage?");
        EqualDouble(-10.0, negative.Model.EndTime);
        Equal("text1", cue.Model.Text);
        Equal("", cue.Model.Id);
        True(!cue.Model.PauseOnExit);
        True(cue.Model.Track is null);
    }

    [Test]
    public static void CueConstructor_RejectsNaNAndInfinities()
    {
        ThrowsTypeError(() => new JsTextTrackCue(double.NaN, 1, "x"));
        ThrowsTypeError(() => new JsTextTrackCue(double.PositiveInfinity, 1, "x"));
        ThrowsTypeError(() => new JsTextTrackCue(double.NegativeInfinity, 1, "x"));
        ThrowsTypeError(() => new JsTextTrackCue(0, double.NaN, "x"));
        ThrowsTypeError(() => new JsTextTrackCue(0, double.NegativeInfinity, "x"));
        // +Infinity endTime is the unbounded cue and is accepted.
        var unbounded = new JsTextTrackCue(0, double.PositiveInfinity, "x");
        True(double.IsPositiveInfinity(unbounded.Model.EndTime));
    }

    private static void ThrowsTypeError(Action action)
    {
        try
        {
            action();
            throw new Exception("Expected a TypeError but nothing was thrown");
        }
        catch (Exception ex) when (ex.Message.Contains("not a valid time"))
        {
            // expected
        }
    }

    private static void EqualDouble(double expected, double actual)
    {
        if (Math.Abs(expected - actual) > 1e-9)
            throw new Exception($"Expected {expected} but got {actual}");
    }
}
