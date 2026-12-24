using Lite.Extensions;
using Lite.Interaction;
using Lite.Models;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>§5.7 and §5.11.1: a rule can read an element's place among its siblings, so a script that
/// adds, removes or moves an element changes the style of its neighbours too.</summary>
public static class SiblingStyleTests
{
    /// <summary>The colour of each letter in the document, in order: g for the rule's lime, - for black.</summary>
    private static string Letters(LayoutNode root)
    {
        var body = root.OwningDocument!.Document!.Body!;
        var owner = root.OwningDocument!;
        return string.Concat(body.QuerySelectorAll("li").Select(li =>
        {
            var node = owner.FindBound(li)!;
            var color = (node.Children.LastOrDefault(c => c.TagName == "#text" || c.TagName == "B") ?? node).GetColor();
            return li.TextContent + (color == SKColors.Lime ? "+" : color == SKColors.Black ? "-" : "?");
        }));
    }

    private static void Expect(string expected, string rule, string script, string items = "<li>a</li><li>b</li><li>c</li>")
    {
        var got = Letters(DynamicStyleTests.Scripted(
            $"<!DOCTYPE html><style>body{{color:black}} {rule}</style><body><ul id=t>{items}</ul></body>",
            "const N = t => { const n = document.createElement('li'); n.textContent = t; return n; }; " + script).Root);
        True(got == expected, $"{rule} | {script}: expected {expected}, got {got}");
    }

    [Test]
    public static void Neighbours_FollowEverySiblingSelector()
    {
        foreach (var (selector, before, prepended, appended, removed) in new[]
        {
            (":first-child", "a+b-c-", "n+a-b-c-", "a+b-c-n-", "b+c-"),
            (":last-child", "a-b-c+", "n-a-b-c+", "a-b-c-n+", "b-c+"),
            (":nth-child(2)", "a-b+c-", "n-a+b-c-", "a-b+c-n-", "b-c+"),
            (":nth-child(2n+1)", "a+b-c+", "n+a-b+c-", "a+b-c+n-", "b+c-"),
            (":nth-child(-n+2)", "a+b+c-", "n+a+b-c-", "a+b+c-n-", "b+c+"),
            (":nth-last-child(2)", "a-b+c-", "n-a-b+c-", "a-b-c+n-", "b+c-"),
            (":first-of-type", "a+b-c-", "n+a-b-c-", "a+b-c-n-", "b+c-"),
            (":nth-last-of-type(2)", "a-b+c-", "n-a-b+c-", "a-b-c+n-", "b+c-"),
            (":not(:first-child)", "a-b+c+", "n-a+b+c+", "a-b+c+n+", "b-c+"),
            (":not(:last-child)", "a+b+c-", "n+a+b+c-", "a+b+c+n-", "b+c-"),
        })
        {
            Expect(before, $"li{selector}{{color:lime}}", "");
            Expect(prepended, $"li{selector}{{color:lime}}", "el.insertBefore(N('n'), el.firstChild)");
            Expect(appended, $"li{selector}{{color:lime}}", "el.appendChild(N('n'))");
            Expect(removed, $"li{selector}{{color:lime}}", "el.removeChild(el.firstChild)");
        }
        Expect("b+c-", "li:is(:first-child, .x){color:lime}", "el.firstChild.remove()");
        const string one = "<li>a</li>";
        Expect("a+", "li:only-child{color:lime}", "", one);
        Expect("a-n-", "li:only-child{color:lime}", "el.appendChild(N('n'))", one);
        Expect("a+", "li:only-child{color:lime}", "el.removeChild(el.lastChild)", one + "<li>b</li>");
        const string marked = "<li class=x>a</li><li>b</li><li>c</li>";
        Expect("a-n+b-c-", ".x + li{color:lime}", "el.insertBefore(N('n'), el.children[1])", marked);
        Expect("a-c+", ".x + li{color:lime}", "el.children[1].remove()", marked);
        Expect("b-c-", ".x + li{color:lime}", "el.firstChild.remove()", marked);
        Expect("b-c-", ".x ~ li{color:lime}", "el.firstChild.remove()", marked);
        Expect("b-c-a-", ".x ~ li{color:lime}", "el.appendChild(el.firstChild)", marked);
        Expect("c-", "li + li{color:lime}", "el.firstChild.remove(); el.firstChild.remove()");
        Expect("n-a+b+c+", "li + li{color:lime}", "el.prepend(N('n'))");
    }

