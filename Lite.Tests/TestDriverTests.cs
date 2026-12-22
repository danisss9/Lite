using Lite;
using Lite.Models;
using Lite.Platform;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Headless input injection over BrowserWindow's real pipeline — the same
/// OnMouseDown/OnMouseUp/SendKey/OnChar callbacks the native window hosts drive, exposed
/// through the TestDriverBridge host function. Each test asserts an observable effect
/// (trusted events, focus, value text), so a silently no-op injection fails here rather
/// than passing conformance tests vacuously.</summary>
public static class TestDriverTests
{
    private static JsEngine Load(string html)
    {
        var page = Parser.ParseChildPage(html, isSrcdoc: true, "http://driver.test/", 500, 300);
        var window = new BrowserWindow("http://driver.test/");
        var engine = window.RunHeadless(new HeadlessHost(), page);
        TestDriverBridge.Register(engine!, window);
        return engine!;
    }

    /// <summary>Drives one bridge operation from JS exactly like the vendor script does:
    /// the payload is a JSON object literal, stringified at runtime into the host call.</summary>
    private static void Drive(JsEngine engine, string opJson) =>
        engine.Execute($"__lite_testdriver(JSON.stringify({opJson}))");

    /// <summary>Clicks an element by id through the bridge, centering the gesture with the
    /// same geometry the vendor script computes.</summary>
    private static void ClickById(JsEngine engine, string id) => engine.Execute($$"""
        var r = document.getElementById({{id}}).getBoundingClientRect();
        __lite_testdriver(JSON.stringify({op: "click", x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2)}));
        """);

    [Test]
    public static void Click_DispatchesTrustedPointerAndClickEvents()
    {
        var engine = Load("<button id='b'>go</button>");
        engine.Execute("""
            window.got = [];
            var b = document.getElementById('b');
            ['pointerdown', 'mousedown', 'pointerup', 'mouseup', 'click'].forEach(function (t) {
              b.addEventListener(t, function (e) { got.push(t + ':' + e.isTrusted); });
            });
            """);
        ClickById(engine, "'b'");
        engine.DrainTree();
        Equal("pointerdown:true,mousedown:true,pointerup:true,mouseup:true,click:true",
            engine.RawEngine.GetValue("got").ToString());
    }

    [Test]
    public static void Click_FocusesTextInputAndKeyOpsType()
    {
        var engine = Load("<input id='t' value=''>");
        engine.Execute("""
            window.keys = [];
            var t = document.getElementById('t');
            t.addEventListener('keydown', function (e) { keys.push('down:' + e.key); });
            t.addEventListener('input', function () { keys.push('input'); });
            """);
        ClickById(engine, "'t'");
        Drive(engine, """{"op":"key","kind":"down","key":"h"}""");
        Drive(engine, """{"op":"char","ch":104}""");
        Drive(engine, """{"op":"key","kind":"up","key":"h"}""");
        Drive(engine, """{"op":"char","ch":105}""");
        engine.DrainTree();
        var state = engine.RawEngine.Evaluate(
            "document.activeElement.id + '|' + document.getElementById('t').value + '|' + keys.join(',')").ToString();
        // one keydown + one input event per typed character (h, i)
        Equal("t|hi|down:h,input,input", state);
    }

    [Test]
    public static void ElementsFromPoint_ResolvesDeepestElementFirst()
    {
        var engine = Load("<div id='outer' style='padding:40px'><span id='inner'>x</span></div>");
        engine.Execute("""
            var r = document.getElementById('inner').getBoundingClientRect();
            var chain = document.elementsFromPoint(r.left + r.width / 2, r.top + r.height / 2);
            globalThis.__hit = chain.length >= 2 && chain[0].id === 'inner' && chain[1].id === 'outer'
              ? 'yes' : 'no:' + chain.map(function (e) { return e.id || e.tagName; }).join(',');
            """);
        Equal("yes", engine.RawEngine.GetValue("__hit").ToString());
    }

    [Test]
    public static void Keypress_FiresBetweenKeydownAndTextInput()
    {
        var engine = Load("<input id='t' value=''>");
        engine.Execute("""
            window.keys = [];
            var t = document.getElementById('t');
            t.addEventListener('keydown', function (e) { keys.push('down:' + e.key); });
            t.addEventListener('keypress', function (e) { keys.push('press:' + e.key + ':' + e.charCode + ':' + e.isTrusted); });
            t.addEventListener('input', function () { keys.push('input'); });
            """);
        ClickById(engine, "'t'");
        Drive(engine, """{"op":"key","kind":"down","key":"h"}""");
        Drive(engine, """{"op":"char","ch":104}""");
        Drive(engine, """{"op":"key","kind":"up","key":"h"}""");
        engine.DrainTree();
        // UI Events §9.3.1 order: keydown → keypress (charCode = the character) → text input.
        Equal("down:h,press:h:104:true,input", engine.RawEngine.Evaluate("keys.join(',')").ToString());
    }

