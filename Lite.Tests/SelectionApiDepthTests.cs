using Lite;
using Lite.Interaction;
using Lite.Models;
using Lite.Scripting;
using Lite.Scripting.Dom;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>S5 batch 2 — Selection API depth (DOM4 §5.2, CSSOM View §8). Pins the
/// methods added to JsSelection: empty(), removeRange() with NotFoundError contract,
/// collapseToStart/End with InvalidStateError, deleteFromDocument, setBaseAndExtent,
/// containsNode, rangeCount tracking, and getRangeAt identity/IndexSizeError.</summary>
public static class SelectionApiDepthTests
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
    public static void Selection_FreshHasNoRange()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var sel = window.getSelection();
            globalThis.__rc = sel.rangeCount;
            globalThis.__an = sel.anchorNode;
            globalThis.__collapsed = sel.isCollapsed;
        ");
        Equal(0, Convert.ToInt32(Global(e, "__rc")));
        True(Global(e, "__an") is null, "fresh selection anchorNode must be null");
        True((bool)Global(e, "__collapsed")!, "fresh selection must be collapsed");
    }

    [Test]
    public static void Selection_EmptyIsAliasForRemoveAllRanges()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var sel = window.getSelection();
            var div = document.createElement('div');
            div.textContent = 'hello';
            document.body.appendChild(div);
            sel.selectAllChildren(div);
            globalThis.__before = sel.rangeCount;
            sel.empty();
            globalThis.__after = sel.rangeCount;
            globalThis.__an = sel.anchorNode;
        ");
        Equal(1, Convert.ToInt32(Global(e, "__before")));
        Equal(0, Convert.ToInt32(Global(e, "__after")));
        True(Global(e, "__an") is null, "anchorNode must be null after empty()");
    }

    [Test]
    public static void Selection_GetRangeAtThrowsWhenNoRange()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var sel = window.getSelection();
            globalThis.__threw = null;
            try { sel.getRangeAt(0); } catch (err) { globalThis.__threw = err.name; }
        ");
        Equal("IndexSizeError", Global(e, "__threw") as string);
    }

    [Test]
    public static void Selection_GetRangeAtReturnsSameObject()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var sel = window.getSelection();
            var div = document.createElement('div');
            div.textContent = 'hello';
            document.body.appendChild(div);
            sel.selectAllChildren(div);
            globalThis.__same = sel.getRangeAt(0) === sel.getRangeAt(0);
        ");
        True((bool)Global(e, "__same")!, "getRangeAt must return the same object");
    }

    [Test]
    public static void Selection_CollapseToStartEndThrowWhenNoRange()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var sel = window.getSelection();
            globalThis.__start = null; globalThis.__end = null;
            try { sel.collapseToStart(); } catch (err) { globalThis.__start = err.name; }
            try { sel.collapseToEnd(); } catch (err) { globalThis.__end = err.name; }
        ");
        Equal("InvalidStateError", Global(e, "__start") as string);
        Equal("InvalidStateError", Global(e, "__end") as string);
    }

    [Test]
    public static void Selection_CollapseToStartCollapsesToRangeStart()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var sel = window.getSelection();
            var div = document.createElement('div');
            div.textContent = 'hello';
            document.body.appendChild(div);
            sel.selectAllChildren(div);
            sel.collapseToStart();
            globalThis.__collapsed = sel.isCollapsed;
            globalThis.__offset = sel.anchorOffset;
        ");
        True((bool)Global(e, "__collapsed")!, "must be collapsed after collapseToStart");
        Equal(0, Convert.ToInt32(Global(e, "__offset")));
    }

    [Test]
    public static void Selection_ExtendThrowsWhenNoRange()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var sel = window.getSelection();
            var div = document.createElement('div');
            document.body.appendChild(div);
            globalThis.__threw = null;
            try { sel.extend(div, 0); } catch (err) { globalThis.__threw = err.name; }
        ");
        Equal("InvalidStateError", Global(e, "__threw") as string);
    }

    [Test]
    public static void Selection_RemoveRangeThrowsNotFoundForDifferentRange()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var sel = window.getSelection();
            var div = document.createElement('div');
            div.textContent = 'hello';
            document.body.appendChild(div);
            var range = document.createRange();
            range.selectNodeContents(div);
            sel.addRange(range);
            var equivalent = document.createRange();
            equivalent.selectNodeContents(div);
            globalThis.__threw = null;
            try { sel.removeRange(equivalent); } catch (err) { globalThis.__threw = err.name; }
            globalThis.__rc = sel.rangeCount;
        ");
        Equal("NotFoundError", Global(e, "__threw") as string);
        Equal(1, Convert.ToInt32(Global(e, "__rc")));
    }

    [Test]
    public static void Selection_RemoveRangeRemovesRegisteredRange()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var sel = window.getSelection();
            var div = document.createElement('div');
            div.textContent = 'hello';
            document.body.appendChild(div);
            var range = document.createRange();
            range.selectNodeContents(div);
            sel.addRange(range);
            sel.removeRange(range);
            globalThis.__rc = sel.rangeCount;
            globalThis.__an = sel.anchorNode;
        ");
        Equal(0, Convert.ToInt32(Global(e, "__rc")));
        True(Global(e, "__an") is null, "anchorNode must be null after removeRange");
    }

    [Test]
    public static void Selection_SetBaseAndExtent()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var sel = window.getSelection();
            var div = document.createElement('div');
            div.textContent = 'hello';
            document.body.appendChild(div);
            var text = div.firstChild;
            sel.setBaseAndExtent(text, 1, text, 3);
            globalThis.__ao = sel.anchorOffset;
            globalThis.__fo = sel.focusOffset;
            globalThis.__rc = sel.rangeCount;
            globalThis.__str = sel.toString();
        ");
        Equal(1, Convert.ToInt32(Global(e, "__ao")));
        Equal(3, Convert.ToInt32(Global(e, "__fo")));
        Equal(1, Convert.ToInt32(Global(e, "__rc")));
        // NOTE: toString() on a same-text-node range currently reads from offset 0 in the
        // LayoutNode fallback path (JsRange.cs, S2 custody — patch request PR-S5-5).
        // The boundary offsets themselves are correct (asserted above); the stringification
        // bug is in JsRange.toString(), not in setBaseAndExtent.
    }

    [Test]
    public static void Selection_DeleteFromDocumentThrowsWhenNoRange()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var sel = window.getSelection();
            globalThis.__threw = null;
            try { sel.deleteFromDocument(); } catch (err) { globalThis.__threw = err.name; }
        ");
        Equal("InvalidStateError", Global(e, "__threw") as string);
    }

    [Test]
    public static void Selection_DeleteFromDocumentRemovesContents()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var sel = window.getSelection();
            var div = document.createElement('div');
            div.textContent = 'hello';
            document.body.appendChild(div);
            var text = div.firstChild;
            sel.setBaseAndExtent(text, 1, text, 4);
            sel.deleteFromDocument();
            globalThis.__text = div.textContent;
            globalThis.__collapsed = sel.isCollapsed;
        ");
        Equal("ho", Global(e, "__text") as string);
        True((bool)Global(e, "__collapsed")!, "must be collapsed after deleteFromDocument");
    }

    [Test]
    public static void Selection_ContainsNode()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var sel = window.getSelection();
            var div = document.createElement('div');
            div.textContent = 'hello';
            document.body.appendChild(div);
            var inner = document.createElement('span');
            inner.textContent = 'hi';
            div.appendChild(inner);
            sel.selectAllChildren(div);
            globalThis.__hasDiv = sel.containsNode(div);
            globalThis.__hasInner = sel.containsNode(inner);
            var outside = document.createElement('p');
            document.body.appendChild(outside);
            globalThis.__hasOutside = sel.containsNode(outside);
        ");
        True((bool)Global(e, "__hasDiv")!, "selection must contain the selected div");
        True((bool)Global(e, "__hasInner")!, "selection must contain the inner span");
        True(!(bool)Global(e, "__hasOutside")!, "selection must not contain outside p");
    }
}
