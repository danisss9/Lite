using Lite;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Computed styles of script-built and restyled elements, and the flow-root keyword.</summary>
public static class DynamicStyleTests
{
    [Test]
    public static void Before_InsertsNextToABlockThatBrokeItsInline()
    {
        // block-in-inline-insert-019: once laid out, the block's box is no longer inside the span's,
        // and the inserted node went to the wrong parent and never showed.
        var page = Parser.ParseChildPage("<!DOCTYPE html><body><section><span id=s><div>1</div><div id=b>3</div></span></section></body>",
            isSrcdoc: true, "http://test/", 800, 600);
        page.Engine!.RawEngine.Execute("""
            document.body.offsetTop;
            const s = document.createElement('span'); s.textContent = '2';
            document.getElementById('b').before(s);
            const a = document.createElement('span'); a.textContent = '4';
            document.getElementById('b').after(a);
            """);
        Equal("1234", page.Engine.RawEngine.Evaluate("document.getElementById('s').textContent").ToString());
        BoxEngine.Layout(page.Root, 800, 600);
        var shown = new List<string>();
        void Walk(LayoutNode n) { if (n.DisplayText?.Trim() is { Length: > 0 } t && n.Box.BorderBox.Height > 0) shown.Add(t); foreach (var c in n.Children) Walk(c); }
        Walk(page.Root);
        Equal("1,2,3,4", string.Join(",", shown));
    }

    private static LayoutNode Layout(string html)
    {
        var page = Parser.ParseChildPage(html, isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        return page.Root;
    }

    private static LayoutNode? FindClass(LayoutNode node, string cls)
    {
        if (node.Attributes.GetValueOrDefault("class") == cls) return node;
        foreach (var c in node.Children)
            if (FindClass(c, cls) is { } found) return found;
        return null;
    }

    [Test]
    public static void LayeredBackground_WithAnOmittedComponent_Computes()
    {
        // line-height-201: the second layer ('red') has no size; computing the size list must
        // not throw, and the element keeps its other declarations.
        var root = Layout("<!DOCTYPE html><style>div{width:50px;height:100px;" +
            "background:url(x.png) 0 0 / 50px 100px no-repeat, red}</style><div id=\"d\">x</div>");
        LayoutNode? Find(LayoutNode n) => n.Id == "d" ? n : n.Children.Select(Find).FirstOrDefault(f => f is not null);
        var d = Find(root);
        True(d is not null && d.Box.BorderBox.Width == 50f, $"the div lays out at its declared width, got {d?.Box.BorderBox.Width}");
    }

    [Test]
    public static void FlowRoot_EstablishesABfcBesideAFloat()
    {
        var root = Layout("<!DOCTYPE html><style>body{margin:0} .f{float:left;width:7px;height:8px;margin:0 3px 0 2px}" +
            " .b{display:flow-root;height:15px}</style><div><div class=\"f\"></div><div class=\"b\"></div></div>");
        var bfc = FindClass(root, "b");
        True(bfc is not null, "bfc missing");
        True(Math.Abs(bfc!.Box.BorderBox.Left - 12f) < 0.01f, $"the BFC must start after the float's margin box (12), got {bfc.Box.BorderBox.Left}");
    }

    [Test]
    public static void ScriptBuiltElement_TakesTheRulesItsClassMatches()
    {
        // The element's computed style was taken at createElement (detached, no class): its
        // border and background stayed empty after the class was set and it was inserted.
        var root = Layout("<!DOCTYPE html><style>.x{border:3px solid blue;background:aqua;height:10px}</style>" +
            "<body onload=\"var d=document.createElement('div');d.className='x';document.body.appendChild(d)\"></body>");
        var x = FindClass(root, "x");
        True(x is not null, "created element missing");
        True(x!.GetBorderWidth().Top == 3f, $"border must apply, got {x.GetBorderWidth().Top}");
        True(x.GetBackgroundColor() == new SkiaSharp.SKColor(0, 255, 255), $"background must apply, got {x.GetBackgroundColor()}");
    }

    [Test]
    public static void ScriptBuiltBfc_NegativeMarginWrapsBelowFloat()
    {
        // floats-wrap-bfc-with-margin's shape, built by script exactly as the test does: the
        // class rules must reach the created elements and the inline 'margin-left' must feed
        // §10.3.3's prop-up, so the auto-width flow-root goes below the 14px float.
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            ".container{display:inline-block;width:30px;height:40px;border:1px solid gray}" +
            ".float{float:left;width:7px;height:8px;border:1px solid purple;margin:1px 3px 1px 2px}" +
            ".bfc{display:flow-root;height:15px;border:1px solid blue;background:aqua}</style>" +
            "<body onload=\"var c=document.createElement('div');c.className='container';" +
            "document.body.appendChild(c);" +
            "var f=document.createElement('div');f.className='float';c.appendChild(f);" +
            "var b=document.createElement('div');b.className='bfc';b.style['margin-left']='-17px';" +
            "c.appendChild(b);\"></body>");
        var bfc = FindClass(root, "bfc");
        True(bfc is not null, "bfc missing");
        True(bfc!.Box.BorderBox.Top >= 12f - 0.5f,
            $"the propped-up BFC goes below the float (12), got {bfc.Box.BorderBox.Top}");
        True(Math.Abs(bfc.Box.BorderBox.Width - 47f) < 0.5f,
            $"expected the §10.3.3 border box 30 - (-17) = 47, got {bfc.Box.BorderBox.Width}");
    }

