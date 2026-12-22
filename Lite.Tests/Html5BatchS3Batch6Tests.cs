using Lite;
using Lite.QuickJs;
using Lite.Scripting;
using Lite.Scripting.Dom;
using Lite.Scripting.Runtime;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Pins the S8 entry-point diffs S3 applied in batch 6 (rulings-batch-s3-6.md):
/// s8-b1-jsEngine-constructors (TextTrackCue/TrackEvent globals, text-track interface
/// prototypes, HTMLTrackElement readyState statics), s8-b4-path2d-global (Path2D global,
/// ruled 2014-target), and the AMENDED s8-b2-canvas-globals (HTMLCanvasElement width/height
/// forwarder only). Per the integrator's §6 ruling as refined by S2's rulings-batch-s2-3.md:
/// the ImageData INTERFACE (prototype row, branding) is 2014-target and pinned PRESENT as an
/// illegal-constructor global; only the constructor registration is post-target and pinned
/// ABSENT. The 7/7 imagedata.html green measured with the unamended diff was retracted as
/// false evidence (rulings-batch-s3-6.md R3 amendment).
///
/// Both ways: the pre-fix measurements (globals undefined — ReferenceError on construct)
/// were captured on the merged tree by reverting JsEngine.cs only (see rulings doc);
/// wrapper branding (instanceof) is NOT pinned here — it awaits S2's webidl-typemap
/// companion diffs (dependency flagged in the rulings).</summary>
public static class Html5BatchS3Batch6Tests
{
    private static JsEngine Parsed(string html)
    {
        var engine = Parser.ParseChildPage(html, isSrcdoc: true, "http://test/", 800, 600).Engine!;
        JsEngine.Instance = engine;
        return engine;
    }

    private static void Run(JsEngine engine, string js) => engine.RawEngine.Execute(js);
    private static string Eval(JsEngine engine, string expr) => engine.RawEngine.Evaluate(expr).ToString() ?? "";