    [Test]
    public static void Neighbours_FollowEveryWayToChangeTheChildren()
    {
        const string rule = "li:first-child{color:lime}";
        foreach (var script in new[]
        {
            "el.insertBefore(N('n'), el.firstChild)", "el.prepend(N('n'))", "el.firstChild.before(N('n'))",
            "el.insertAdjacentElement('afterbegin', N('n'))", "el.insertAdjacentHTML('afterbegin', '<li>n</li>')",
            "el.firstChild.insertAdjacentHTML('beforebegin', '<li>n</li>')",
            "const f = document.createDocumentFragment(); f.appendChild(N('n')); el.insertBefore(f, el.firstChild)",
            "const r = document.createRange(); r.setStart(el, 0); r.insertNode(N('n'))",
        })
            Expect("n+a-b-c-", rule, script);
        foreach (var script in new[]
        {
            "el.removeChild(el.firstChild)", "el.firstChild.remove()", "document.createElement('ul').appendChild(el.firstChild)",
            "el.firstChild.outerHTML = ''", "el.firstChild.replaceWith()",
            "const r = document.createRange(); r.selectNode(el.firstChild); r.deleteContents()",
        })
            Expect("b+c-", rule, script);
        Expect("b+a-c-", rule, "el.insertBefore(el.children[1], el.firstChild)");
        Expect("c+a-b-", rule, "el.prepend(el.lastChild)");
        Expect("n+b-c-", rule, "el.replaceChild(N('n'), el.firstChild)");
        Expect("n+b-c-", rule, "el.firstChild.outerHTML = '<li>n</li>'");
        // Every step before the layout counts, and a change that is undone changes nothing.
        Expect("x-y-z+", "li:last-child{color:lime}", "el.innerHTML = '<li>x</li>'; el.appendChild(N('y')); el.appendChild(N('z'))");
        Expect("a+b-c-", rule, "const a = el.firstChild; a.remove(); el.prepend(a)");
        // The class of the old neighbour changed on its way out, or while another one came between.
        const string marked = "<li class=x>a</li><li>b</li>";
        Expect("b-", ".x + li{color:lime}", "const a = el.firstChild; a.remove(); a.className = ''", marked);
        Expect("a-n-b-", ".x + li{color:lime}", "el.insertBefore(N('n'), el.lastChild); el.firstChild.className = ''", marked);
        // A layout in between.
        Expect("n+a-b-c-", rule, "el.firstChild.remove(); el.offsetWidth; el.prepend(N('a')); el.offsetWidth; el.prepend(N('n'))");
        Equal("rgba(0, 255, 0, 1)", DynamicStyleTests.Scripted("<!DOCTYPE html><style>li:first-child{color:lime}</style><ul id=t><li>a</li><li>b</li></ul>",
            "el.firstChild.remove(); getComputedStyle(el.firstChild).color").Result);
    }