    [Test]
    public static void ScriptStyleIndexer_ClearsTheGeneratedTestWaitState()
    {
        // The full floats-wrap-bfc-with-margin script (test and reference shapes): a thrown
        // exception in any style write leaves the html.reftest-wait class in place and the
        // runner reports a timeout.
        var root = Layout("<!DOCTYPE html><style>.g{width:500px}.c{display:inline-block;width:30px;height:40px}" +
            ".f{width:7px;height:8px}.b{display:flow-root;height:15px}</style>" +
            "<body onload=\"" +
            "const M=[-30,-20,-17,0,5,10,14];const S=['left','right'];const D=['ltr','rtl'];" +
            "function add(c,p){let e=document.createElement('div');if(c)e.classList.add(c);p.appendChild(e);return e}" +
            "for(let d of D)for(let f of S)for(let s of S){" +
            "let g=add('g',document.body);g.style.direction=d;let prop='margin-'+s;" +
            "for(let v of M){let c=add('c',g);let fl=add('f',c);fl.style.cssFloat=f;" +
            "let b=add('b',c);b.style[prop]=v+'px';" +
            "if(v<0){c.style.flexWrap='wrap';if((f=='right')!=(d=='rtl'))c.style.flexDirection='row-reverse';" +
            "b.style.width=(30-2-v)+'px';}}}" +
            "var m=document.createElement('div');m.id='done';document.body.appendChild(m);\"></body>");
        var done = FindTagOrId(root, "done");
        True(done is not null,
            "the script must reach its last statement (a style write threw or the loop never ended)");
    }

    internal static LayoutNode? FindTagOrId(LayoutNode node, string id)
    {
        if (node.Id == id) return node;
        foreach (var c in node.Children)
            if (FindTagOrId(c, id) is { } found) return found;
        return null;
    }

    private static LayoutNode? FindTag(LayoutNode node, string tag)
    {
        if (node.TagName == tag) return node;
        foreach (var c in node.Children)
            if (FindTag(c, tag) is { } found) return found;
        return null;
    }

    [Test]
    public static void MaxHeight_ClampsInlineBlocksFloatsAndCaptions()
    {
        // §10.7: 'height: 200px; max-height: 100px' is 100px tall on an inline-block
        // (max-height-applies-to-012), a float (018) and a table caption (015); a 100% child of
        // the clamped inline-block is 100px too (017).
        var root = Layout("<!DOCTYPE html><style>body{margin:0}" +
            ".c{height:200px;max-height:100px;width:50px}" +
            "#ib{display:inline-block} #f{float:left} #cap{display:table-caption}" +
            "#kid{display:inline-block;width:10px;height:100%}</style>" +
            "<div><span id=\"ib\" class=\"c\"><span id=\"kid\"></span></span></div>" +
            "<div id=\"f\" class=\"c\"></div>" +
            "<div style=\"display:table\"><div id=\"cap\" class=\"c\"></div><div style=\"display:table-row\"><div style=\"display:table-cell\">x</div></div></div>");
        LayoutNode? Find(LayoutNode n, string id) => n.Id == id ? n : n.Children.Select(c => Find(c, id)).FirstOrDefault(f => f is not null);
        foreach (var id in new[] { "ib", "f", "cap", "kid" })
        {
            var node = Find(root, id);
            True(node is not null && MathF.Abs(node.Box.ContentBox.Height - 100f) < 0.5f,
                $"#{id} is clamped to 100px, got {node?.Box.ContentBox.Height}");
        }
    }

