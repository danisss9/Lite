using Lite;
using Lite.QuickJs;
using Lite.Scripting;
using Lite.Scripting.Dom;
using Lite.Scripting.Runtime;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Pins the cross-agent patch requests S3 applied in batch 5
/// (rulings-batch-s3-5.md): S6's S6-P3 fetch shim (TypeError rejections + response.headers
/// shape), S5's PR-S5-4 Selection interface global (parents-table registration half), and
/// S5's PR-S5-6 DOMException shape preservation across the cross-realm rehome.
///
/// Both ways per the truth rules: each pin carries the pre-fix measurement in the rulings
/// record — the fetch rejection was a plain Error, the Selection global was undefined, and
/// the cross-realm rehome invented code=0 / relabeled the constructor DOMException on a
/// native TypeError.</summary>
public static class Html5BatchS3Batch5Tests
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

    // ---- S6-P3: fetch shim — TypeError rejections + response.headers (Fetch §4.5) ----

    [Test]
    public static void Fetch_RejectionIsTypeError()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            globalThis.__rej = null;
            fetch('data:;;base64,,,').then(null, function (e) {
              globalThis.__rej = (e.constructor === TypeError) + '|' + e.name;
            });
            """);
        True(WaitFor(() => engine.HasPendingTasks), "fetch should enqueue its callback");
        engine.DrainTree();
        True(WaitFor(() => Eval(engine, "String(__rej)") != "null"), "rejection should be captured");
        engine.DrainTree();
        Equal("true|TypeError", Eval(engine, "__rej"));
    }

    [Test]
    public static void Fetch_ResponseExposesHeadersShape()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            globalThis.__resp = null;
            fetch('data:text/plain,hello').then(function (r) {
              globalThis.__resp = [
                typeof r.headers.get,
                typeof r.headers.has,
                String(r.headers.get('content-type')),
                String(r.headers.get('x-other')),
                String(r.headers.has('content-type')),
              ].join('|');
              return r.text();
            }).then(function (t) { globalThis.__body = t; });
            """);
        True(WaitFor(() => engine.HasPendingTasks), "fetch should enqueue its callback");
        engine.DrainTree();
        True(WaitFor(() => Eval(engine, "String(__resp)") != "null"), "response should be captured");
        engine.DrainTree();
        // The native FetchResult carries no contentType on this tree (S6's blob:/data:
        // native batch owns that field), so the minimal Headers shape reads null/false —
        // the shape and the null-degradation are what this pin holds.
        Equal("function|function|null|null|false", Eval(engine, "__resp"));
        Equal("hello", Eval(engine, "__body"));
    }

    // ---- PR-S5-4: Selection interface global (parents-table registration half) ----

    [Test]
    public static void Selection_GlobalExistsWithIllegalConstructor()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            var out = [typeof Selection];
            try { new Selection(); out.push('no-throw'); }
            catch (e) { out.push(e.constructor === TypeError ? 'TypeError' : 'other:' + e.name); }
            out.push(typeof Selection.prototype === 'object' ? 'proto-object' : 'proto-missing');
            out.push(Selection.prototype.constructor === Selection ? 'ctor-identity' : 'ctor-mismatch');
            globalThis.out = out.join('|');
            """);
        Equal("function|TypeError|proto-object|ctor-identity", Eval(engine, "out"));
    }

    [Test]
    public static void Selection_GetSelectionBrandsToInterfacePrototype()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            var sel = getSelection();
            globalThis.out = [
              String(sel instanceof Selection),
              String(Object.getPrototypeOf(sel) === Selection.prototype),
              Object.prototype.toString.call(sel),
            ].join('|');
            """);
        Equal("true|true|[object Selection]", Eval(engine, "out"));
    }

    // ---- PR-S2-2a: window.captureEvents / releaseEvents obsolete no-ops (REC ch. 11) ----

    [Test]
    public static void Window_CaptureReleaseEventsAreCallableNoOps()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            globalThis.out = [
              typeof window.captureEvents,
              typeof window.releaseEvents,
              String(window.captureEvents()),
              String(window.releaseEvents()),
              String(window.captureEvents(null)),
            ].join('|');
            """);
        // nothing.html asserts assert_equals(window.captureEvents(), undefined) — the
        // methods must exist and return undefined; pre-fix they were undefined globals
        // ("not a function").
        Equal("function|function|undefined|undefined|undefined", Eval(engine, "out"));
    }

    // ---- PR-S5-6: error shape preservation (same-realm + cross-realm rehome) ----

    [Test]
    public static void DomException_SameRealmShapePreserved()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            var out = [];
            try { atob('!!!invalid!!!'); out.push('no-throw'); }
            catch (e) {
              out.push('name=' + e.name);
              out.push('code=' + e.code);
              out.push('ctor=' + (e.constructor === DOMException ? 'DOMException' : 'other'));
            }
            globalThis.out = out.join('|');
            """);
        Equal("name=InvalidCharacterError|code=5|ctor=DOMException", Eval(engine, "out"));
    }

    [Test]
    public static void NativeError_CrossRealmRehomePreservesShape()
    {
        // The parent realm invokes a child-engine host method (iframe contentDocument)
        // that throws a NATIVE TypeError built in the child realm. The rehome must
        // preserve the source shape: no invented code property, constructor re-resolved
        // by name to this realm's TypeError — not relabeled DOMException with code=0.
        var engine = Parsed("<!doctype html><body><iframe srcdoc=\"<!doctype html><body><p>hi</p></body>\"></iframe></body></html>");
        Run(engine, """
            var out = [];
            var cd = document.querySelector('iframe').contentDocument;
            try { cd.dispatchEvent(); out.push('no-throw'); }
            catch (e) {
              out.push('name=' + e.name);
              out.push('code=' + e.code);
              out.push('ctor=' + (e.constructor === TypeError ? 'TypeError'
                : e.constructor === DOMException ? 'DOMException' : 'other'));
              out.push('keys=' + Object.keys(e).sort().join(','));
            }
            globalThis.out = out.join('|');
            """);
        Equal("name=TypeError|code=undefined|ctor=TypeError|keys=constructor,message,name", Eval(engine, "out"));
    }

    [Test]
    public static void DomException_CrossRealmRehomePreservesCode()
    {
        // Preservation case: a Dom-factory error (InvalidStateError, code 11) built in the
        // child realm must keep name/code/constructor through the rehome.
        var engine = Parsed("<!doctype html><body><iframe srcdoc=\"<!doctype html><body><p>hi</p></body>\"></iframe></body></html>");
        Run(engine, """
            var out = [];
            var cd = document.querySelector('iframe').contentDocument;
            var ev = cd.createEvent('Event');   // uninitialized: no initEvent call
            try { cd.dispatchEvent(ev); out.push('no-throw'); }
            catch (e) {
              out.push('name=' + e.name);
              out.push('code=' + e.code);
              out.push('ctor=' + (e.constructor === DOMException ? 'DOMException' : 'other'));
            }
            globalThis.out = out.join('|');
            """);
        Equal("name=InvalidStateError|code=11|ctor=DOMException", Eval(engine, "out"));
    }
}