    [Test]
    public static void Neighbours_CarryTheChangeToDescendantsAndGeneratedBoxes()
    {
        const string html = "<!DOCTYPE html><style>body{color:black;font:10px/1 serif} #t>p{padding-left:1px} #t>p:first-child{color:lime;font-size:20px;padding-left:9px} " +
            "p:first-child b{font-size:2em} p:first-child::before{content:'F'} p + p::before{content:'N'} p:last-child:focus{color:blue}</style>" +
            "<body><div id=t><p>a</p><p style='width:7px'>b <b>x</b></p><p>c</p></div></body>";
        static string Before(LayoutNode p) => string.Concat(p.Children.Where(c => c.TagName == "#pseudo-before").Select(c => c.DisplayText));
        static LayoutNode[] Ps(LayoutNode t) => t.Children.Where(c => c.TagName == "P").ToArray();

        var ps = Ps(DynamicStyleTests.FindTagOrId(DynamicStyleTests.Scripted(html, "el.firstChild.remove()").Root, "t")!);
        var bold = ps[0].Children.First(c => c.TagName == "B");
        Equal("F20|9|7|40|N", $"{Before(ps[0])}{ps[0].GetFontSize()}|{ps[0].GetPadding().Left}|{ps[0].Box.ContentBox.Width}|{bold.GetFontSize()}|{Before(ps[1])}");
        True(ps[0].GetColor() == SKColors.Lime && bold.GetColor() == SKColors.Lime, "the first child's colour reaches its descendants");

        ps = Ps(DynamicStyleTests.FindTagOrId(DynamicStyleTests.Scripted(html, "el.prepend(document.createElement('p')); el.lastChild.remove()").Root, "t")!);
        Equal("F20|N10|1|N10|7", $"{Before(ps[0])}{ps[0].GetFontSize()}|{Before(ps[1])}{ps[1].GetFontSize()}|{ps[1].GetPadding().Left}|{Before(ps[2])}{ps[2].GetFontSize()}|{ps[2].Box.ContentBox.Width}");
        True(ps[1].GetColor() == SKColors.Black, "the old first child gives the colour back");
        PseudoClassState.SetFocus(ps[2]);
        True(ps[2].GetColor() == SKColors.Blue, "the new last child takes the focus rule");
        PseudoClassState.SetFocus(null);
    }

    [Test]
    public static void Neighbours_AreFoundThroughAnonymousBoxes()
    {
        // The first layout wraps the cells in anonymous rows; the selectors still read the document.
        const string html = "<!DOCTYPE html><style>body{color:black} .c{display:table-cell} #t > :first-child{color:lime} i + .c{color:lime}</style>" +
            "<body><div id=t><i>i</i><div class=c>a</div><div class=c>b</div><div>d</div></div></body>";
        string Colors(string script)
        {
            var t = DynamicStyleTests.FindTagOrId(DynamicStyleTests.Scripted(html, "el.offsetWidth; " + script).Root, "t")!;
            return string.Concat(((AngleSharp.Dom.IElement)t.DomNode!).Children
                .Select(c => c.TextContent + (t.OwningDocument!.FindBound(c)!.GetColor() == SKColors.Lime ? "+" : "-")));
        }
        Equal("i+a+b-d-", Colors(""));
        Equal("a+b-d-", Colors("el.firstChild.remove()"));
        Equal("i+b+d-", Colors("el.children[1].remove()"));
        Equal("i+a+b-d-", Colors("el.lastChild.className = 'x'; el.children[2].className = 'c y'"));
    }

    [Test]
    public static void InsertedMarkup_IsInTheDocument()
    {
        const string html = "<!DOCTYPE html><body><div id=t><i>1</i>x</div></body>";
        string After(string script) => DynamicStyleTests.Scripted(html, script + "; document.body.innerHTML").Result;
        Equal("<div id=\"t\"><i>1</i>x<b>n</b></div>", After("el.insertAdjacentHTML('beforeend', '<b>n</b>')"));
        Equal("<div id=\"t\">n<i>1</i>x</div>", After("el.insertAdjacentHTML('afterbegin', 'n')"));
        Equal("<b>n</b><div id=\"t\"><i>1</i>x</div>", After("el.insertAdjacentHTML('beforebegin', '<b>n</b>')"));
        Equal("<div id=\"t\"><i>1</i>x</div>n<b>m</b>", After("el.insertAdjacentHTML('afterend', 'n<b>m</b>')"));
        Equal("<p>a</p><p>b</p>", After("el.outerHTML = '<p>a</p><p>b</p>'"));
    }
}
