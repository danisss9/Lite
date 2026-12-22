using Lite;
using Lite.Interaction;
using Lite.Models;
using Lite.Scripting;
using Lite.Scripting.Dom;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>S5 batch 3 — contenteditable region IDL (HTML §7.5.1-7.5.3). Pins the
/// spellcheck enumerated attribute (ASCII case-insensitive, ancestor inheritance,
/// non-ASCII rejection) and designMode (`document.designMode` on/off, isContentEditable
/// inference). Added under the batch-3 renewed custody grant for the contenteditable
/// region.</summary>
public static class ContentEditableRegionTests
{
    private static JsEngine NewEngine(out LayoutNode body)
    {
        var sample = Parser.ParseFragment("<span></span>")[0];
        var root = new LayoutNode(null, "HTML", "", sample.Style);
        body = new LayoutNode(null, "BODY", "", sample.Style);
        root.AddChild(body);
        return JsEngine.Create(root);
    }

    private static object? Global(JsEngine e, string name) => e.RawEngine.GetValue(name).ToObject();

    [Test]
    public static void Spellcheck_DefaultIsTrue()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var div = document.createElement('div');
            document.body.appendChild(div);
            globalThis.__sc = div.spellcheck;
        ");
        True((bool)Global(e, "__sc")!, "spellcheck must default to true");
    }

    [Test]
    public static void Spellcheck_ExplicitFalse()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var div = document.createElement('div');
            div.setAttribute('spellcheck', 'false');
            document.body.appendChild(div);
            globalThis.__sc = div.spellcheck;
        ");
        True(!(bool)Global(e, "__sc")!, "spellcheck=false must read false");
    }

    [Test]
    public static void Spellcheck_AsciiCaseInsensitive()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var div = document.createElement('div');
            div.setAttribute('spellcheck', 'FaLsE');
            document.body.appendChild(div);
            globalThis.__sc = div.spellcheck;
        ");
        True(!(bool)Global(e, "__sc")!, "spellcheck=FaLsE must read false (ASCII case-insensitive)");
    }

    [Test]
    public static void Spellcheck_NonAsciiFallsThroughToAncestor()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var parent = document.createElement('div');
            parent.setAttribute('spellcheck', 'true');
            var child = document.createElement('span');
            child.setAttribute('spellcheck', 'falſe');
            parent.appendChild(child);
            document.body.appendChild(parent);
            globalThis.__sc = child.spellcheck;
        ");
        True((bool)Global(e, "__sc")!, "non-ASCII 'falſe' must fall through to ancestor (true)");
    }

    [Test]
    public static void Spellcheck_SetterReflects()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var div = document.createElement('div');
            document.body.appendChild(div);
            div.spellcheck = false;
            globalThis.__attr = div.getAttribute('spellcheck');
            globalThis.__sc = div.spellcheck;
        ");
        Equal("false", Global(e, "__attr") as string);
        True(!(bool)Global(e, "__sc")!, "setter must update the IDL getter");
    }

    [Test]
    public static void DesignMode_DefaultIsOff()
    {
        var e = NewEngine(out var body);
        e.Execute(@"globalThis.__dm = document.designMode;");
        Equal("off", Global(e, "__dm") as string);
    }

    [Test]
    public static void DesignMode_SetOnOff()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            document.designMode = 'on';
            globalThis.__on = document.designMode;
            document.designMode = 'off';
            globalThis.__off = document.designMode;
        ");
        Equal("on", Global(e, "__on") as string);
        Equal("off", Global(e, "__off") as string);
    }

    [Test]
    public static void DesignMode_CaseInsensitive()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            document.designMode = 'ON';
            globalThis.__dm = document.designMode;
        ");
        Equal("on", Global(e, "__dm") as string);
    }

    [Test]
    public static void DesignMode_MakesElementsEditable()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var div = document.createElement('div');
            document.body.appendChild(div);
            globalThis.__before = div.isContentEditable;
            document.designMode = 'on';
            globalThis.__after = div.isContentEditable;
        ");
        True(!(bool)Global(e, "__before")!, "not editable before designMode");
        True((bool)Global(e, "__after")!, "editable after designMode=on");
    }

    [Test]
    public static void DesignMode_ContentEditableFalseOverrides()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var div = document.createElement('div');
            div.setAttribute('contenteditable', 'false');
            document.body.appendChild(div);
            document.designMode = 'on';
            globalThis.__ce = div.isContentEditable;
        ");
        True(!(bool)Global(e, "__ce")!, "contenteditable=false must override designMode");
    }

    [Test]
    public static void DesignMode_ContentEditableTrueInsideFalse()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var outer = document.createElement('div');
            outer.setAttribute('contenteditable', 'false');
            var inner = document.createElement('div');
            inner.setAttribute('contenteditable', 'true');
            outer.appendChild(inner);
            document.body.appendChild(outer);
            document.designMode = 'on';
            globalThis.__ce = inner.isContentEditable;
        ");
        True((bool)Global(e, "__ce")!, "contenteditable=true inside false must be editable");
    }
}