    [Test]
    public static void LangAttributeChange_RecascadesTheRulesThatReadIt()
    {
        // CSS 2.1 §5.8.1: attribute selectors match the CURRENT attribute value, and §5.11.4
        // :lang() reads it too, so a scripted change must re-run the cascade. HTMLElement.lang
        // reflects the 'lang' attribute (HTML 5.1 §2.6.4); the IDL property was missing, so
        // root.lang = 'en-after' created an expando and html[lang] rules kept the old value
        // (background-root-103). A non-class attribute change re-cascaded nothing either.
        var root = Layout("<!DOCTYPE html><html lang=\"en-before\"><head><style>" +
            "html[lang=\"en-before\"] > body{background:red;color:yellow}" +
            "html[lang=\"en-after\"] > body{background:green;color:white}" +
            "p[lang=\"en-after\"]{font-weight:bold}</style></head>" +
            "<body onload=\"document.documentElement.lang='en-after';" +
            "document.getElementsByTagName('p')[0].setAttribute('lang','en-after')\">" +
            "<p lang=\"en-before\">x</p></body></html>");
        var html = FindTag(root, "HTML");
        var body = FindTag(root, "BODY");
        var p = FindTag(root, "P");
        True(html is not null && html.Attributes.GetValueOrDefault("lang") == "en-after",
            $"element.lang must reflect the lang attribute, got '{html?.Attributes.GetValueOrDefault("lang")}'");
        True(body is not null && body.GetBackgroundColor() == new SkiaSharp.SKColor(0, 128, 0),
            $"the body must re-cascade to the green rule, got {body?.GetBackgroundColor()}");
        True(p is not null && p.StyleOverrides.GetValueOrDefault("font-weight") == "bold",
            $"setAttribute must re-cascade p[lang] too, got '{p?.StyleOverrides.GetValueOrDefault("font-weight")}'");
    }

    [Test]
    public static void ClassChange_RecascadesSiblingsOfAClassAttributeSelector()
    {
        // CSS 2.1 §5.8 / §5.7: '[class=foo] + div' reads the class ATTRIBUTE, so a scripted
        // className change must re-cascade the following siblings the combinator reaches. Only
        // rules naming '.foo' were re-matched, so the siblings stayed red
        // (dynamic-sibling-combinator-001).
        var root = Layout("<!DOCTYPE html><html><head><style>" +
            "div{color:red} [class=foo] + div{color:green} [class=foo] + div + div{color:green}" +
            "</style></head><body onload=\"document.getElementById('t').className='foo'\">" +
            "<div id='t'></div><div id='a'>x</div><div id='b'>x</div></body></html>");
        foreach (var id in new[] { "a", "b" })
        {
            var node = FindTagOrId(root, id);
            var color = node?.StyleOverrides.GetValueOrDefault("color") ?? node?.Style.GetPropertyValueSafe("color");
            True(color == "rgba(0, 128, 0, 1)", $"#{id} must re-cascade green after the class change, got '{color}'");
        }
    }

