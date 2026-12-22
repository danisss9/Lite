using Lite;
using Lite.QuickJs;
using Lite.Scripting;
using Lite.Scripting.Dom;
using Lite.Scripting.Runtime;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Pins the P1 prototype-placement fix of rulings-batch-s3-7.md: frames, innerWidth,
/// innerHeight, scrollX, scrollY, pageXOffset, pageYOffset moved from own getter-only
/// globalThis accessors (JsEngine.cs) to Window.prototype accessors installed by JsEngine's
/// static-ctor OnCreated subscription — the same pattern as S4's window.closed fix (69b7c5fc).
///
/// The collision class: an own getter-only accessor cannot be shadowed by a top-level
/// `var <name>` declaration — the sloppy-mode assignment silently no-ops and reads keep
/// returning the getter (the DomTests dialog P1). A prototype accessor is shadowed by global
/// var/function declarations exactly as in real browsers (globalThis -> Window.prototype
/// chain, lite/window-properties.js).
///
/// Both ways: pre-fix (own-accessor) measurements were captured by reverting JsEngine.cs only
/// on the committed tree — placement reads invert (own true / prototype false) and the
/// var-shadowing script silently no-ops (reads keep returning the live getter values);
/// see rulings-batch-s3-7.md for the recorded pre-fix run.</summary>
public static class Html5BatchS3Batch7Tests
{
    private static JsEngine Parsed(string html)
    {
        var engine = Parser.ParseChildPage(html, isSrcdoc: true, "http://test/", 800, 600).Engine!;
        JsEngine.Instance = engine;
        return engine;
    }

    private static void Run(JsEngine engine, string js) => engine.RawEngine.Execute(js);
    private static string Eval(JsEngine engine, string expr) => engine.RawEngine.Evaluate(expr).ToString() ?? "";

    [Test]
    public static void WindowPrototypeAccessors_LiveOnPrototypeNotOwnGlobal()
    {
        // Placement pin: all seven must be own properties of Window.prototype and NOT own
        // properties of globalThis. Pre-fix this reads the exact inverse.
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            var names = ['frames','innerWidth','innerHeight','scrollX','scrollY','pageXOffset','pageYOffset'];
            var out = [];
            for (var i = 0; i < names.length; i++) {
              var n = names[i];
              out.push(n + ':' +
                (Object.prototype.hasOwnProperty.call(Window.prototype, n) ? 'proto' : 'noproto') + '/' +
                (Object.prototype.hasOwnProperty.call(globalThis, n) ? 'own' : 'noown'));
            }
            globalThis.out = out.join('|');
            """);
        Equal(
            "frames:proto/noown|innerWidth:proto/noown|innerHeight:proto/noown|scrollX:proto/noown|scrollY:proto/noown|pageXOffset:proto/noown|pageYOffset:proto/noown",
            Eval(engine, "out"));
    }

    [Test]
    public static void WindowPrototypeAccessors_StillAnswerReads()
    {
        // Preservation pin: with no shadowing declaration in the script, the prototype
        // getters answer exactly what the own accessors answered pre-fix (viewport 800x600,
        // headless scroll offsets 0, frames a host object).
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            globalThis.out = [
              String(window.innerWidth), String(window.innerHeight),
              String(window.scrollX), String(window.scrollY),
              String(window.pageXOffset), String(window.pageYOffset),
              typeof window.frames,
              String(window.innerWidth === innerWidth && window.scrollY === scrollY)
            ].join('|');
            """);
        Equal("800|600|0|0|0|0|object|true", Eval(engine, "out"));
    }

    [Test]
    public static void WindowPrototypeAccessors_VarDeclarationShadows()
    {
        // The P1 pin: a top-level `var <name>` declaration must shadow the prototype
        // accessor exactly as in real browsers — the assignment must NOT silently no-op.
        // Pre-fix (own getter-only accessor) every assignment below was ignored and the
        // reads kept returning the live getter values (800 / 0 / host object).
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            var innerWidth = 'shadow-w';
            var scrollX = 'shadow-x';
            var frames = 'shadow-f';
            globalThis.out = [
              String(innerWidth), String(window.innerWidth),
              String(scrollX), String(window.scrollX),
              String(frames), String(window.frames),
              String(typeof innerHeight), String(window.innerHeight)
            ].join('|');
            """);
        // innerHeight was NOT declared in this script: no own property exists for it, so
        // the prototype getter still answers 600 through both read paths.
        Equal("shadow-w|shadow-w|shadow-x|shadow-x|shadow-f|shadow-f|number|600", Eval(engine, "out"));
    }

    [Test]
    public static void WindowPrototypeAccessors_FunctionDeclarationShadows()
    {
        // Global function declarations create own properties too and must shadow the
        // prototype accessor (same browser semantics as var).
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            function pageYOffset() { return 'fn'; }
            globalThis.out = String(window.pageYOffset()) + '|' + String(pageYOffset === window.pageYOffset);
            """);
        Equal("fn|true", Eval(engine, "out"));
    }

    [Test]
    public static void WindowPrototypeAccessors_FramesStillProjectsIframes()
    {
        // Preservation pin: the frames getter still projects the child browsing contexts
        // (index- and name-keyed) after the move to Window.prototype.
        var engine = Parsed("<!doctype html><iframe name=childWin srcdoc=\"<p>hi</p>\"></iframe>");
        Run(engine, """
            globalThis.out = [
              String(!!window.frames[0]),
              String(!!window.frames['childWin']),
              String(window.frames[0] === window.frames['childWin'])
            ].join('|');
            """);
        Equal("true|true|true", Eval(engine, "out"));
    }
}
