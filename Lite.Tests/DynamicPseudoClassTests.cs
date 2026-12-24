using Lite.Extensions;
using Lite.Interaction;
using Lite.Layout;
using Lite.Models;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>CSS 2.1 §5.11.3 dynamic pseudo-classes: a :hover/:active/:focus rule keeps its
/// whole selector and re-matches the live interaction state, so the state may sit on any
/// compound of the selector — not only on the element the rule finally styles.</summary>
public static class DynamicPseudoClassTests
{
    private static LayoutNode Load(string css, string body)
    {
        var page = Parser.ParseChildPage(
            $"<!DOCTYPE html><html><head><style>body {{ margin: 0 }} {css}</style></head><body>{body}</body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        Drawer.Draw(800, 600, page.Root, new Viewport { ViewportHeight = 600 });
        PseudoClassState.ClearHover();
        PseudoClassState.ClearActive();
        PseudoClassState.SetFocus(null);
        return page.Root;
    }

    private static LayoutNode ById(LayoutNode node, string id)
    {
        if (node.Attributes.GetValueOrDefault("id") == id) return node;
        foreach (var child in node.Children)
            if (FindById(child, id) is { } hit) return hit;
        throw new InvalidOperationException($"#{id} not found");
    }

    private static LayoutNode? FindById(LayoutNode node, string id)
    {
        if (node.Attributes.GetValueOrDefault("id") == id) return node;
        foreach (var child in node.Children)
            if (FindById(child, id) is { } hit) return hit;
        return null;
    }

    private static readonly SKColor Green = new(0, 0x80, 0);
    private static readonly SKColor White = SKColors.White;
    private static readonly SKColor Blue = new(0, 0, 0xff);

    private static SKColor Color(LayoutNode node) => node.GetColor();

    private static void HoverOver(LayoutNode root, LayoutNode node)
    {
        var box = node.Box.BorderBox;
        PseudoClassState.UpdateHover(root, box.Left + 2, box.Top + 2);
    }

    [Test]
    public static void Hover_AppliesWhileThePointerIsOverTheElementOnly()
    {
        var root = Load("#d:hover { color: green }", "<div id='d' style='height:50px'>Filler Text</div><div id='o' style='height:50px'>x</div>");
        var d = ById(root, "d");
        True(Color(d) != Green, "no hover state: the :hover rule does not apply");
        HoverOver(root, d);
        True(Color(d) == Green, $"expected green, got {Color(d)}");
        HoverOver(root, ById(root, "o"));
        True(Color(d) != Green, "the pointer left: the :hover rule stops applying");
    }

    [Test]
    public static void Focus_OnAnEarlierSiblingStylesTheCombinatorSubject()
    {
        // focus-pseudo-class-001: 'textarea:focus + span' turns the span green while the
        // textarea (not the span) has focus.
        var root = Load("span { color: white } textarea:focus + span { color: green }",
            "<div><textarea id='t'></textarea> <span id='s'>Focus received</span></div>");
        var s = ById(root, "s");
        True(Color(s) == White, $"expected white, got {Color(s)}");
        PseudoClassState.SetFocus(ById(root, "t"));
        True(Color(s) == Green, $"expected green, got {Color(s)}");
        PseudoClassState.SetFocus(null);
        True(Color(s) == White, $"expected white, got {Color(s)}");
    }

    [Test]
    public static void Hover_OnAnAncestorStylesTheDescendantSubject()
    {
        var root = Load("#outer:hover p { color: green }", "<div id='outer' style='padding:20px'><p id='p'>Filler Text</p></div>");
        var outer = ById(root, "outer");
        var p = ById(root, "p");
        True(Color(p) != Green, "not hovered");
        // The padding, not the paragraph: the ancestor's :hover still styles the descendant.
        PseudoClassState.UpdateHover(root, outer.Box.BorderBox.Left + 5, outer.Box.BorderBox.Top + 5);
        True(Color(p) == Green, $"expected green, got {Color(p)}");
    }

    [Test]
    public static void Hover_IsInheritedByTheTextAndBlocksOfABrokenInline()
    {
        // block-in-inline-004: every sentence turns green, the block inside the inline included.
        var root = Load(".i { color: blue } .i:hover { color: green } #own { color: blue }",
            "<div><span class='i'>aaaa<div id='b'>bbbb</div><div id='own'>cccc</div>dddd</span></div>");
        PseudoClassState.UpdateHover(root, 12, 12);
        True(Color(ById(root, "b")) == Green, $"the block inherits the hovered inline's green, got {Color(ById(root, "b"))}");
        True(Color(ById(root, "own")) == Blue, "a descendant with a colour of its own keeps it");
        foreach (var text in Texts(root).Where(t => t.DisplayText is "aaaa" or "dddd"))
            True(Color(text) == Green, $"'{text.DisplayText}' is {Color(text)}");
        PseudoClassState.ClearHover();
        True(Color(ById(root, "b")) == Blue, "the pointer left: blue again");

        static IEnumerable<LayoutNode> Texts(LayoutNode n) =>
            n.Children.SelectMany(c => c.TagName == "#text" ? [c] : Texts(c));
    }

    [Test]
    public static void LinkHover_IsDynamicNotAPermanentLinkStyle()
    {
        var root = Load("a:link { color: blue } a:link:hover { color: green }",
            "<p><a id='a' href='http://test/x'>link text</a></p>");
        var a = ById(root, "a");
        True(Color(a) == Blue, $"expected blue, got {Color(a)}");
        HoverOver(root, a);
        True(Color(a) == Green, $"expected green, got {Color(a)}");
    }

    [Test]
    public static void VisitedParts_NeverApplyButTheirListSiblingsDo()
    {
        var root = Load("a:visited:hover, #p:hover { color: green }",
            "<p id='p'>Filler <a id='a' href='http://test/x'>link</a></p>");
        HoverOver(root, ById(root, "a"));
        True(Color(ById(root, "a")) != Green, "every link is unvisited: the :visited part never matches");
        True(Color(ById(root, "p")) == Green, $"expected green, got {Color(ById(root, "p"))}");
    }

    [Test]
    public static void Active_FollowsThePressAndRelease()
    {
        var root = Load("div:active { color: green }", "<div id='d' style='height:40px'>Filler Text</div>");
        var d = ById(root, "d");
        var box = d.Box.BorderBox;
        PseudoClassState.SetActive(root, box.Left + 2, box.Top + 2);
        True(Color(d) == Green, $"expected green, got {Color(d)}");
        PseudoClassState.ClearActive();
        True(Color(d) != Green, "released: :active stops applying");
    }

    [Test]
    public static void DynamicShorthands_ReachTheLonghandsThePainterReads()
    {
        // outline-pseudo-selector-002: 'span:hover { outline: 10px solid black }'.
        var root = Load("span:hover { outline: 10px solid black }", "<div><span id='s'>Filler Text</span></div>");
        var s = ById(root, "s");
        HoverOver(root, s);
        True(s.TryResolveStyle("outline-style", out var style) && style.Trim() == "solid",
            $"the hovered span's outline-style must resolve to solid, got '{style}'");
        True(s.GetOutlineStyle() == BorderStyle.Solid, $"outline style {s.GetOutlineStyle()}");
    }

    [Test]
    public static void FocusedFormControl_TakesItsFocusColor()
    {
        // focus-selector-001: 'textarea:focus { color: green }'.
        var root = Load("textarea:focus { color: green }", "<div><textarea id='t'>Filler Text</textarea></div>");
        var t = ById(root, "t");
        PseudoClassState.SetFocus(t);
        True(Color(t) == Green, $"the focused textarea's colour must be green, got {Color(t)}");
    }

    [Test]
    public static void Cascade_ALaterStaticRuleOfEqualSpecificityBeatsTheDynamicAndLinkRules()
    {
        // c21-pseu-cls-000: every a:<state> rule says red, the later 'a.test' (equal
        // specificity 0,1,1) says green, so the link stays green whatever is done to it.
        var root = Load("a:link {color: red;} a:visited {color: red;} a:hover {color: red;} a:focus {color: red;} " +
                        "a:active {color: red;} a.test {color: green;}",
            "<p><a id='a' href='' class='test' style='display:inline-block;height:30px'>link</a></p>");
        var a = ById(root, "a");
        True(Color(a) == Green, $"at rest: expected green, got {Color(a)}");
        HoverOver(root, a);
        True(Color(a) == Green, $"hovered: expected green, got {Color(a)}");
        PseudoClassState.SetFocus(a);
        True(Color(a) == Green, $"focused: expected green, got {Color(a)}");
        var box = a.Box.BorderBox;
        PseudoClassState.SetActive(root, box.Left + 2, box.Top + 2);
        True(Color(a) == Green, $"active: expected green, got {Color(a)}");
    }

    [Test]
    public static void InlineLink_PaintsItsBackground()
    {
        // dynamic-pseudo-classes-000: 'a:hover { background-color: green; color: white }'.
        var root = Load("a:hover { background-color: green; color: white } a { padding: 0 6px }",
            "<p><a id='a' href='http://test/x'>Hover me</a></p>");
        var a = ById(root, "a");
        HoverOver(root, a);
        using var bitmap = Drawer.DrawToBitmap(800, 600, root, new Viewport { ViewportHeight = 600 });
        var box = a.Box.PaddingBox;
        // The left padding strip holds no glyph: only the background paints there.
        var pixel = bitmap.GetPixel((int)box.Left + 2, (int)((box.Top + box.Bottom) / 2));
        True(pixel == Green, $"the hovered link's background must paint green, got {pixel}");
    }

    [Test]
    public static void VisitedOnlyRules_NeverApply()
    {
        // Every link is unvisited, so 'a:visited' matches nothing; it must not style every
        // link as if it were visited.
        var root = Load("a:visited { color: red }", "<p><a id='a' href='http://test/x'>link</a></p>");
        True(Color(ById(root, "a")) != new SKColor(0xff, 0, 0), $"a:visited applied: {Color(ById(root, "a"))}");
    }

    [Test]
    public static void DynamicRules_MergeBySpecificityNotSourceOrder()
    {
        var root = Load("a.test:hover { color: green } a:hover { color: red }",
            "<p><a id='a' class='test' href='http://test/x' style='display:inline-block;height:30px'>link</a></p>");
        var a = ById(root, "a");
        HoverOver(root, a);
        True(Color(a) == Green, $"the more specific a.test:hover must win, got {Color(a)}");
    }

    [Test]
    public static void StyleAttribute_BeatsANormalDynamicRule()
    {
        var root = Load("a:hover { color: green } b:hover { color: green !important }",
            "<p><a id='a' href='http://test/x' style='color: blue; display:inline-block; height:30px'>link</a> " +
            "<b id='b' style='color: blue; display:inline-block; height:30px'>bold</b></p>");
        var a = ById(root, "a");
        HoverOver(root, a);
        True(Color(a) == Blue, $"the style attribute outranks a normal :hover declaration, got {Color(a)}");
        var b = ById(root, "b");
        HoverOver(root, b);
        True(Color(b) == Green, $"an !important :hover declaration outranks a normal style attribute, got {Color(b)}");
    }

    /// <summary>The colour of #t at rest and while focused, after a script ran on it.</summary>
    private static (SKColor AtRest, SKColor Focused) FocusColors(string css, string style, string script, string color = "color")
    {
        var page = Parser.ParseChildPage($"<!DOCTYPE html><style>{css}</style><body><div id=t tabindex=0 style='{style}'><b id=c>x</b></div></body>",
            isSrcdoc: true, "http://test/", 800, 600);
        PseudoClassState.SetFocus(null);
        page.Engine!.RawEngine.Execute($"{{ const el = document.getElementById('t'); {script} }}");
        Drawer.Draw(800, 600, page.Root, new Viewport { ViewportHeight = 600 });
        var t = ById(page.Root, "t");
        SKColor Read() => color == "color" ? Color(t) : t.GetBackgroundColor();
        var rest = Read();
        PseudoClassState.SetFocus(t);
        var focused = Read();
        if (color == "color") True(Color(ById(page.Root, "c")) == focused, $"{script}: the child inherits {focused}, got {Color(ById(page.Root, "c"))}");
        PseudoClassState.SetFocus(null);
        True(Read() == rest, $"{script}: the resting colour returns, got {Read()}");
        return (rest, focused);
    }

    [Test]
    public static void ScriptedInlineStyle_CascadesAgainstDynamicRules()
    {
        // CSS 2.1 §6.4.3: the style attribute, as it is now, beats a normal :focus rule.
        const string rule = "#t:focus { color: green }";
        void Colors(SKColor rest, SKColor focused, string css, string style, string script)
        {
            var got = FocusColors(css, style, script);
            True(got == (rest, focused), $"style='{style}' {css} {script}: expected {rest}/{focused}, got {got}");
        }
        Colors(Blue, Blue, rule, "color:blue", "");
        Colors(Blue, Blue, rule, "", "el.style.color = 'blue';");
        Colors(Blue, Blue, rule, "", "el.setAttribute('style', 'color:blue');");
        Colors(SKColors.Black, Green, rule, "color:blue", "el.style.color = '';");
        Colors(SKColors.Black, Green, rule, "color:blue", "el.removeAttribute('style');");
        Colors(SKColors.Black, Green, rule, "", "el.style.color = 'blue'; el.style.color = '';");
        // An unrelated declaration takes nothing from the rule.
        Colors(SKColors.Black, Green, rule, "", "el.style.width = '50px';");
        // §6.4.2: !important, on either side.
        Colors(Blue, Green, "#t:focus { color: green !important }", "", "el.style.color = 'blue';");
        Colors(Blue, Blue, "#t:focus { color: green !important }", "", "el.style.setProperty('color', 'blue', 'important');");
        // An invalid value declares nothing.
        Colors(SKColors.Black, Green, rule, "color:bogus", "");
        // A static rule that outranks the dynamic one still does.
        Colors(Blue, Blue, rule + " #t#t { color: blue }", "color:red", "el.style.color = '';");
    }

    [Test]
    public static void ScriptedInlineShorthand_CascadesAgainstDynamicRules()
    {
        const string rule = "#t:focus { background: green }";
        True(FocusColors(rule, "", "el.style.background = 'blue';", "background") == (Blue, Blue), "an inline shorthand beats the rule's");
        True(FocusColors(rule, "", "el.style.backgroundColor = 'blue';", "background") == (Blue, Blue), "so does its longhand");
        True(FocusColors(rule, "background:blue", "el.style.background = '';", "background").Focused == Green, "removed, the rule applies");
        // 'text-decoration' reaches the painter through longhands as well.
        var page = Parser.ParseChildPage("<!DOCTYPE html><style>#t:focus{text-decoration:underline}</style><body><a id=t>x</a></body>",
            isSrcdoc: true, "http://test/", 800, 600);
        page.Engine!.RawEngine.Execute("document.getElementById('t').style.textDecoration = 'none';");
        var t = ById(page.Root, "t");
        PseudoClassState.SetFocus(t);
        True(t.DynamicStyles()?.Keys.Any(prop => prop.StartsWith("text-decoration")) != true, "inline 'none' leaves nothing of the rule's underline");
        page.Engine!.RawEngine.Execute("document.getElementById('t').style.textDecoration = '';");
        True(t.DynamicStyles()?.Keys.Any(prop => prop.StartsWith("text-decoration")) == true, "the underline returns");
        page.Engine!.RawEngine.Execute("const s = document.getElementById('t').style; s.textDecoration = 'underline red'; globalThis.got = s.textDecoration;");
        Equal("underline red", page.Engine!.RawEngine.Evaluate("got").ToString());
        PseudoClassState.SetFocus(null);
    }

    [Test]
    public static void ScriptedInlineStyle_LeavesNoFocusValueBehind()
    {
        // Removing the declaration while the state holds shows the rule's value, which must go
        // again with the state, on the element and on what inherits from it.
        foreach (var state in new[] { "focus", "hover", "active" })
        {
            var root = Load($"#t:{state} {{ font-size: 30px; letter-spacing: 5px }}",
                "<div id=t style='font-size:20px; letter-spacing:2px'><i id=i><b id=c>x</b></i></div>");
            var (t, c) = (ById(root, "t"), ById(root, "c"));
            var box = t.Box.BorderBox;
            if (state == "focus") PseudoClassState.SetFocus(t);
            else if (state == "hover") PseudoClassState.UpdateHover(root, box.Left + 2, box.Top + 2);
            else PseudoClassState.SetActive(root, box.Left + 2, box.Top + 2);
            True((t.GetFontSize(), c.GetFontSize()) == (20f, 20f), $"{state}: the inline size wins, got {(t.GetFontSize(), c.GetFontSize())}");
            root.OwningDocument!.Engine!.RawEngine.Execute("const s = document.getElementById('t').style; s.fontSize = ''; s.letterSpacing = '';");
            True((t.GetFontSize(), c.GetFontSize()) == (30f, 30f), $"{state}: the rule's size shows, got {(t.GetFontSize(), c.GetFontSize())}");
            True((t.GetLetterSpacing(), c.GetLetterSpacing()) == (5f, 5f), $"{state}: the rule's spacing shows, got {(t.GetLetterSpacing(), c.GetLetterSpacing())}");
            PseudoClassState.SetFocus(null);
            PseudoClassState.ClearHover();
            PseudoClassState.ClearActive();
            True((t.GetFontSize(), c.GetFontSize()) == (16f, 16f), $"{state} over: the initial size, got {(t.GetFontSize(), c.GetFontSize())}");
            True((t.GetLetterSpacing(), c.GetLetterSpacing()) == (0f, 0f), $"{state} over: no spacing, got {(t.GetLetterSpacing(), c.GetLetterSpacing())}");
        }
    }

    [Test]
    public static void ScriptedInlineStyle_CascadesAgainstDynamicRulesInXhtml() =>
        // The elements of an XML document have no style object that follows the attribute.
        GeneratedContentTests.WithXhtmlPage("<style>#t:focus { color: green }</style>", "<body><p id=\"t\" style=\"color:blue\">x</p></body>", page =>
        {
            var t = ById(page.Root, "t");
            PseudoClassState.SetFocus(t);
            True(Color(t) == Blue, $"the style attribute wins, got {Color(t)}");
            page.Engine!.RawEngine.Execute("document.getElementById('t').style.color = ''");
            True(Color(t) == Green, $"removed, the rule applies, got {Color(t)}");
            page.Engine!.RawEngine.Execute("document.getElementById('t').style.color = 'blue'");
            True(Color(t) == Blue, $"written again, it wins, got {Color(t)}");
            PseudoClassState.SetFocus(null);
        });

    /// <summary>Checks #t's colour at rest, hovered and at rest again, after a script ran. With
    /// <paramref name="hoverFirst"/> the script runs while the pointer is over #at.</summary>
    private static void HoverColors(SKColor rest, SKColor hovered, string css, string body, string script, string at = "t", bool hoverFirst = false)
    {
        var root = Load(css + " div, p { height: 40px }", body);
        var what = $"{css} | {body} | {script}{(hoverFirst ? " (while hovered)" : "")}";
        void Run()
        {
            root.OwningDocument!.Engine!.RawEngine.Execute($"{{ const at = document.getElementById('{at}'); {script} }}");
            Drawer.Draw(800, 600, root, new Viewport { ViewportHeight = 600 });
        }
        if (hoverFirst) HoverOver(root, ById(root, at));
        Run();
        if (!hoverFirst)
        {
            True(Color(ById(root, "t")) == rest, $"{what}: at rest expected {rest}, got {Color(ById(root, "t"))}");
            HoverOver(root, ById(root, at));
        }
        True(Color(ById(root, "t")) == hovered, $"{what}: hovered expected {hovered}, got {Color(ById(root, "t"))}");
        PseudoClassState.ClearHover();
        True(Color(ById(root, "t")) == rest, $"{what}: at rest again expected {rest}, got {Color(ById(root, "t"))}");
    }

    [Test]
    public static void ScriptedClass_StartsAndStopsDynamicRules()
    {
        foreach (var hoverFirst in new[] { false, true })
        {
            void Colors(SKColor rest, SKColor hovered, string css, string body, string script, string at = "t") =>
                HoverColors(rest, hovered, css, body, script, at, hoverFirst);
            var black = SKColors.Black;
            Colors(black, Green, ".a:hover { color: green }", "<div id=t>x</div>", "at.className = 'a'");
            Colors(black, black, ".a:hover { color: green }", "<div id=t class=a>x</div>", "at.className = ''");
            Colors(black, Green, "[data-on]:hover { color: green }", "<div id=t>x</div>", "at.setAttribute('data-on', '')");
            // The class may sit on an ancestor or an earlier sibling.
            Colors(black, Green, ".a:hover p { color: green }", "<div id=o><p id=t>x</p></div>", "at.className = 'a'", "o");
            Colors(black, black, ".a:hover p { color: green }", "<div id=o class=a><p id=t>x</p></div>", "at.className = ''", "o");
            Colors(black, Green, ".a:hover + p { color: green }", "<div id=o>o</div><p id=t>x</p>", "at.className = 'a'", "o");
            Colors(black, Green, ".a p:hover { color: green }", "<div id=o><p id=t>x</p></div>", "document.getElementById('o').className = 'a'");
            // §6.4: the rule still competes with the static ones, those of the new class included.
            Colors(Blue, Blue, "div:hover { color: green } .a.a { color: blue }", "<div id=t>x</div>", "at.className = 'a'");
            Colors(Blue, Green, ".a:hover { color: green } .a { color: blue }", "<div id=t>x</div>", "at.className = 'a'");
            Colors(Blue, Green, "* { color: blue } div:hover { color: green } #t.a:hover { color: red }", "<div id=t>x</div>", "at.className = 'b'");
            Colors(Blue, Blue, ".a:hover { color: green }", "<div id=t style='color:blue'>x</div>", "at.className = 'a'");
            Colors(black, Green, "@media screen { .a:hover { color: green } }", "<div id=t>x</div>", "at.className = 'a'");
            Colors(black, black, "@media screen { .a:hover { color: green } }", "<div id=t class=a>x</div>", "at.className = ''");
        }
    }

    [Test]
    public static void ScriptedElements_TakeDynamicRules()
    {
        const string rule = "p:hover { color: green }";
        var black = SKColors.Black;
        void Colors(SKColor hovered, string css, string body, string script) => HoverColors(black, hovered, css, body, script);
        Colors(Green, rule, "<div id=o></div>", "const p = document.createElement('p'); p.id = 't'; p.textContent = 'x'; document.getElementById('o').appendChild(p)");
        Colors(Green, ".a:hover { color: green }", "<div id=o></div>", "const p = document.createElement('p'); p.id = 't'; p.className = 'a'; p.textContent = 'x'; document.body.insertBefore(p, document.getElementById('o'))");
        Colors(Green, rule, "<div id=o></div>", "document.getElementById('o').innerHTML = '<p id=t>x</p>'");
        Colors(Green, rule, "<div id=o></div>", "document.getElementById('o').insertAdjacentHTML('beforeend', '<p id=t>x</p>')");
        Colors(Green, rule, "<p id=s>x</p>", "const c = document.getElementById('s').cloneNode(true); c.id = 't'; document.body.appendChild(c)");
        Colors(Green, rule, "<div id=o><p>x</p></div>", "const c = document.getElementById('o').cloneNode(true); c.id = 'c'; c.firstChild.id = 't'; document.body.appendChild(c)");
        Colors(Green, "@media screen { p:hover { color: green } }", "<div id=o></div>", "const p = document.createElement('p'); p.id = 't'; p.textContent = 'x'; document.body.appendChild(p)");
        // A rule in a sheet the script adds.
        Colors(Green, "", "<p id=t>x</p>", "const s = document.createElement('style'); s.textContent = 'p:hover { color: green }'; document.head.appendChild(s)");
    }

    [Test]
    public static void BareDynamicPseudoClass_MatchesAnyElementAfterACombinator()
    {
        var black = SKColors.Black;
        void Colors(SKColor hovered, string css, string body = "<div class=m id=o><p id=t>x</p></div>", string at = "t") =>
            HoverColors(black, hovered, css, body, "", at);
        Colors(Green, ".m :hover { color: green }");
        Colors(Green, ".m > :hover { color: green }");
        Colors(Green, ".m>:hover{color:green}");
        Colors(Green, ".m > :hover:not(.z) { color: green }");
        Colors(Green, ":hover > p { color: green }");
        Colors(Green, ".z, .m :hover { color: green }");
        Colors(Green, ":hover, .z { color: green }");
        Colors(Green, "@media screen { .m :hover { color: green } }");
        Colors(black, ".z :hover { color: green }");
        Colors(black, ".m :hover { color: green }", "<div id=o><p id=t class=m>x</p></div>");
        Colors(Green, ":hover + p { color: green }", "<div id=o>o</div><p id=t>x</p>", "o");
        // :link and :lang() alone after a combinator are universal too.
        True(Color(ById(Load(".m :lang(fr) { color: green }", "<div class=m><p id=t lang=fr>x</p></div>"), "t")) == Green, ".m :lang(fr)");
        True(Color(ById(Load(".m :lang(fr) { color: green }", "<p id=t class=m lang=fr>x</p>"), "t")) == black, ".m itself is no descendant of .m");
        True(Color(ById(Load(".m :link { color: green }", "<p class=m><a id=t href='http://test/x'>x</a></p>"), "t")) == Green, ".m :link");
        True(Color(ById(Load(".m :link { color: green }", "<p><a id=t class=m href='http://test/x'>x</a></p>"), "t")) != Green, "a.m itself is no descendant of .m");
    }

    [Test]
    public static void ScriptedClass_TestsMediaRulesAgainstTheResizedViewport()
    {
        var root = Load("@media (max-width: 500px) { .a:hover { color: green } }", "<div id=t>x</div>");
        var t = ById(root, "t");
        root.ReapplyMediaStyles(400, 600);
        root.OwningDocument!.Engine!.RawEngine.Execute("document.getElementById('t').className = 'a'");
        HoverOver(root, t);
        True(Color(t) == Green, $"400px wide: expected green, got {Color(t)}");
        root.ReapplyMediaStyles(800, 600);
        True(Color(t) != Green, "800px wide: the rule does not apply");
        PseudoClassState.ClearHover();
    }

    [Test]
    public static void ScriptedClass_ChangesDynamicPseudoElements()
    {
        var root = Load(".a:hover::before { content: 'B' }", "<div id=t>x</div>");
        var t = ById(root, "t");
        root.OwningDocument!.Engine!.RawEngine.Execute("document.getElementById('t').className = 'a'");
        bool Shown()
        {
            Drawer.Draw(800, 600, root, new Viewport { ViewportHeight = 600 });
            return t.Children.Any(child => child.DisplayText == "B");
        }
        True(!Shown(), "not hovered");
        HoverOver(root, t);
        True(Shown(), "hovered: the ::before box appears");
        PseudoClassState.ClearHover();
        True(!Shown(), "the pointer left: it goes");
    }

    [Test]
    public static void ScriptedClass_LeavesNoHoverValueBehind()
    {
        var root = Load("#t:hover { font-size: 30px } .a { letter-spacing: 1em }", "<div id=t><b id=c>x</b></div>");
        var (t, c) = (ById(root, "t"), ById(root, "c"));
        HoverOver(root, t);
        root.OwningDocument!.Engine!.RawEngine.Execute("document.getElementById('t').className = 'a'");
        True((t.GetFontSize(), c.GetFontSize()) == (30f, 30f), $"still hovered, got {(t.GetFontSize(), c.GetFontSize())}");
        PseudoClassState.ClearHover();
        True((t.GetFontSize(), c.GetFontSize()) == (16f, 16f), $"no hovered size stays, got {(t.GetFontSize(), c.GetFontSize())}");
        True(c.GetLetterSpacing() == 16f, $"1em of the resting size, got {c.GetLetterSpacing()}");
    }

    [Test]
    public static void ScriptedInlineStyle_ChangesTheFocusedElementAtOnce()
    {
        // The style changes while the state holds, as in a focus handler.
        var page = Parser.ParseChildPage("<!DOCTYPE html><style>#t:focus { color: green }</style><body><div id=t><i id=i><b id=c>x</b></i></div></body>",
            isSrcdoc: true, "http://test/", 800, 600);
        Drawer.Draw(800, 600, page.Root, new Viewport { ViewportHeight = 600 });
        var (t, c) = (ById(page.Root, "t"), ById(page.Root, "c"));
        PseudoClassState.SetFocus(t);
        void Run(string script, SKColor own, SKColor inherited)
        {
            page.Engine!.RawEngine.Execute(script);
            True(Color(t) == own && Color(c) == inherited, $"{script}: expected {own}/{inherited}, got {Color(t)}/{Color(c)}");
        }
        Run("", Green, Green);
        Run("document.getElementById('t').style.color = 'blue'", Blue, Blue);
        Run("document.getElementById('t').style.color = ''", Green, Green);
        Run("document.getElementById('i').style.color = 'blue'", Green, Blue);
        Run("document.getElementById('i').style.color = ''", Green, Green);
        PseudoClassState.SetFocus(null);
    }

    [Test]
    public static void Lang_IgnoresANoNamespaceXmlLangInHtml()
    {
        // xml-lang-selectors-002: in an HTML document 'xml:lang' is an ordinary attribute in
        // no namespace and sets no language, so ':lang(ch)' must not match; 'lang' does.
        var root = Load(":lang(ch) { background: red }",
            "<p id='x' xml:lang='ch'>no red</p><p id='l' lang='ch'>red</p>");
        True(!(ById(root, "x").TryResolveStyle("background-color", out var x) && IsRed(x)),
            $"xml:lang in HTML set a language: background-color '{x}'");
        True(ById(root, "l").TryResolveStyle("background-color", out var l) && IsRed(l),
            $"lang='ch' must match :lang(ch): background-color '{l}'");
    }

    private static bool IsRed(string value) =>
        value.Trim() == "red" || value.Replace(" ", "").StartsWith("rgba(255,0,0,", StringComparison.Ordinal) ||
        value.Replace(" ", "") == "rgb(255,0,0)";

    [Test]
    public static void Tab_FollowsTheSequentialFocusNavigationOrder()
    {
        // HTML 6.6.3: positive tabindex ascending, then tabindex 0 and natively focusable
        // elements in tree order; negative tabindex, disabled controls and unrendered
        // elements are skipped.
        var root = Load("", "<a id='l' href='http://test/x'>link</a> <input id='i'> <span id='z' tabindex='0'>z</span> " +
            "<button id='off' disabled>off</button> <div id='neg' tabindex='-1'>neg</div> " +
            "<span id='two' tabindex='2'>2</span> <span id='one' tabindex='1'>1</span> <a id='hidden' href='x' style='display:none'>h</a>");
        var order = BrowserWindow.SequentialFocusOrder(root).Select(n => n.Attributes.GetValueOrDefault("id")).ToList();
        Equal("one,two,l,i,z", string.Join(",", order));
    }

    [Test]
    public static void HoverRules_ReachThePseudoElements()
    {
        // §5.11.3 with §5.12: content-178, first-letter-selector-029, first-line-selector-017.
        var root = Load("div { width: 200px; font: 20px/30px Arial } div:hover:before { content: 'PASS' }" +
            "div:hover:first-letter { color: green } div:hover:first-line { color: blue } p:hover:after { content: 'no' }",
            "<div id='t'>text</div><p id='p'>other</p>");
        BoxEngine.Layout(root, 800, 600);
        var target = ById(root, "t");
        IEnumerable<LayoutNode> Walk(LayoutNode n) => n.Children.SelectMany(Walk).Prepend(n);
        string Tags() => string.Join(" ", Walk(root).Select(n => n.TagName).Where(t => t.StartsWith("#pseudo")));
        Equal("", Tags());
        True(target.FirstLineStyles is null, "no first-line rule matches yet");

        var box = target.Box.BorderBox;
        PseudoClassState.UpdateHover(root, box.Left + 2, box.Top + 2);
        BoxEngine.Layout(root, 800, 600);
        Equal("#pseudo-before #pseudo-first-letter", Tags());
        Equal("P", Walk(root).First(n => n.TagName == "#pseudo-first-letter").DisplayText);
        True(target.FirstLineStyles?.ContainsKey("color") == true, "the first-line rule matches");

        PseudoClassState.ClearHover();
        BoxEngine.Layout(root, 800, 600);
        Equal("", Tags());
        Equal("text", string.Concat(Walk(target).Select(n => n.DisplayText)));
        True(target.FirstLineStyles is null, "the first-line rule no longer matches");
    }
}