    [Test]
    public static void SendKeys_PuaTab_MovesFocusAndReportsTabKey()
    {
        var engine = Load("<button id='b1' style='width:60px;height:24px'>one</button><button id='b2' style='width:60px;height:24px'>two</button>");
        engine.Execute("""
            window.seen = [];
            var b1 = document.getElementById('b1');
            b1.addEventListener('keydown', function (e) { seen.push(e.key + ':' + e.keyCode + ':' + e.code); });
            b1.focus();
            """);
        // WebDriver key code \uE004 (Tab) — must translate to key "Tab", keyCode 9, and run
        // Tab's default action: sequential focus navigation.
        Drive(engine, """{"op":"key","kind":"down","key":"\uE004"}""");
        Drive(engine, """{"op":"key","kind":"up","key":"\uE004"}""");
        engine.DrainTree();
        Equal("b2|Tab:9:Tab", engine.RawEngine.Evaluate(
            "document.activeElement.id + '|' + seen.join(',')").ToString());

        // A cancelled keydown suppresses the default action — focus stays put.
        engine.Execute("""
            document.getElementById('b2').addEventListener('keydown', function (e) {
              if (e.key === 'Tab') e.preventDefault();
            });
            """);
        Drive(engine, """{"op":"key","kind":"down","key":"\uE004"}""");
        Drive(engine, """{"op":"key","kind":"up","key":"\uE004"}""");
        engine.DrainTree();
        Equal("b2", engine.RawEngine.Evaluate("document.activeElement.id").ToString());
    }

    [Test]
    public static void SendKeys_ShiftTab_MovesFocusBackward()
    {
        var engine = Load("<button id='b1' style='width:60px;height:24px'>one</button><button id='b2' style='width:60px;height:24px'>two</button><button id='b3' style='width:60px;height:24px'>three</button>");
        engine.Execute("""
            window.seen = [];
            var b2 = document.getElementById('b2');
            b2.addEventListener('keydown', function (e) { seen.push(e.key + ':' + e.shiftKey); });
            b2.focus();
            """);
        Drive(engine, """{"op":"key","kind":"down","key":"\uE008"}"""); // Shift down
        Drive(engine, """{"op":"key","kind":"down","key":"\uE004"}"""); // Tab down
        Drive(engine, """{"op":"key","kind":"up","key":"\uE004"}""");
        Drive(engine, """{"op":"key","kind":"up","key":"\uE008"}"""); // Shift up
        engine.DrainTree();
        // The bridge delivers one key at a time; held-modifier state makes Shift+Tab go back.
        Equal("b1|Shift:true,Tab:true", engine.RawEngine.Evaluate(
            "document.activeElement.id + '|' + seen.join(',')").ToString());
    }

    [Test]
    public static void OnChar_RefusesWebDriverKeyCodes()
    {
        var engine = Load("<input id='t' value=''>");
        engine.Execute("""
            window.inputs = 0;
            var t = document.getElementById('t');
            t.addEventListener('input', function () { inputs++; });
            t.focus();
            """);
        Drive(engine, """{"op":"char","ch":57348}"""); // \uE004 — a key code, not text
        engine.DrainTree();
        Equal("|0", engine.RawEngine.Evaluate(
            "document.getElementById('t').value + '|' + inputs").ToString());
        Drive(engine, """{"op":"char","ch":104}"""); // ordinary text still inserts
        engine.DrainTree();
        Equal("h|1", engine.RawEngine.Evaluate(
            "document.getElementById('t').value + '|' + inputs").ToString());
    }

    [Test]
    public static void DocumentState_WindowFocused_DefaultsTrue()
    {
        var engine = Load("<p>hi</p>");
        True(engine.DocumentState.WindowFocused, "headless single window is always focused");
    }

    [Test]
    public static void DocumentBaseUrl_FollowsDynamicBaseHref()
    {
        var engine = Load("<p>x</p>");
        Equal("http://driver.test/", engine.DocumentBaseUrl);
        // A dynamically inserted <base href> takes effect on the next read (HTML §4.2.3).
        engine.Execute("""
            window.__b = document.createElement('base');
            __b.setAttribute('href', 'http://example.org/foo/');
            document.head.appendChild(__b);
            """);
        Equal("http://example.org/foo/", engine.DocumentBaseUrl);
        // A relative href resolves against the document address (the fallback base URL).
        engine.Execute("__b.setAttribute('href', 'bar/');");
        Equal("http://driver.test/bar/", engine.DocumentBaseUrl);
        // Removing the element restores the construction-time base URL.
        engine.Execute("document.head.removeChild(__b);");
        Equal("http://driver.test/", engine.DocumentBaseUrl);
    }
}
