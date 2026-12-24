using Lite;
using Lite.Layout;
using Lite.Models;
using Lite.Rendering;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Item 1 — live DOM: innerHTML parse/serialize, StyleResolver, mutation methods.</summary>
public static class DomTests
{
    [Test]
    public static void OffsetLeft_MeasuresAgainstTheOffsetParentPaddingEdge()
    {
        // inline-static-position-001 / adjacent-to-relpos-inline-*: offsetParent is the nearest
        // non-static ancestor (CSSOM View §10) — a relative-positioned inline included — and
        // offsetLeft/offsetTop measure the border edge against that parent's PADDING edge, the
        // browsers' interoperable reading. The absolute span after 5×10px glyphs in a div at
        // body margin 8 with a 1px border reads offsetLeft 50 (not the page-absolute 59) and
        // offsetParent is the relpos div, whose style the check-layout scripts inspect.
        //
        // Self-contained font provisioning: the expectation reads Ahem's 1em squares, and this
        // test previously relied on an earlier class's PERSISTENT Ahem registration — in
        // isolation the fallback font measures "12345" at ~5.5px a digit and the test read
        // 27.49 instead of 50 (S3's batch-2 flag; ruled a test order-dependency, not an engine
        // bug: with Ahem registered the engine reads exactly 50,0,d). Register Ahem here, the
        // way AbsPosContainingBlockTests.LayoutAhem does.
        var repoRoot = Directory.GetCurrentDirectory();
        while (repoRoot is not null && !File.Exists(Path.Combine(repoRoot, "Lite.sln")))
            repoRoot = Directory.GetParent(repoRoot)?.FullName;
        FontRegistry.RegisterFile(Path.Combine(repoRoot!, "Lite.Conformance", "vendor", "wpt", "fonts", "Ahem.ttf"));

        const string html = """
            <!doctype html><style>body{margin:8px}</style>
            <div id="d" style="position:relative; border:1px solid blue; font:10px Ahem, monospace">
              12345<span id="a" style="position:absolute">span</span>
            </div>
            <script>
            var a = document.getElementById('a');
            window.out = [a.offsetLeft, a.offsetTop, a.offsetParent.id];
            </script>
            """;
        var engine = Parser.ParseChildPage(html, true, "http://offset.test/", 800, 600).Engine!;
        Equal("50,0,d", engine.RawEngine.Evaluate("out.join(',')").ToString());
    }

    [Test]
    public static void Details_ParsedDocumentsKeepSeparateNotificationQueues()
    {
        const string html = """
            <!doctype html><details open></details><details open></details>
            <template><details open></details></template>
            <script>
            var order = [];
            var items = document.querySelectorAll('details');
            items[0].addEventListener('toggle', function() { order.push('first'); });
            items[1].addEventListener('toggle', function() { order.push('second'); });
            items[0].open = false;
            </script>
            """;
        var first = Parser.ParseChildPage(html, true, "http://first.test/", 800, 600).Engine!;
        var second = Parser.ParseChildPage(html, true, "http://second.test/", 800, 600).Engine!;
        Equal("", first.RawEngine.Evaluate("order.join(',')").ToString());
        Equal("", second.RawEngine.Evaluate("order.join(',')").ToString());
        first.DrainTasks();
        Equal("second,first", first.RawEngine.Evaluate("order.join(',')").ToString());
        Equal("", second.RawEngine.Evaluate("order.join(',')").ToString());
        second.DrainTasks();
        Equal("second,first", second.RawEngine.Evaluate("order.join(',')").ToString());
    }

    [Test]
    public static void Details_ParsedFragmentQueuesOnOwningEngineAndCoalesces()
    {
        var (_, _, engine) = NewPage();
        engine.RawEngine.Execute("""
            var host = document.createElement('div');
            host.innerHTML = '<details open><summary>S</summary></details><details></details>';
            var parsed = host.firstChild;
            var events = [];
            parsed.addEventListener('toggle', function(e) {
                events.push(e.target === parsed && e.isTrusted && !e.bubbles && !e.cancelable);
            });
            host.lastChild.addEventListener('toggle', function() { events.push('closed'); });
            """);
        // A second realm must not steal the disconnected fragment's queued event.
        var (_, _, other) = NewPage();
        other.DrainTasks();
        Equal(0, Convert.ToInt32(engine.RawEngine.Evaluate("events.length").ToObject()));
        engine.EnqueueMacrotask(() => engine.RawEngine.Execute("events.push('between');"));
        engine.RawEngine.Execute("parsed.open = false;");
        engine.DrainTasks();
        Equal("between,true", engine.RawEngine.Evaluate("events.join(',')").ToString());
    }

