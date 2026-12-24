using Lite;
using Lite.Platform;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// Checkedness of checkboxes and radio buttons under real mouse clicks and the <c>checked</c> setter
/// (HTML §4.10.5.1.15–16, §4.10.5.3): a canceled click restores the old state, and a radio group is
/// the radios with the same non-empty name and the same form owner.
/// </summary>
public static class CheckednessTests
{
    private const string Page =
        "<form><input type=radio name=g id=a checked><input type=radio name=g id=b>" +
        "<input type=checkbox id=c checked></form><form><input type=radio name=g id=d></form>";

    private static (BrowserWindow Window, JsEngine Engine) Load(string body = Page)
    {
        var page = Parser.ParseChildPage("<!doctype html><body>" + body, isSrcdoc: true, "http://click.test/", 800, 600);
        var window = new BrowserWindow("http://click.test/");
        return (window, window.RunHeadless(new HeadlessHost(), page)!);
    }

    /// <summary>Presses and releases the mouse at the centre of a control.</summary>
    private static void Click((BrowserWindow Window, JsEngine Engine) page, string id)
    {
        var centre = page.Engine.RawEngine.Evaluate(
            $"(r => Math.round(r.left + r.width / 2) + ',' + Math.round(r.top + r.height / 2))(document.getElementById('{id}').getBoundingClientRect())")
            .ToString()!.Split(',');
        var (x, y) = (int.Parse(centre[0]), int.Parse(centre[1]));
        page.Window.OnMouseDown(x, y);
        page.Window.OnMouseUp(x, y);
    }

    private static string Eval((BrowserWindow Window, JsEngine Engine) page, string script) =>
        page.Engine.RawEngine.Evaluate(script).ToString()!;

    private static string Checked((BrowserWindow Window, JsEngine Engine) page) =>
        Eval(page, "[...document.querySelectorAll('input')].filter(i => i.checked).map(i => i.id).join()");

    [Test]
    public static void RealClick_CanceledRestoresTheOldState()
    {
        var page = Load();
        page.Engine.Execute("[b, c].forEach(i => i.addEventListener('click', e => e.preventDefault()));");
        Click(page, "b");
        Equal("a,c", Checked(page));
        Click(page, "c");
        Equal("a,c", Checked(page));
    }

    [Test]
    public static void RealClick_DispatchesOneClickThatSeesTheNewState()
    {
        var page = Load();
        page.Engine.Execute("""
            globalThis.seen = [];
            document.addEventListener('click', e => seen.push(e.target.id + ':' + a.checked + ':' + e.target.checked + ':' + e.isTrusted));
            """);
        Click(page, "b");
        Click(page, "c");
        Equal("b:false:true:true,c:false:false:true", Eval(page, "seen.join()"));
        Equal("b", Checked(page));
    }

    [Test]
    public static void RealClick_RadioLeavesOtherFormsAlone()
    {
        var page = Load();
        Click(page, "d");
        Equal("a,c,d", Checked(page));
        Click(page, "b");
        Equal("b,c,d", Checked(page));
    }

    [Test]
    public static void RealClick_UnnamedRadiosAreNotAGroup()
    {
        var page = Load("<input type=radio id=a><input type=radio id=b><input type=radio name=default id=c>");
        Click(page, "a");
        Click(page, "b");
        Click(page, "c");
        Equal("a,b,c", Checked(page));
    }

    [Test]
    public static void CheckedSetter_UnchecksTheRestOfTheRadioGroup()
    {
        var page = Load();
        page.Engine.Execute("b.checked = true;");
        Equal("b,c", Checked(page));
        page.Engine.Execute("d.checked = true;");
        Equal("b,c,d", Checked(page));
        // Unchecking one, or checking a checkbox, says nothing about the others.
        page.Engine.Execute("b.checked = false; c.checked = true;");
        Equal("c,d", Checked(page));
    }

    [Test]
    public static void CheckedSetter_WorksOnADetachedGroup()
    {
        var page = Load();
        Equal("false,true,true", Eval(page, """
            (() => {
              const form = document.createElement('form');
              form.innerHTML = '<input type=radio name=g checked><input type=radio name=g>';
              form.children[1].checked = true;
              return [form.children[0].checked, form.children[1].checked, a.checked].join();
            })()
            """));
    }

    /// <summary>The page inside a frame whose border and margin put its content off the origin. Its own
    /// script logs each click to the frame's title, then runs <paramref name="onClick"/>.</summary>
    private static string Framed(string onClick = "") =>
        $"<iframe id=f style='margin:30px;border:5px solid;width:400px;height:200px' srcdoc=\"<!doctype html><body>{Page}" +
        "<script>document.addEventListener('click', e => { document.title += e.target.id + ':' + e.target.checked + ':' + e.isTrusted + ','; " +
        onClick + " })</script>\"></iframe>";

    /// <summary>Clicks a control inside the frame, at its centre in the top page's coordinates (5 is the frame's border).</summary>
    private static void ClickInFrame((BrowserWindow Window, JsEngine Engine) page, string id)
    {
        var centre = Eval(page, $$"""
            (() => {
              const o = f.getBoundingClientRect(), r = f.contentDocument.getElementById('{{id}}').getBoundingClientRect();
              return [o.left + 5 + r.left + r.width / 2, o.top + 5 + r.top + r.height / 2].map(Math.round).join();
            })()
            """).Split(',');
        var (x, y) = (int.Parse(centre[0]), int.Parse(centre[1]));
        page.Window.OnMouseDown(x, y);
        page.Window.OnMouseUp(x, y);
    }

    private static string CheckedInFrame((BrowserWindow Window, JsEngine Engine) page) =>
        Eval(page, "[...f.contentDocument.querySelectorAll('input')].filter(i => i.checked).map(i => i.id).join()");

    [Test]
    public static void RealClick_InAFrameChangesTheControl()
    {
        var page = Load(Framed());
        ClickInFrame(page, "c");
        Equal("a", CheckedInFrame(page));
        ClickInFrame(page, "b");
        ClickInFrame(page, "d");
        Equal("b,d", CheckedInFrame(page));
        Equal("c:false:true,b:true:true,d:true:true,", Eval(page, "f.contentDocument.title"));
    }

    [Test]
    public static void RealClick_CanceledInAFrameRestoresTheOldState()
    {
        var page = Load(Framed("e.preventDefault();"));
        ClickInFrame(page, "b");
        ClickInFrame(page, "c");
        Equal("b:true:true,c:false:true,", Eval(page, "f.contentDocument.title"));
        Equal("a,c", CheckedInFrame(page));
    }
}