    private static bool WaitFor(Func<bool> cond, int timeoutMs = 5000)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (cond()) return true;
            System.Threading.Thread.Sleep(5);
        }
        return cond();
    }

    // ---- s8-b1: text track constructors and interfaces ----

    [Test]
    public static void TextTrackCue_ConstructsPerRec()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            var out = [];
            try {
              var cue = new TextTrackCue(0, 5, 'hi');
              out.push('start=' + cue.startTime, 'end=' + cue.endTime, 'text=' + cue.text);
            } catch (e) { out.push('throw:' + e.name); }
            globalThis.out = out.join('|');
            """);
        Equal("start=0|end=5|text=hi", Eval(engine, "out"));
    }

    [Test]
    public static void TextTrackCue_TimeValidationThrowsTypeError()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            var out = [];
            try { new TextTrackCue(NaN, 5, 'x'); out.push('no-throw'); }
            catch (e) { out.push(e.constructor === TypeError ? 'TypeError' : 'other:' + e.name); }
            try { new TextTrackCue(0, Infinity, 'x'); out.push('posinf-ok'); }
            catch (e) { out.push('posinf:' + e.name); }
            globalThis.out = out.join('|');
            """);
        // REC validation vectors: NaN startTime throws TypeError; +Infinity endTime is
        // the one accepted infinity (S8's ValidateTime allowPositiveInfinity for endTime).
        Equal("TypeError|posinf-ok", Eval(engine, "out"));
    }

    [Test]
    public static void TextTrackInterfaces_GlobalShape()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            var out = [
              typeof TextTrackCue, typeof TextTrack, typeof TextTrackList, typeof TextTrackCueList,
              typeof TrackEvent,
              String(TextTrackCue.prototype.constructor === TextTrackCue),
              String(Object.getPrototypeOf(TrackEvent.prototype) === Event.prototype),
              String(Object.getPrototypeOf(TextTrackCue.prototype) === EventTarget.prototype),
            ].join('|');
            try { new TextTrackCueList(); out += '|cueList-constructs'; }
            catch (e) { out += '|' + (e.constructor === TypeError ? 'cueList-IllegalCtor-TypeError' : 'cueList-other'); }
            globalThis.out = out;
            """);
        Equal("function|function|function|function|function|true|true|true|cueList-IllegalCtor-TypeError",
            Eval(engine, "out"));
    }

    [Test]
    public static void HTMLTrackElement_ReadyStateStatics()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            globalThis.out = [
              HTMLTrackElement.NONE, HTMLTrackElement.LOADING, HTMLTrackElement.LOADED, HTMLTrackElement.ERROR,
              HTMLTrackElement.prototype.NONE, HTMLTrackElement.prototype.ERROR,
            ].join('|');
            """);
        Equal("0|1|2|3|0|3", Eval(engine, "out"));
    }

    [Test]
    public static void TrackEvent_ConstructsWithTrackInit()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            var out = [];
            try {
              var ev = new TrackEvent('addtrack');
              out.push('type=' + ev.type, 'ctor=' + (ev.constructor === TrackEvent ? 'TrackEvent' : 'other'));
            } catch (e) { out.push('throw:' + e.name); }
            globalThis.out = out.join('|');
            """);
        // Constructibility carries S8's recorded uncertainty (rulings-batch-s3-6.md R2) —
        // this pin holds the applied state; the revert path is the single SetValue line.
        Equal("type=addtrack|ctor=TrackEvent", Eval(engine, "out"));
    }

    // ---- S6-P3 headers half, end-to-end now that S6's native contentType merged ----

    [Test]
    public static void Fetch_BlobUrlExposesContentTypeThroughShimHeaders()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            globalThis.__ct = 'pending';
            var blob = new Blob(['hello'], { type: 'text/plain' });
            var url = URL.createObjectURL(blob);
            fetch(url).then(function (r) {
              globalThis.__ct = String(r.headers.get('content-type')) + '|' +
                String(r.headers.has('content-type')) + '|' + String(r.headers.get('x-other'));
            });
            """);
        True(WaitFor(() => engine.HasPendingTasks), "blob fetch should enqueue its callback");
        engine.DrainTree();
        True(WaitFor(() => Eval(engine, "__ct") != "pending"), "blob fetch should resolve");
        engine.DrainTree();
        // S6's native FetchResult.contentType (JsFetch.cs, merged in Window 1) flows through
        // the S6-P3 shim headers shape; non-content-type names still read null.
        Equal("text/plain|true|null", Eval(engine, "__ct"));
    }

    // ---- s8-b2: canvas script globals ----

    // ---- S6-P4: fetch(Request) blob-reference routing (shim half; native half is S6's) ----

    [Test]
    public static void Fetch_RequestInputRejectsAsyncNeverSyncThrow()
    {
        // Supersedes the batch-6 interim pin (Fetch_RequestInputDegradesToTypeErrorRejection).
        // That pin documented the PRE-completion state — its own comment: "When S6's batch-4
        // native half lands, the same call routes through __getBlobRef/__nativeFetchWithBlob
        // and succeeds". Batch 8 completed S6-P4 (rulings-batch-s3-8.md R1/R1b): the shim now
        // recovers a Request's URL from the projected `url` member (Requests stringify as
        // "[object Request]", so the old '[object Object]' gate never fired) and routes the
        // captured blob through __getBlobRef + the 4th __nativeFetch argument. A data: Request
        // therefore SUCCEEDS (pinned in Html5BatchS3Batch8Tests.Fetch_NonBlobRequestUnchanged);
        // what this pin preserves is the original intent — a Request input whose URL genuinely
        // fails still rejects ASYNCHRONOUSLY with a TypeError, never a synchronous throw.
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            globalThis.__rej = 'pending';
            globalThis.__sync = 'no-sync-throw';
            try {
              var req = new Request('http://www1.127.0.0.1:9/resource');
              fetch(req).then(null, function (e) {
                globalThis.__rej = (e.constructor === TypeError) + '|' + e.name;
              });
            } catch (e) { globalThis.__sync = 'sync-throw:' + e.name; }
            """);
        True(WaitFor(() => engine.HasPendingTasks), "fetch should enqueue its callback");
        engine.DrainTree();
        True(WaitFor(() => Eval(engine, "__rej") != "pending"), "rejection should be captured");
        engine.DrainTree();
        Equal("no-sync-throw", Eval(engine, "__sync"));
        Equal("true|TypeError", Eval(engine, "__rej"));
    }

    // ---- s8-b2/b4 amendment, refined: ImageData INTERFACE is 2014-target, constructor is not ----

    [Test]
    public static void ImageData_InterfacePresentConstructorAbsent()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            var out = [typeof ImageData, typeof ImageData.prototype];
            try { new ImageData(1, 1); out.push('constructs'); }
            catch (e) { out.push(e.constructor === TypeError ? 'TypeError' : e.name); }
            out.push(Object.prototype.toString.call(ImageData.prototype));
            globalThis.out = out.join('|');
            """);
        // Integrator §6 ruling 2026-12-22, refined per S2's rulings-batch-s2-3.md item 5:
        // the ImageData INTERFACE (prototype, branding) is 2014-target (§4.11.4.2 —
        // createImageData()/getImageData() return ImageData instances); only the global
        // CONSTRUCTOR is post-target and stays unregistered, so the bootstrap's
        // illegal-constructor global is the correct shape. The createImageData() path
        // itself is an unimplemented engine gap in S8/S2 custody (flagged in the rulings).
        Equal("function|object|TypeError|[object ImageData]", Eval(engine, "out"));
    }

    [Test]
    public static void Path2D_ConstructsAndDraws()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            var out = [];
            try {
              var p = new Path2D();
              p.moveTo(0, 0); p.lineTo(10, 10); p.closePath();
              out.push('constructed', typeof p.rect === 'function' ? 'rect-fn' : 'rect-missing');
            } catch (e) { out.push('throw:' + e.name); }
            globalThis.out = out.join('|');
            """);
        Equal("constructed|rect-fn", Eval(engine, "out"));
    }

    [Test]
    public static void CanvasGlobals_InterfacePrototypeShape()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            globalThis.out = [
              typeof Path2D, typeof ImageData,
              String(Path2D.prototype.constructor === Path2D),
              String(ImageData.prototype.constructor === ImageData),
            ].join('|');
            """);
        // Path2D global + prototype adoption live (s8-b4-path2d-global); ImageData present
        // as interface-only (illegal-constructor global + prototype, constructor post-target).
        // instanceof/String-branding of constructed wrappers awaits S2's s8-b2-webidl-typemap
        // companion and is deliberately not pinned here.
        Equal("function|function|true|true", Eval(engine, "out"));
    }
}