    [Test]
    public static void Details_ToggleCoalescesAttributeAndPropertyChanges()
    {
        var (_, _, engine) = NewPage();
        engine.RawEngine.Execute("""
            var details = document.createElement('details'); document.body.appendChild(details);
            globalThis.toggles = 0;
            details.addEventListener('toggle', function() { toggles++; });
            details.open = true; details.removeAttribute('open'); details.toggleAttribute('open');
            """);
        Equal(0, Convert.ToInt32(engine.RawEngine.GetValue("toggles").ToObject()));
        engine.DrainTasks();
        Equal(1, Convert.ToInt32(engine.RawEngine.GetValue("toggles").ToObject()));
        engine.RawEngine.Execute("details.setAttribute('open', 'already-open');");
        engine.DrainTasks();
        Equal(1, Convert.ToInt32(engine.RawEngine.GetValue("toggles").ToObject()));
    }

    [Test]
    public static void Details_ToggleCoalescingKeepsTheLatestTaskPosition()
    {
        var (_, _, engine) = NewPage();
        engine.RawEngine.Execute("""
            var details = document.createElement('details');
            document.body.appendChild(details);
            globalThis.order = [];
            details.addEventListener('toggle', function() { order.push('toggle'); });
            details.open = true;
            """);
        engine.EnqueueMacrotask(() => engine.RawEngine.Execute("order.push('between');"));
        engine.RawEngine.Execute("details.open = false;");
        engine.DrainTasks();
        Equal("between,toggle", engine.RawEngine.Evaluate("order.join(',')").ToString());
    }

    [Test]
    public static void Details_ToggleQueuedByAParserScriptKeepsItsTaskPosition()
    {
        // HTML 5.0 §4.11.1: the toggle task is queued when 'open' changes. The pass after the
        // parse used to queue it again for a <details> a parser-inserted script had opened, which
        // cancelled the first task and moved the event behind everything queued since: a 20 ms
        // timeout that expired before the parse ended ran first (lite/html5/details-toggle.html).
        // A message posted right after the change stands in for that timeout, without the clock.
        const string html = """
            <!doctype html><body><details id="parsed"></details>
            <script>
            var order = [];
            function log(name) { return function () { order.push(name); }; }
            window.addEventListener('message', function (e) { order.push(e.data); });
            var created = document.createElement('details');
            document.body.appendChild(created);
            created.addEventListener('toggle', log('created'));
            created.open = true;
            var parsed = document.getElementById('parsed');
            parsed.addEventListener('toggle', log('parsed'));
            parsed.setAttribute('open', '');
            window.postMessage('message', '*');
            </script>
            <script>order.push('script');</script>
            """;
        var engine = Parser.ParseChildPage(html, true, "http://details-order.test/", 800, 600).Engine!;
        for (var turn = 0; turn < 3; turn++) engine.DrainTasks();
        Equal("script,created,parsed,message", engine.RawEngine.Evaluate("order.join(',')").ToString());
    }

    [Test]
    public static void EventHandlerAttribute_ReceivesEventParameterAndElementThis()
    {
        // HTML 8.1.5.1: the attribute value is a function body whose formal parameter is named
        // "event" and whose this is the element. Running it as a bare script left `event`
        // undeclared, so the handler threw a ReferenceError onto window.onerror instead.
        const string html = """
            <!doctype html><body><div id="d"></div>
            <script>
            var log = [];
            var errors = [];
            window.addEventListener('error', function (e) { errors.push(String(e.message)); });
            var d = document.getElementById('d');
            d.setAttribute('onclick', 'event.preventDefault(); log.push(event.type, this.tagName, event.defaultPrevented);');
            var evt = new Event('click', { cancelable: true });
            var notCanceled = d.dispatchEvent(evt);
            </script>
            """;
        var engine = Parser.ParseChildPage(html, true, "http://handler.test/", 800, 600).Engine!;
        Equal("click,DIV,true", engine.RawEngine.Evaluate("log.join(',')").ToString());
        Equal("", engine.RawEngine.Evaluate("errors.join(',')").ToString());
        Equal("false", engine.RawEngine.Evaluate("String(notCanceled)").ToString());
    }