    [Test]
    public static void ScriptedInheritedProperty_ReachesDescendantsThatDoNotDeclareIt()
    {
        // CSS 2.1 §6.2.1: a descendant inherits its parent's COMPUTED value, so a script's
        // `alter.style.letterSpacing = '7em'` reaches the text of the inner span as 112px
        // (7 x 16px, computed on #alter). The value sat in #alter's override channel only and
        // the span kept its parse-time 'normal' (letter-spacing-102). A descendant that
        // declares the property keeps its own value, and so does everything below it.
        var root = Layout("<!DOCTYPE html><html><head><style>#own{letter-spacing:3px;color:blue}</style></head>" +
            "<body onload=\"var a=document.getElementById('alter');a.style.letterSpacing='7em';a.style.color='green'\">" +
            "<span id='alter'><span id='inner'>ab</span><span id='own'><b id='deep'>cd</b></span></span></body></html>");
        var inner = FindTagOrId(root, "inner");
        var own = FindTagOrId(root, "own");
        var deep = FindTagOrId(root, "deep");
        True(inner is not null && MathF.Abs(inner.GetLetterSpacing(16f) - 112f) < 0.01f,
            $"the inner span inherits the computed 112px, got {inner?.GetLetterSpacing(16f)}");
        foreach (var text in inner!.Children.Where(c => c.TagName == "#text"))
            True(MathF.Abs(text.GetLetterSpacing(16f) - 112f) < 0.01f, $"its text inherits it too, got {text.GetLetterSpacing(16f)}");
        True(inner.GetColor() == new SkiaSharp.SKColor(0, 128, 0), $"color inherits as well, got {inner.GetColor()}");
        True(own is not null && MathF.Abs(own.GetLetterSpacing(16f) - 3f) < 0.01f,
            $"a span declaring its own letter-spacing keeps 3px, got {own?.GetLetterSpacing(16f)}");
        True(deep is not null && MathF.Abs(deep.GetLetterSpacing(16f) - 3f) < 0.01f && deep.GetColor() == new SkiaSharp.SKColor(0, 0, 255),
            $"and its descendants inherit 3px/blue from it, got {deep?.GetLetterSpacing(16f)} {deep?.GetColor()}");
    }

    [Test]
    public static void ScriptedProperty_ReachesAChildThatDeclaresInherit()
    {
        // CSS 2.1 §6.2.1: 'inherit' takes the parent's computed value, also for a property
        // that is not inherited by default. `#red { top: inherit }` kept the 'top' its parent
        // had at the first layout after `parent.style.top = '50px'` (dynamic-top-change-005).
        // A sibling that declares its own 'top' is untouched.
        var root = Layout("<!DOCTYPE html><html><head><style>span{position:relative}" +
            "#red{top:inherit;display:block} #fixed{top:7px;display:block}</style></head>" +
            "<body onload=\"document.body.offsetWidth;document.getElementById('parent').style.top='50px'\">" +
            "<span id='parent'><span id='red'></span><span id='fixed'></span></span></body></html>");
        var red = FindTagOrId(root, "red");
        var fixedTop = FindTagOrId(root, "fixed");
        True(red is not null && MathF.Abs(red.GetOffsetTop() - 50f) < 0.01f,
            $"the 'inherit' child takes the parent's new 50px, got {red?.GetOffsetTop()}");
        True(fixedTop is not null && MathF.Abs(fixedTop.GetOffsetTop() - 7f) < 0.01f,
            $"a child declaring its own 'top' keeps 7px, got {fixedTop?.GetOffsetTop()}");
    }

