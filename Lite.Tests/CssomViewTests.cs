using Lite;
using Lite.Platform;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>CSSOM View §5/§6 geometry and hit-testing regressions.</summary>
public static class CssomViewTests
{
    private static JsEngine Load(string html)
    {
        var page = Parser.ParseChildPage(html, isSrcdoc: true, "http://cssom.test/", 500, 300);
        var window = new BrowserWindow("http://cssom.test/");
        return window.RunHeadless(new HeadlessHost(), page)!;
    }

    [Test]
    public static void StyleCssText_SerializesInlineDeclarationsNotCascadeRules()
    {
        var engine = Load("<style>.target { background: blue }</style>" +
            "<div id='t' class='target' style='position: relative; z-index: -1'></div>" +
            "<div id='u' class='target'></div>");
        engine.Execute("""
            var t = document.getElementById('t');
            globalThis.__initial = t.style.cssText + '\n' + document.getElementById('u').style.cssText;
            t.style.position = 'absolute';
            t.style.removeProperty('z-index');
            globalThis.__mutated = t.style.cssText;
            """);
        var initial = engine.RawEngine.GetValue("__initial").ToString()!.Split('\n');
        var mutated = engine.RawEngine.GetValue("__mutated").ToString();
        Equal(2, initial.Length);
        Contains("position", initial[0]);
        Contains("relative", initial[0]);
        Contains("z-index", initial[0]);
        True(!initial[0].Contains("background"), $"a stylesheet rule is not inline cssText: {initial[0]}");
        Equal("", initial[1]);
        Contains("absolute", mutated);
        True(!mutated.Contains("z-index") && !mutated.Contains("background"),
            $"script mutation must preserve inline-only cssText and remove z-index: {mutated}");
    }

    [Test]
    public static void StyleProperty_ReadsTheStyleAttributesDeclaration()
    {
        // CSSOM §6.6.1: style.display reflects style="display: none" (it read "", so a
        // `== 'none'` toggle inverted every step: table-anonymous-objects-008); a script write
        // and a removal still win.
        var engine = Load("<table><tr id='r' style='display: none'><td>x</td></tr></table>");
        engine.Execute("""
            var r = document.getElementById('r');
            var a = r.style.display;
            r.style.display = r.style.display == 'none' ? 'inline' : 'none';
            var b = r.style.display;
            r.style.removeProperty('display');
            globalThis.__reads = a + ',' + b + ',' + r.style.display;
            """);
        Equal("none,inline,", engine.RawEngine.GetValue("__reads").ToString());
    }

    [Test]
    public static void BoundingClientRect_SplitInline_UnionsNonemptyChildBoxes()
    {
        var engine = Load("""
            <style>
              div { width: 500px; }
              .inline-block { display: inline-block; width: 100px; height: 1px; }
              .w200 { width: 200px; }
            </style>
            <div><span id='t1'><div class='inline-block'></div><div></div><div class='inline-block w200'></div></span></div>
            <div><span id='t2'><div class='inline-block'></div><div>non-empty</div><div class='inline-block w200'></div></span></div>
            <div><span id='t3'><div class='inline-block'></div><div style='height:100px'></div><div class='inline-block w200'></div></span></div>
            """);
        engine.Execute("""
            globalThis.__widths = ['t1', 't2', 't3'].map(function (id) {
              return document.getElementById(id).getBoundingClientRect().width;
            }).join(',');
            """);
        // CSSOM View §6: union the non-empty box fragments. In particular the zero-height
        // 500px block in t1 does not widen the two inline-block fragments to 500px.
        Equal("200,500,500", engine.RawEngine.GetValue("__widths").ToString());
    }

    [Test]
    public static void ElementFromPoint_UsesStackingAndFloatPaintOrder()
    {
        var engine = Load("""
            <style>body { margin: 0 } section { display: flow-root }</style>
            <div id='target' style='width:100px;height:100px'>
              <div id='error' style='float:left;position:relative;z-index:-1;width:100px;height:100px'></div>
            </div>
            <section><a href='#'><div>
              <div id='float' style='float:left;width:200px;height:20px'></div>
              <div id='normal' style='height:10px'></div>
            </div></a></section>
            """);
        // Appendix E step 2 is below the target's step-3 box; a step-4 float is above
        // the following normal block's step-3 box even though that block is later in tree order.
        Equal("target", engine.RawEngine.Evaluate("document.elementFromPoint(50, 50).id").ToString());
        Equal("float", engine.RawEngine.Evaluate("document.elementFromPoint(50, 105).id").ToString());
    }

    [Test]
    public static void ElementFromPoint_RespectsOverflowClip()
    {
        var engine = Load("""
            <style>body { margin: 0 }</style>
            <div id='target' style='height:200px'>
              <div style='overflow:hidden;width:100px;height:100px'>
                <div id='error' style='float:left;width:100px;height:200px'></div>
              </div>
            </div>
            """);
        // CSS 2.1 §11.1.1 clips the float at 100px; the uncovered parent owns y=150.
        Equal("target", engine.RawEngine.Evaluate("document.elementFromPoint(50, 150).id").ToString());
    }

    [Test]
    public static void ElementsFromPoint_SplitInline_UsesDomAncestorsAndMargin()
    {
        var engine = Load("<div id='outer'><a id='link' href='#'><h3 id='target'>text</h3></a></div>");
        engine.Execute("""
            var target = document.getElementById('target');
            var r = target.getBoundingClientRect();
            globalThis.__hit = document.elementFromPoint(r.x + r.width / 2, r.y + r.height / 2).id;
            globalThis.__chain = document.elementsFromPoint(r.x + r.width / 2, r.y + r.height / 2)
              .map(function (e) { return e.id || e.tagName; }).join(',');
            """);
        Equal("target", engine.RawEngine.GetValue("__hit").ToString());
        Equal("target,link,outer,BODY,HTML", engine.RawEngine.GetValue("__chain").ToString());

        engine = Load("<a id='link' href='#'><div id='box' style='width:100px;height:100px;margin:100px'></div></a>");
        // §9.2.1.1 leaves the anchor as the hit target in its hoisted block's margin area.
        Equal("link", engine.RawEngine.Evaluate("""
            (function () {
              var r = document.getElementById('box').getBoundingClientRect();
              return document.elementFromPoint(r.x - 20, r.y + r.height / 2).id;
            })()
            """).ToString());
    }
}