    /// <summary>Builds a minimal HTML/BODY LayoutNode tree and a JsEngine over it.</summary>
    private static (LayoutNode root, LayoutNode body, JsEngine engine) NewPage()
    {
        var sample = Parser.ParseFragment("<span></span>")[0];
        var style = sample.Style;
        var root = new LayoutNode(null, "HTML", "", style);
        var body = new LayoutNode(null, "BODY", "", style);
        root.AddChild(body);
        var engine = JsEngine.Create(root, documentState: new DocumentState(Parser.Document, "http://test/", "http://test/", new List<Parser.CssRule>()));
        return (root, body, engine);
    }

    [Test]
    public static void MethodCall_ExtraArgumentsRunClosestOverload()
    {
        // Google's reCAPTCHA client calls appendChild(node, reference); browsers ignore
        // trailing arguments beyond a WebIDL operation's declared ones, so the call must run.
        var (_, body, engine) = NewPage();
        engine.Execute("""
            var parent = document.createElement('div');
            var child = document.createElement('span');
            parent.appendChild(child, 'ignored');
            document.body.appendChild(parent, 'ignored');
            var marked = document.createElement('div');
            marked.className = 'keep';
            globalThis.results = [parent.children.length, marked.classList.contains('keep', 'ignored'), !marked.classList.contains('gone', 'ignored')];
            """);
        Equal("1,true,true", engine.RawEngine.Evaluate("results.join(',')").ToString());
        var div = body.Children.First(c => c.TagName == "DIV");
        Equal("SPAN", div.Children.Single().TagName);
    }

    [Test]
    public static void MethodCall_TooFewArgumentsStillThrows()
    {
        var (_, _, engine) = NewPage();
        engine.Execute("var el = document.createElement('div'); try { el.appendChild(); } catch (e) { globalThis.thrown = e.message; }");
        Contains("appendChild accepts 0 arguments", engine.RawEngine.Evaluate("thrown").ToString());
    }

    [Test]
    public static void ParseFragment_BuildsElementTree()
    {
        var nodes = Parser.ParseFragment("<div class=\"a\"><p>hello</p><p>world</p></div>");
        Equal(1, nodes.Count);
        Equal("DIV", nodes[0].TagName);
        Equal("a", nodes[0].Attributes.GetValueOrDefault("class"));
        Equal(2, nodes[0].Children.Count);
        Equal("P", nodes[0].Children[0].TagName);
    }

    [Test]
    public static void Serialize_RoundTripsBasicMarkup()
    {
        var nodes = Parser.ParseFragment("<div id=\"x\"><p>hi</p></div>");
        var html = HtmlSerializer.SerializeOuter(nodes[0]);
        Contains("<div", html);
        Contains("id=\"x\"", html);
        Contains("<p>hi</p>", html);
        Contains("</div>", html);
    }

    [Test]
    public static void Serialize_VoidElementsHaveNoClosingTag()
    {
        var nodes = Parser.ParseFragment("<div><br><img src=\"a.png\"></div>");
        var html = HtmlSerializer.SerializeOuter(nodes[0]);
        Contains("<br>", html);
        Contains("<img", html);
        True(!html.Contains("</br>"), "void <br> must not have a closing tag");
        True(!html.Contains("</img>"), "void <img> must not have a closing tag");
    }

    [Test]
    public static void InnerHTML_SetterParsesChildren()
    {
        var (_, body, engine) = NewPage();
        engine.Execute("document.body.innerHTML = '<p class=\"x\">hi <strong>bold</strong></p>';");
        Equal(1, body.Children.Count);
        Equal("P", body.Children[0].TagName);
        var p = body.Children[0];
        // text node "hi " + <strong>
        True(p.Children.Any(c => c.TagName == "STRONG"), "expected a <strong> child");
    }

    [Test]
    public static void InnerHTML_GetterSerializes()
    {
        var (_, body, engine) = NewPage();
        engine.Execute("document.body.innerHTML = '<span>abc</span>';");
        engine.Execute("var __out = document.body.innerHTML;");
        var outVal = engine.RawEngine.GetValue("__out").ToString();
        Contains("<span>abc</span>", outVal);
    }