    private static void True(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    [Test]
    public static void ComputedFloat_ReportsNoneOutOfFlowAndResolvesInFlow()
    {
        // §9.7: when 'position' is 'absolute' or 'fixed', the used value of 'float' is 'none';
        // getComputedStyle reports used values, so it reads 'none' there and the resolved
        // cascade value in flow (computed-float-position-absolute, floats/inheritance: the
        // 'float'/'clear' IDL attributes exist, initial 'none', and neither inherits).
        var page = Parser.ParseChildPage(
            "<!doctype html><style>.abs{position:absolute;float:left} #inflow{float:left}</style>" +
            "<div id='abs' class='abs'></div><div style='display:none'><div id='hidden' class='abs'></div></div>" +
            "<div id='inflow'></div><div id='plain'></div>", true, "http://test/", 800, 600);
        Equal("none", page.Engine.RawEngine.Evaluate("getComputedStyle(document.getElementById('abs')).float").ToString());
        Equal("none", page.Engine.RawEngine.Evaluate("getComputedStyle(document.getElementById('hidden'))['float']").ToString());
        Equal("left", page.Engine.RawEngine.Evaluate("getComputedStyle(document.getElementById('inflow'))['float']").ToString());
        Equal("none", page.Engine.RawEngine.Evaluate("getComputedStyle(document.getElementById('plain')).cssFloat").ToString());
        True(page.Engine.RawEngine.Evaluate("'float' in getComputedStyle(document.getElementById('plain'))").ToString() == "true",
            "'float' is an IDL attribute of the computed style");
        // float/clear do not inherit: the container's value leaves the child at its initial.
        page.Engine.RawEngine.Execute("""
            var c = document.getElementById('plain');
            c.style.float = 'left';
            var target = document.createElement('div');
            c.appendChild(target);
            globalThis.out = [
              getComputedStyle(c).float,
              getComputedStyle(target).float,
              getComputedStyle(target).clear
            ];
            """);
        Equal("left,none,none", page.Engine.RawEngine.GetValue("out").ToString());
    }

    [Test]
    public static void StyleElementTextChange_RecascadesBeforeRebuildingQuotes()
    {
        // CSS 2.1 §6.4 / §12.3.2: replacing an existing <style> element's textContent must
        // re-collect rules and re-cascade elements before rebuilding ::before/::after boxes
        // so <q>'s quotes update (first-letter-dynamic-002).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style id='s'></style></head>" +
            "<body><q id='q2'>0</q></body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        page.Engine!.RawEngine.Execute("""
            document.getElementById('s').textContent = "#q2 { quotes: '<1>' '</1>'; }";
            """);
        LayoutNode? q2 = null;
        void Walk(LayoutNode n) { if (n.Id == "q2") q2 = n; foreach (var c in n.Children) Walk(c); }
        Walk(page.Root);
        True(q2 != null, "expected q#q2");
        var before = q2!.Children.FirstOrDefault(c => c.TagName == "#pseudo-before");
        var after = q2.Children.FirstOrDefault(c => c.TagName == "#pseudo-after");
        Equal("<1>", before?.DisplayText ?? "<null>");
        Equal("</1>", after?.DisplayText ?? "<null>");
    }

    /// <summary>Runs <paramref name="script"/> with <c>el</c> bound to #t and returns the page root
    /// laid out afterwards, with the script's last expression as text.</summary>
    internal static (LayoutNode Root, string Result) Scripted(string html, string script)
    {
        var page = Parser.ParseChildPage(html, isSrcdoc: true, "http://test/", 800, 600);
        var result = page.Engine!.RawEngine.Evaluate($"{{ const el = document.getElementById('t'); {script} }}").ToString();
        BoxEngine.Layout(page.Root, 800, 600);
        return (page.Root, result);
    }

    private static string InlineText(string style, string script) =>
        Scripted($"<!DOCTYPE html><body><div id=t style=\"{style}\"></div></body>", script).Result;

    [Test]
    public static void InlineStyle_KeepsTheAttributeAndTheDeclarationsInStep()
    {
        // CSSOM §6.6.1: a write updates the style attribute, and the attribute is the declaration block.
        Equal("color: red; width: 5px", InlineText("color:red", "el.style.width = '5px'; el.getAttribute('style')"));
        Equal("color: blue", InlineText("color:red;width:3px", "el.style.width = ''; el.style.color = 'blue'; el.style.cssText"));
        Equal("7px|", InlineText("width:3px;color:red", "el.setAttribute('style', 'width:7px'); el.style.width + '|' + el.style.color"));
        Equal("|", InlineText("width:3px", "el.removeAttribute('style'); el.style.width + '|' + el.style.cssText"));
        Equal("false", InlineText("width:3px", "el.removeAttribute('style'); el.style.color = ''; String(el.hasAttribute('style'))"));
        // A semicolon inside url() or a string does not end a declaration.
        Equal("url(data:image/png;base64,AA)", InlineText("", "el.style.cssText = 'background-image: url(data:image/png;base64,AA)'; el.style.backgroundImage"));
        // A value that would end the declaration, or carries a priority, is not a value.
        Equal("color: red", InlineText("color:red", "el.style.color = 'blue; width: 5px'; el.style.color = 'blue !important'; el.style.cssText"));
        Equal("color: red !important", InlineText("", "el.style.setProperty('color', 'red', 'important'); el.style.cssText"));
    }

    [Test]
    public static void InlineStyle_ReadsAndRemovesTheLonghandsOfAShorthand()
    {
        Equal("no-repeat|green", InlineText("background:url(x.png) 1px 2px no-repeat green",
            "el.style.getPropertyValue('background-repeat') + '|' + el.style.backgroundColor"));
        Equal("green||", InlineText("background-image:url(x.png)",
            "el.style.background = 'green'; el.style.backgroundColor + '|' + (el.style.getPropertyValue('background-image') === 'none' ? '' : 'image') + '|'"));
        Equal("1px||3px", InlineText("margin:1px 2px 3px",
            "el.style.marginRight = ''; el.style.marginTop + '|' + el.style.marginRight + '|' + el.style.marginBottom"));
        Equal("", InlineText("margin-left:1px;margin-top:2px", "el.style.margin = ''; el.style.cssText"));
        // The last declaration wins, in the order of the block.
        Equal("blue", InlineText("background-color:red;background:green;background-color:blue", "el.style.backgroundColor"));
        Equal("green", InlineText("background-color:red;background:green", "el.style.backgroundColor"));
        // A rule's value is not an inline declaration.
        Equal("", Scripted("<!DOCTYPE html><style>.a{color:red;background:blue}</style><body><div id=t></div></body>",
            "el.className = 'a'; el.style.color + el.style.background + el.style.cssText").Result);
    }

    [Test]
    public static void RemovedInlineDeclaration_FallsBackToTheCascade()
    {
        // The value underneath is the rule's, the hint's, the parent's or the default sheet's; not
        // always the initial one.
        const string sheet = "<!DOCTYPE html><style>body{margin:0;font:20px/1 Ahem;color:green}.w{width:70px}</style><body>";
        LayoutNode Box(string html, string script) => FindTagOrId(Scripted(sheet + html, script).Root, "t")!;
        void Width(float expected, string html, string script)
        {
            var width = Box(html, script).Box.BorderBox.Width;
            True(MathF.Abs(width - expected) < 0.01f, $"{html} {script}: expected {expected}, got {width}");
        }
        Width(70f, "<div id=t class=w style='width:20px'></div>", "el.style.width = ''");
        Width(800f, "<div id=t style='width:20px'></div>", "el.style.width = ''");
        Width(800f, "<div id=t style='display:none'></div>", "el.style.display = ''");
        Width(800f, "<div id=t style='display:inline-block'></div>", "el.removeAttribute('style')");
        Width(50f, "<table id=t width=50 cellspacing=0 style='width:20px'><tr><td></table>", "el.style.width = ''");
        Width(50f, "<img id=t src='x.png' width=50 height=5 style='width:20px'>", "el.style.width = ''");
        Width(800f, "<div id=t style='border:3px solid;width:10px'></div>", "el.style.border = ''; el.style.width = ''");
        Width(30f, "<div id=t style='padding:5px;width:20px;border:3px solid'></div>", "el.style.border = ''");
        Width(40f, "<div><span id=t style='font-size:50px'>ab</span></div>", "el.style.fontSize = ''");
        Width(40f, "<div><span id=t style='font:50px Ahem'>ab</span></div>", "el.style.font = ''");
        True(Box("<div id=t style='color:red'>x</div>", "el.style.color = ''").GetColor() == new SkiaSharp.SKColor(0, 128, 0),
            "the parent's color is inherited again");
        True(Box("<div style='color:red' id=p><div id=t>x</div></div>", "document.getElementById('p').style.color = ''")
            .GetColor() == new SkiaSharp.SKColor(0, 128, 0), "and by the descendants too");
        True(Box("<div id=t style='color:red'><b id=u>x</b></div>", "el.setAttribute('style', 'color:blue')")
            .Children[0].GetColor() == SkiaSharp.SKColors.Blue, "a new attribute's color is inherited");
    }

    [Test]
    public static void MovedElement_TakesTheStyleOfItsNewPlace()
    {
        // §6.4 and §6.2: rules and inherited values depend on the ancestors the element has now.
        const string sheet = "<!DOCTYPE html><style>body{margin:0;color:black} #a{color:red;font-size:10px;letter-spacing:3px} " +
            "#b{color:blue;font-size:30px} #a p{width:20px;text-transform:uppercase;border:1px solid;background:red} #b p{width:70px;padding-left:5px} " +
            ".own{color:lime;font-size:2em}</style><body><div id=a><p id=t>x<b id=u>y</b><i id=v class=own style='width:9px'>z</i></p><p id=w>w</p></div><div id=b></div></body>";
        const string expected = "70|5|Transparent|none|0|blue|30|30|lime|60";
        string Describe(LayoutNode root)
        {
            LayoutNode Id(string id) => FindTagOrId(root, id)!;
            var (t, u, v) = (Id("t"), Id("u"), Id("v"));
            string Name(SkiaSharp.SKColor c) => c == SkiaSharp.SKColors.Blue ? "blue" : c == SkiaSharp.SKColors.Lime ? "lime" : c == SkiaSharp.SKColors.Transparent ? "Transparent" : c.ToString();
            return string.Join("|", t.Box.ContentBox.Width, t.GetPadding().Left, Name(t.GetBackgroundColor()), t.GetTextTransform().ToString().ToLowerInvariant(),
                u.GetLetterSpacing(), Name(u.GetColor()), t.GetFontSize(), u.GetFontSize(), Name(v.GetColor()), v.GetFontSize());
        }
        foreach (var move in new[]
        {
            "b.appendChild(el)", "b.insertBefore(el, null)", "b.append(el)", "b.prepend(el)", "b.insertAdjacentElement('beforeend', el)",
            "b.innerHTML = '<s></s>'; b.replaceChild(el, b.firstChild)", "b.innerHTML = '<s></s>'; b.firstChild.replaceWith(el)",
            "b.innerHTML = '<s></s>'; b.firstChild.before(el)", "el.remove(); b.appendChild(el)", "el.parentNode.removeChild(el); b.appendChild(el)",
            "const f = document.createDocumentFragment(); f.appendChild(el); b.appendChild(f)",
            "const d = document.createElement('div'); d.appendChild(el); b.appendChild(d)",
        })
        {
            string got;
            try { got = Describe(Scripted(sheet, "const b = document.getElementById('b'); " + move).Root); }
            catch (Exception e) { got = e.Message; }
            True(got == expected, $"{move}: expected {expected}, got {got}");
        }
        // An element that was parsed while detached.
        Equal(expected, Describe(Scripted(sheet, "const d = document.createElement('div'); d.innerHTML = el.outerHTML; el.remove(); document.getElementById('b').appendChild(d)").Root));
        // A move within the parent keeps the style, but not what a selector reads from the order.
        var root = Scripted("<!DOCTYPE html><style>p{color:blue} p:first-child{color:red}</style><body><div><p id=t>x</p><p>y</p></div></body>", "el.parentNode.appendChild(el)").Root;
        True(FindTagOrId(root, "t")!.GetColor() == SkiaSharp.SKColors.Blue, "no longer the first child");
    }

    [Test]
    public static void MovedElement_KeepsItsInlineStyleAndHints()
    {
        const string html = "<!DOCTYPE html><style>#b *{color:lime}</style><body><div id=a><table id=t width=50 cellspacing=0 style='color:red'><tr><td id=c bgcolor=blue>x</table></div><div id=b></div></body>";
        var root = Scripted(html, "document.getElementById('b').appendChild(el)").Root;
        var (t, c) = (FindTagOrId(root, "t")!, FindTagOrId(root, "c")!);
        True(t.GetColor() == SkiaSharp.SKColors.Red, $"the inline colour stays, got {t.GetColor()}");
        True(MathF.Abs(t.Box.BorderBox.Width - 50) < 0.01f, $"the width attribute stays, got {t.Box.BorderBox.Width}");
        True(c.GetBackgroundColor() == SkiaSharp.SKColors.Blue, $"the bgcolor attribute stays, got {c.GetBackgroundColor()}");
        True(c.GetColor() == SkiaSharp.SKColors.Lime, $"the new place's rule applies inside, got {c.GetColor()}");
    }

    [Test]
    public static void MovedElement_ChangesItsGeneratedContentAndDynamicRules()
    {
        const string html = "<!DOCTYPE html><style>#a p::before{content:'A'} #b p::before{content:'B'} #b p:focus{color:lime}</style><body><div id=a><p id=t>x</p></div><div id=b></div></body>";
        foreach (var move in new[] { "appendChild", "append" })
        {
            var root = Scripted(html, $"document.getElementById('b').{move}(el)").Root;
            var t = FindTagOrId(root, "t")!;
            Equal("B", string.Concat(t.Children.Where(child => child.TagName == "#pseudo-before").Select(child => child.DisplayText)));
            Lite.Interaction.PseudoClassState.SetFocus(t);
            True(t.GetColor() == SkiaSharp.SKColors.Lime, $"{move}: '#b p:focus' applies after the move");
            Lite.Interaction.PseudoClassState.SetFocus(null);
        }
    }

    [Test]
    public static void InsertionMethods_KeepTheOrderInTheDom()
    {
        const string html = "<!DOCTYPE html><style></style><body><div id=t><i>1</i><i>2</i></div><b id=m>m</b></body>";
        string Order(string script) => string.Concat(FindTagOrId(Scripted(html, "const m = document.getElementById('m'), n = document.createElement('u'); n.textContent = 'n'; " + script).Root, "t") is { } t
            ? ((AngleSharp.Dom.IElement)t.Parent!.DomNode!).TextContent : "");
        Equal("mn12", Order("el.prepend(m, n)"));
        Equal("21m", Order("el.prepend(el.lastChild)"));
        Equal("m12", Order("el.insertAdjacentElement('afterbegin', m)"));
        Equal("12m", Order("el.insertAdjacentElement('beforeend', m)"));
        Equal("m12", Order("el.insertAdjacentElement('beforebegin', m)"));
        Equal("12nm", Order("el.insertAdjacentElement('afterend', n)"));
    }

    [Test]
    public static void RestyledElement_IgnoresMediaRulesThatDoNotMatch()
    {
        const string sheet = "<!DOCTYPE html><style>@media print{p{color:red}} @media (max-width:50px){.q{color:red}} @media screen{#a p{color:lime} .w{color:blue}}</style>" +
            "<body><div id=a><p id=t style='width:9px'>x</p></div><div id=b></div></body>";
        SkiaSharp.SKColor After(string script) => FindTagOrId(Scripted(sheet, script).Root, "t")!.GetColor();
        Equal(SkiaSharp.SKColors.Lime.ToString(), After("el.className = 'q'").ToString());
        Equal(SkiaSharp.SKColors.Lime.ToString(), After("el.style.width = ''").ToString());
        Equal(SkiaSharp.SKColors.Black.ToString(), After("document.getElementById('b').appendChild(el)").ToString());
        Equal(SkiaSharp.SKColors.Blue.ToString(), After("el.className = 'w'; document.getElementById('b').appendChild(el)").ToString());
    }

    [Test]
    public static void InlineStyle_SurvivesCloningAndReinsertion()
    {
        const string html = "<!DOCTYPE html><style>body{margin:0;color:green}</style><body><p id=p></p><div id=t style='width:20px;color:red'>x</div></body>";
        var clone = FindTagOrId(Scripted(html, "el.style.width = '30px'; const c = el.cloneNode(true); c.id = 'c'; document.body.appendChild(c); ''").Root, "c")!;
        True(clone.Box.BorderBox.Width == 30f && clone.GetColor() == SkiaSharp.SKColors.Red,
            $"the clone carries the inline style, got {clone.Box.BorderBox.Width} {clone.GetColor()}");
        // Changed while detached, then put back.
        var moved = FindTagOrId(Scripted(html, "el.remove(); el.style.width = ''; el.style.color = ''; document.body.appendChild(el); ''").Root, "t")!;
        True(moved.Box.BorderBox.Width == 800f && moved.GetColor() == new SkiaSharp.SKColor(0, 128, 0),
            $"a detached element's removals hold after insertion, got {moved.Box.BorderBox.Width} {moved.GetColor()}");
    }

    [Test]
    public static void InlineStyleWrite_IsAnAttributeMutation()
    {
        // CSSOM §6.6.1: the write sets the style attribute, so observers and [style] rules see it.
        var page = Parser.ParseChildPage("<!DOCTYPE html><style>[style*='width: 7px']{height:9px}</style><body><div id=t></div></body>",
            isSrcdoc: true, "http://test/", 800, 600);
        page.Engine!.Execute("""
            globalThis.seen = '';
            const el = document.getElementById('t');
            new MutationObserver(l => { for (const r of l) seen += r.attributeName + ':' + r.oldValue + ';'; })
                .observe(el, { attributes: true, attributeOldValue: true });
            el.style.width = '5px'; el.style.width = '7px';
            """);
        page.Engine.FlushMicrotasksTree();
        Equal("style:null;style:width: 5px;", page.Engine.RawEngine.Evaluate("seen").ToString());
        BoxEngine.Layout(page.Root, 800, 600);
        True(FindTagOrId(page.Root, "t")!.Box.BorderBox.Height == 9f, "the attribute selector matches the written style");
    }
}