    [Test]
    public static void StyleResolver_AppliesStylesheetRuleToCreatedElement()
    {
        var (_, body, engine) = NewPage();
        ((List<Parser.CssRule>)engine.DocumentState.StyleRules).Add(new Parser.CssRule(".badge", Parser.ComputeSpecificity(".badge"), 0,
            new Dictionary<string, string> { { "color", "red" } }, new HashSet<string>()));
        try
        {
            engine.Execute("var d = document.createElement('div'); d.className = 'badge'; document.body.appendChild(d);");
            var div = body.Children.First(c => c.TagName == "DIV");
            Equal("red", div.StyleOverrides.GetValueOrDefault("color"));
        }
        finally
        {
            ((List<Parser.CssRule>)engine.DocumentState.StyleRules).RemoveAll(r => r.Selector == ".badge");
        }
    }

    [Test]
    public static void StyleResolver_DoesNotClobberInlineStyle()
    {
        var (_, body, engine) = NewPage();
        ((List<Parser.CssRule>)engine.DocumentState.StyleRules).Add(new Parser.CssRule(".badge", Parser.ComputeSpecificity(".badge"), 0,
            new Dictionary<string, string> { { "color", "red" } }, new HashSet<string>()));
        try
        {
            engine.Execute("var d = document.createElement('div'); d.className = 'badge'; d.style.color = 'green'; document.body.appendChild(d);");
            var div = body.Children.First(c => c.TagName == "DIV");
            Equal("green", div.StyleOverrides.GetValueOrDefault("color"));
        }
        finally
        {
            ((List<Parser.CssRule>)engine.DocumentState.StyleRules).RemoveAll(r => r.Selector == ".badge");
        }
    }

    [Test]
    public static void InsertAdjacentHTML_BeforeEndAppends()
    {
        var (_, body, engine) = NewPage();
        engine.Execute("document.body.innerHTML = '<ul></ul>';");
        engine.Execute("document.body.firstElementChild.insertAdjacentHTML('beforeend', '<li>one</li><li>two</li>');");
        var ul = body.Children.First(c => c.TagName == "UL");
        Equal(2, ul.Children.Count(c => c.TagName == "LI"));
    }

    [Test]
    public static void Remove_DetachesElement()
    {
        var (_, body, engine) = NewPage();
        engine.Execute("document.body.innerHTML = '<p id=\"gone\">x</p>';");
        engine.Execute("document.getElementById('gone').remove();");
        True(!body.Children.Any(c => c.TagName == "P"), "removed element should be gone");
    }

    [Test]
    public static void WrapperIdentity_SameNodeYieldsSameWrapper()
    {
        // A DOM node must always surface as the SAME JS object so === and assert_equals(node, node)
        // work (a real WPT/JS expectation that the per-call wrapper construction used to break).
        var (_, _, engine) = NewPage();
        engine.Execute("document.body.innerHTML = '<p id=\"x\">hi</p>';");
        engine.Execute(@"
            var a = document.getElementById('x');
            var b = document.getElementById('x');
            var idSame = (a === b);
            var parentSame = (a.parentElement === document.body);
            var childSame = (document.body.children[0] === a);");
        True(engine.RawEngine.GetValue("idSame").ToObject() is true, "getElementById must return the same wrapper for the same node");
        True(engine.RawEngine.GetValue("parentSame").ToObject() is true, "parentElement must be identity-equal to document.body");
        True(engine.RawEngine.GetValue("childSame").ToObject() is true, "children[] must be identity-equal to getElementById");
    }

    [Test]
    public static void DetailsOpen_ReflectsAndFiresToggle()
    {
        var (_, _, engine) = NewPage();
        engine.Execute("document.body.innerHTML = '<details><summary>S</summary><p>body</p></details>';");
        engine.Execute(@"
            var d = document.querySelector('details');
            var initial = d.open;
            var fired = 0;
            d.addEventListener('toggle', function () { fired++; });
            d.open = true;
            var afterOpen = d.open;
            var hasAttr = d.hasAttribute('open');");
        engine.DrainTasks(); // toggle is delivered on a macrotask
        True(engine.RawEngine.GetValue("initial").ToObject() is false, "details.open should start false");
        True(engine.RawEngine.GetValue("afterOpen").ToObject() is true, "details.open should be true after setting");
        True(engine.RawEngine.GetValue("hasAttr").ToObject() is true, "setting open should add the open attribute");
        True(System.Convert.ToInt32(engine.RawEngine.GetValue("fired").ToObject()) == 1, "toggle event should fire once on change");
    }

    [Test]
    public static void Dialog_ShowCloseAndReturnValue()
    {
        var (_, _, engine) = NewPage();
        engine.Execute("document.body.innerHTML = '<dialog><p>hi</p></dialog>';");
        engine.Execute(@"
            var dlg = document.querySelector('dialog');
            var open0 = dlg.open;
            dlg.show();
            var open1 = dlg.open;
            // P1 fix (rulings-batch-15 record): the counter was named `closed`, which
            // collides with the spec-required window.closed live getter (HTML §6.1, added
            // by S4 batch 12 b2933391 and merged in Integration Window 1) — a getter-only
            // global, so `var closed = 0` / `closed++` silently no-oped in sloppy mode and
            // the assert read the window getter instead of the counter. Renamed to
            // closeCount; window.closed itself is correct behavior and stays.
            var closeCount = 0;
            dlg.addEventListener('close', function () { closeCount++; });
            dlg.close('accepted');
            var open2 = dlg.open;
            var rv = dlg.returnValue;");
        engine.DrainTasks(); // close event delivered on a macrotask
        True(engine.RawEngine.GetValue("open0").ToObject() is false, "dialog starts closed");
        True(engine.RawEngine.GetValue("open1").ToObject() is true, "show() opens the dialog");
        True(engine.RawEngine.GetValue("open2").ToObject() is false, "close() closes the dialog");
        True((string?)engine.RawEngine.GetValue("rv").ToObject() == "accepted", "close(v) sets returnValue");
        True(System.Convert.ToInt32(engine.RawEngine.GetValue("closeCount").ToObject()) == 1, "close() fires a close event");
    }

    [Test]
    public static void Template_ContentIsInertFragment()
    {
        var (_, _, engine) = NewPage();
        engine.Execute("document.body.innerHTML = '<template id=\"t\"><p class=\"x\">hi</p><span>yo</span></template>';");
        engine.Execute(@"
            var t = document.getElementById('t');
            var ownChildren = t.children.length;        // template's own children are empty
            var frag = t.content;
            var fragType = frag.nodeType;               // 11 = DOCUMENT_FRAGMENT_NODE
            var fragChildren = frag.children.length;
            var pText = frag.querySelector('.x').textContent;
            var bodyText = document.body.textContent;   // template content must not render");
        True(System.Convert.ToInt32(engine.RawEngine.GetValue("ownChildren").ToObject()) == 0,
            "a <template>'s own children are empty (content lives in the fragment)");
        True(System.Convert.ToInt32(engine.RawEngine.GetValue("fragType").ToObject()) == 11,
            "template.content is a DocumentFragment (nodeType 11)");
        True(System.Convert.ToInt32(engine.RawEngine.GetValue("fragChildren").ToObject()) == 2,
            "template.content holds the two parsed children");
        True((string?)engine.RawEngine.GetValue("pText").ToObject() == "hi",
            "querySelector inside template.content works");
        True(!((string?)engine.RawEngine.GetValue("bodyText").ToObject() ?? "").Contains("hi"),
            "template content must not appear in the rendered document");
    }

    [Test]
    public static void Meta_ContentReflectsTheAttribute()
    {
        // testharness.js picks its 60 s harness timeout from meta.content === "long"; a null
        // content held every <meta name=timeout content=long> WPT page to 10 s.
        var (_, _, engine) = NewPage();
        engine.Execute(@"
            var m = document.createElement('meta');
            m.setAttribute('content', 'long');
            var read = m.content;
            m.content = 'short';
            var written = m.getAttribute('content');
            var empty = document.createElement('meta').content;
            var divContent = document.createElement('div').content;");
        True((string?)engine.RawEngine.GetValue("read").ToObject() == "long", "meta.content reads the attribute");
        True((string?)engine.RawEngine.GetValue("written").ToObject() == "short", "meta.content writes the attribute");
        True((string?)engine.RawEngine.GetValue("empty").ToObject() == "", "an absent content attribute reads as \"\"");
        True(engine.RawEngine.GetValue("divContent").ToObject() is null, "non-meta, non-template elements have no content");
    }

    [Test]
    public static void Picture_SelectsMatchingSourceForImg()
    {
        var (_, _, engine) = NewPage();
        // Picture 1: first source is skipped (non-image type), second matches → wins.
        // Picture 2: only source never matches → falls back to the <img>'s own src.
        engine.Execute(@"
            document.body.innerHTML =
                '<picture>' +
                  '<source srcset=""bad.png"" type=""application/json"">' +
                  '<source srcset=""large.png"" media=""(min-width: 1px)"">' +
                  '<img src=""fallback.png"">' +
                '</picture>' +
                '<picture>' +
                  '<source srcset=""none.png"" media=""(max-width: 1px)"">' +
                  '<img src=""fb2.png"">' +
                '</picture>';
            var imgs = document.querySelectorAll('img');
            var chosen = imgs[0].currentSrc;
            var chosenSrc = imgs[0].src;
            var fallback = imgs[1].currentSrc;
            var original = imgs[0].getAttribute('src');");
        Equal("http://test/large.png", (string?)engine.RawEngine.GetValue("chosen").ToObject());
        Equal("http://test/fallback.png", (string?)engine.RawEngine.GetValue("chosenSrc").ToObject());
        Equal("http://test/fb2.png", (string?)engine.RawEngine.GetValue("fallback").ToObject());
        Equal("fallback.png", (string?)engine.RawEngine.GetValue("original").ToObject());
    }

    private static object? Val(JsEngine e, string name) => e.RawEngine.GetValue(name).ToObject();

    [Test]
    public static void ResizeObserver_FiresInitialAndOnResize()
    {
        var (root, body, engine) = NewPage();
        body.StyleOverrides["display"] = "block";
        engine.Execute(@"
            var d = document.createElement('div');
            d.style.display = 'block'; d.style.width = '120px'; d.style.height = '30px';
            document.body.appendChild(d);
            globalThis.count = 0; globalThis.first = 0; globalThis.last = 0;
            var ro = new ResizeObserver(function (entries) {
                globalThis.count++;
                globalThis.last = entries[0].contentRect.width;
                if (globalThis.count === 1) globalThis.first = entries[0].contentRect.width;
            });
            ro.observe(d);
            globalThis.__d = d;");
        engine.DrainTasks();                               // initial observation
        engine.Execute("__d.style.width = '200px';");
        engine.DrainTasks();                               // size changed → re-deliver
        Equal(2, System.Convert.ToInt32(Val(engine, "count")));
        True(System.Math.Abs(System.Convert.ToDouble(Val(engine, "first")) - 120) < 1, "initial contentRect.width 120");
        True(System.Math.Abs(System.Convert.ToDouble(Val(engine, "last")) - 200) < 1, "resized contentRect.width 200");
    }

    [Test]
    public static void IntersectionObserver_ReportsViewportIntersection()
    {
        var (root, body, engine) = NewPage();
        body.StyleOverrides["display"] = "block";
        engine.Execute(@"
            var d = document.createElement('div');
            d.style.display = 'block'; d.style.width = '50px'; d.style.height = '50px';
            document.body.appendChild(d);
            globalThis.hits = 0; globalThis.intersecting = null; globalThis.ratio = -1;
            var io = new IntersectionObserver(function (entries) {
                globalThis.hits++;
                globalThis.intersecting = entries[0].isIntersecting;
                globalThis.ratio = entries[0].intersectionRatio;
            });
            io.observe(d);");
        engine.DrainTasks();
        True(System.Convert.ToInt32(Val(engine, "hits")) >= 1, "intersection callback should fire once");
        True(Val(engine, "intersecting") is true, "a 50x50 box at the top-left is intersecting the viewport");
        True(System.Math.Abs(System.Convert.ToDouble(Val(engine, "ratio")) - 1.0) < 0.01, "fully visible → ratio 1");
    }

    [Test]
    public static void WheelAndPointerEvents_ConstructWithProperties()
    {
        var (_, _, engine) = NewPage();
        engine.Execute(@"
            var w = new WheelEvent('wheel', { deltaY: 120, deltaX: 5 });
            var wType = w.type, wY = w.deltaY, wX = w.deltaX;
            var p = new PointerEvent('pointerdown', { pointerId: 7, pointerType: 'pen', isPrimary: true, clientX: 3 });
            var pType = p.type, pid = p.pointerId, pkind = p.pointerType, px = p.clientX;");
        Equal("wheel", (string?)Val(engine, "wType"));
        True(System.Math.Abs(System.Convert.ToDouble(Val(engine, "wY")) - 120) < 0.01, "deltaY round-trips");
        True(System.Math.Abs(System.Convert.ToDouble(Val(engine, "wX")) - 5) < 0.01, "deltaX round-trips");
        Equal("pointerdown", (string?)Val(engine, "pType"));
        Equal(7, System.Convert.ToInt32(Val(engine, "pid")));
        Equal("pen", (string?)Val(engine, "pkind"));
    }

    [Test]
    public static void Attr_ValueMutationIsObservableAndRecascades()
    {
        var (_, _, engine) = NewPage();
        engine.Execute(@"
            document.body.innerHTML = '<p id=""t"" class=""old"">hi</p>';
            var p = document.getElementById('t');
            var records = 0;
            var mo = new MutationObserver(function (recs) { records += recs.length; });
            mo.observe(p, { attributes: true });
            var attr = p.getAttributeNode('class');
            attr.value = 'fresh';
            var classNow = p.className;
            var attrNow = p.getAttribute('class');");
        engine.DrainTasks(); // mutation records delivered at the checkpoint
        Equal("fresh", (string?)Val(engine, "classNow"));
        Equal("fresh", (string?)Val(engine, "attrNow"));
        True(System.Convert.ToInt32(Val(engine, "records")) >= 1, "mutating Attr.value queues a MutationRecord");
    }

    [Test]
    public static void CreateAttribute_SetAttributeNode_RoundTrips()
    {
        var (_, _, engine) = NewPage();
        engine.Execute(@"
            var el = document.createElement('div');
            var a = document.createAttribute('data-x');
            a.value = '42';
            var detachedOwner = a.ownerElement;     // null while detached
            el.setAttributeNode(a);
            var got = el.getAttribute('data-x');
            el.attributes.removeNamedItem('data-x');
            var afterRemove = el.getAttribute('data-x');");
        Equal("42", (string?)Val(engine, "got"));
        True(Val(engine, "detachedOwner") is null, "a detached Attr has no ownerElement");
        True(Val(engine, "afterRemove") is null, "removeNamedItem deletes the attribute");
    }

    [Test]
    public static void EventTarget_Constructible_OnceAndPreventDefault()
    {
        var (_, _, engine) = NewPage();
        engine.Execute(@"
            var et = new EventTarget();
            var count = 0;
            et.addEventListener('x', function () { count++; }, { once: true });
            et.dispatchEvent(new Event('x'));
            et.dispatchEvent(new Event('x'));   // once-listener already removed

            var et2 = new EventTarget();
            et2.addEventListener('y', function (e) { e.preventDefault(); });
            var canceled = et2.dispatchEvent(new Event('y', { cancelable: true }));
            var notCanceled = et2.dispatchEvent(new Event('z', { cancelable: true }));");
        Equal(1, System.Convert.ToInt32(Val(engine, "count")));
        True(Val(engine, "canceled") is false, "dispatchEvent returns false when a listener calls preventDefault");
        True(Val(engine, "notCanceled") is true, "dispatchEvent returns true with no matching listener");
    }

    [Test]
    public static void CharacterData_AppendChild_ThrowsHierarchyRequestError()
    {
        var (_, _, engine) = NewPage();
        engine.Execute(@"
            var name = '', code = -1;
            try { document.createTextNode('a').appendChild(document.createComment('b')); }
            catch (e) { name = e.name; code = e.code; }");
        Equal("HierarchyRequestError", (string?)Val(engine, "name"));
        Equal(3, System.Convert.ToInt32(Val(engine, "code")));
    }

    [Test]
    public static void Event_LegacyInitAndReturnValue()
    {
        var (_, _, engine) = NewPage();
        engine.Execute(@"
            var e = document.createEvent('Event');
            e.initEvent('t', true, true);
            var rv0 = e.returnValue, trusted = e.isTrusted, src = e.srcElement;
            e.returnValue = false;               // legacy alias for preventDefault
            var dp = e.defaultPrevented;
            var ue = new UIEvent('resize');
            var ueType = ue.type;
            var mandatory = '';
            try { document.createEvent('Event').initEvent(); } catch (err) { mandatory = err.name; }");
        True(Val(engine, "rv0") is true, "returnValue defaults to true");
        True(Val(engine, "trusted") is false, "script-created events are untrusted");
        True(Val(engine, "src") is null, "srcElement is null before dispatch");
        True(Val(engine, "dp") is true, "returnValue = false cancels the event");
        Equal("resize", (string?)Val(engine, "ueType"));
        Equal("TypeError", (string?)Val(engine, "mandatory"));
    }

    [Test]
    public static void Event_ReentrantDispatch_ThrowsInvalidState()
    {
        var (_, _, engine) = NewPage();
        engine.Execute(@"
            var el = document.createElement('div');
            var reErr = '';
            var e = document.createEvent('Event');
            e.initEvent('re', true, true);
            el.addEventListener('re', function () {
                try { el.dispatchEvent(e); } catch (err) { reErr = err.name; }
            });
            el.dispatchEvent(e);");
        Equal("InvalidStateError", (string?)Val(engine, "reErr"));
    }

    [Test]
    public static void CommentText_ConstructibleGlobals()
    {
        var (_, _, engine) = NewPage();
        engine.Execute(@"
            var c = new Comment('hi');
            var t = new Text('there');
            var cType = c.nodeType, cData = c.data;
            var tType = t.nodeType, tData = t.data;
            var emptyData = new Comment().data;
            var noNew = '';
            try { Comment('x'); } catch (err) { noNew = err.constructor.name; }");
        Equal(8, System.Convert.ToInt32(Val(engine, "cType")));
        Equal("hi", (string?)Val(engine, "cData"));
        Equal(3, System.Convert.ToInt32(Val(engine, "tType")));
        Equal("there", (string?)Val(engine, "tData"));
        Equal("", (string?)Val(engine, "emptyData"));
        Equal("TypeError", (string?)Val(engine, "noNew"));
    }

    [Test]
    public static void CreateEvent_UninitializedAndUnknownAlias()
    {
        var (_, _, engine) = NewPage();
        engine.Execute(@"
            var e = document.createEvent('MouseEvents');
            var preType = e.type;
            var uninit = '';
            try { document.dispatchEvent(e); } catch (err) { uninit = err.name; }
            var unknown = '';
            try { document.createEvent('BogusEvent'); } catch (err) { unknown = err.name; }");
        Equal("", (string?)Val(engine, "preType"));
        Equal("InvalidStateError", (string?)Val(engine, "uninit"));
        Equal("NotSupportedError", (string?)Val(engine, "unknown"));
    }

    [Test]
    public static void Dispatch_ListenerRemovedMidDispatchDoesNotFire()
    {
        // DOM "inner invoke": the listener list is snapshotted per phase, but a listener removed
        // by an earlier listener must be skipped, and one added during dispatch must not run.
        var (_, _, engine) = NewPage();
        engine.Execute(@"
            var el = document.createElement('div');
            var calls = [];
            function l2() { calls.push('l2'); }
            function l3() { calls.push('l3'); }
            el.addEventListener('t', function () {
                calls.push('l1');
                el.removeEventListener('t', l2);
                el.addEventListener('t', l3);
            });
            el.addEventListener('t', l2);
            el.dispatchEvent(new Event('t'));
            var firstPass = calls.join(',');
            el.dispatchEvent(new Event('t'));
            var secondPass = calls.join(',');");
        Equal("l1", (string?)Val(engine, "firstPass"));
        Equal("l1,l1,l3", (string?)Val(engine, "secondPass"));
    }

    [Test]
    public static void InlineScript_RunsWhenWrappedInACdataSection()
    {
        // XHTML wraps inline scripts in <![CDATA[ ... ]]> to keep the markup well-formed XML.
        // Those characters are not JavaScript: left in place the script failed to parse on its
        // first token and nothing it defined ever existed.
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><script type=\"text/javascript\">//<![CDATA[\n" +
            "globalThis.__cdata = 42;\n//]]></script></head><body><p>x</p></body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        var engine = page.Engine!;
        True(Convert.ToInt32(engine.RawEngine.GetValue("__cdata").ToObject()) == 42,
            "a CDATA-wrapped inline script must run");
    }

    [Test]
    public static void ArbitraryAttributes_AreCapturedForSelectorsAndAttr()
    {
        // Only data-* and a per-tag whitelist used to reach the layout node, so an attribute
        // selector or attr() naming anything else saw nothing at all.
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>td:before { content: attr(abbr); }</style></head>" +
            "<body><table><tr><td id='c' abbr='PASS' axis='x'></td></tr></table></body></html>",
            isSrcdoc: true, "http://test/", 800, 600);

        var td = FindNodeByTag(page.Root, n => n.Id == "c")!;
        Equal("PASS", td.Attributes.GetValueOrDefault("abbr"));
        Equal("x", td.Attributes.GetValueOrDefault("axis"));
        var before = td.Children.FirstOrDefault(c => c.TagName == "#pseudo-before");
        True(before != null && before.DisplayText == "PASS",
            $"content: attr(abbr) should generate \"PASS\", got \"{before?.DisplayText}\"");
    }

    private static LayoutNode? FindNodeByTag(LayoutNode n, Func<LayoutNode, bool> pred) =>
        pred(n) ? n : n.Children.Select(c => FindNodeByTag(c, pred)).FirstOrDefault(r => r != null);
}
