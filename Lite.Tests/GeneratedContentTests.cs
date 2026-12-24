using Lite;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>CSS 2.1 §12.1 generated boxes: a ::before/::after is an inline box of its own, so the
/// non-inherited properties of the originating element (here a table cell's UA
/// 'vertical-align: middle') must not leak into it (§10.8.1: the initial value is 'baseline').</summary>
public static class GeneratedContentTests
{
    [Test]
    public static void BeforeInATableCell_IsBaselineAlignedNotMiddle()
    {
        // content-037: the green "PASS PASS" of `td:before` sat 2px below the reference cell's
        // text because the pseudo read the cell's 'middle' as its own vertical-align.
        var (pseudo, cell) = BeforeInCell("");
        True(pseudo.GetVerticalAlign() == VerticalAlignType.Baseline,
            $"pseudo aligns {pseudo.GetVerticalAlign()}");
        True(cell.Box.ContentBox.Height < 18f,
            $"the cell's line box grew to {cell.Box.ContentBox.Height}");
    }

    [Test]
    public static void BeforeDeclaringVerticalAlign_KeepsItsOwnValue()
    {
        // The default only applies when the pseudo rule says nothing: an authored
        // 'vertical-align' on ::before still wins (§12.1: the pseudo-element's own declarations).
        var (pseudo, _) = BeforeInCell("vertical-align: top;");
        True(pseudo.GetVerticalAlign() == VerticalAlignType.Top,
            $"pseudo aligns {pseudo.GetVerticalAlign()}");
    }

    [Test]
    public static void InsideMarker_IsTheFirstInlineChildOfTheItem()
    {
        // §12.5.1: for 'list-style-position: inside' the marker box is the first inline box of
        // the principal block box — before ::before and before the content.
        var item = Find(Parse("<ol><li>one</li></ol>", "li { list-style-position: inside; }"), "LI")!;
        True(item is not null, "no LI");
        True(item.Children.Count > 0 && item.Children[0].TagName == "#pseudo-marker",
            string.Join(",", item.Children.Select(c => c.TagName)));
        True(item.Children[0].DisplayText.StartsWith("1. "), item.Children[0].DisplayText);
    }

    [Test]
    public static void FloatedListItemWithText_IsNotTreatedAsEmpty()
    {
        // The out-of-flow exclusion is for the item's DESCENDANTS: a floated list item with its
        // own text has content, so it takes no zero-width marker slot and its text still lays
        // out and paints (list-style-image-005 lost its 'TEST').
        var item = Find(Parse("<div>TEST</div>", "div { display: list-item; list-style: square; float: left; }"), "DIV")!;
        True(item is not null, "no DIV");
        True(!item.Children.Any(c => c.TagName == "#pseudo-marker"),
            string.Join(",", item.Children.Select(c => $"{c.TagName}:{c.DisplayText}")));
        True(item.DisplayText == "TEST", $"own text '{item.DisplayText}'");
    }

    [Test]
    public static void EmptyOutsideListItem_HasItsMarkerLineBox()
    {
        // An empty list item is one marker line tall (§12.5.1: the marker box is an inline box of
        // the item), so its outside marker lands where the reference puts it — an empty <li> is
        // not a zero-height box (list-style-applies-to-012/014).
        var item = Find(Parse("<div></div>", "div { display: list-item; list-style: square; }"), "DIV")!;
        True(item is not null, "no DIV");
        True(item.Children.Any(c => c.TagName == "#pseudo-marker"), "marker child missing");
        True(item.Box.ContentBox.Height > 10f, $"item height {item.Box.ContentBox.Height}");
    }

    [Test]
    public static void FirstLetter_DoesNotConsumeTheListMarker()
    {
        // §12.5.1 puts the marker before the content, so `li::first-letter` styles the item's own
        // first letter, not the bullet.
        var item = Find(Parse("<ol><li>alfa</li></ol>",
            "li { list-style-position: inside; } li:first-letter { color: red; }"), "LI")!;
        var letter = Find(item, "#pseudo-first-letter");
        True(letter is not null, "no ::first-letter box");
        Equal("a", letter!.DisplayText);
    }

    [Test]
    public static void CellText_IsBaselineAlignedNextToASpan()
    {
        // §17.5.4: the cell's 'middle' aligns its content in the row, it is not an inline value
        // for the cell's anonymous text. The reference of first-letter-selector-007 puts a span
        // beside the cell's text; both must share the baseline.
        var cell = Find(Parse("<table><tr><td><span>F</span>iller Text</td></tr></table>",
            "td { vertical-align: middle; }"), "TD")!;
        var text = Find(cell, "#text")!;
        True(text.GetVerticalAlign() == VerticalAlignType.Baseline,
            $"cell text aligns {text.GetVerticalAlign()}");
    }

    [Test]
    public static void FirstLetterTail_IsBaselineAlignedInATableCell()
    {
        // The split-off tail is an inline box of its own, so the cell's 'middle' must not reach
        // it either (first-letter-selector-007).
        var cell = Find(Parse("<table><tr><td>Filler Text</td></tr></table>",
            "td { vertical-align: middle; } td:first-letter { color: green; }"), "TD")!;
        var letter = Find(cell, "#pseudo-first-letter");
        var tail = Find(cell, "#text");
        True(letter is not null && tail is not null, "first-letter split missing");
        True(tail!.GetVerticalAlign() == VerticalAlignType.Baseline,
            $"tail aligns {tail.GetVerticalAlign()}");
    }

    [Test]
    public static void ContentUrl_PaintsTheGeneratedImage()
    {
        // §12.2: 'content: url(...)' makes the pseudo box a REPLACED element, so its bitmap must
        // paint through the image path (content-004's green square). The parser fetch is covered
        // by the conformance case; this pins the paint path by handing the box a bitmap.
        var root = Parse("<div></div>", "div:before { content: ''; }");
        var pseudo = Find(root, "#pseudo-before");
        True(pseudo is not null, "the pseudo box is missing");
        using var image = new SkiaSharp.SKBitmap(4, 4);
        image.Erase(new SkiaSharp.SKColor(0, 128, 0));
        pseudo!.Image = image;
        Lite.Layout.BoxEngine.Layout(root, 40, 40);
        using var bitmap = Drawer.DrawToBitmap(40, 40, root, new Viewport { ViewportHeight = 40 });
        var painted = false;
        for (var y = 0; y < 40 && !painted; y++)
        for (var x = 0; x < 40 && !painted; x++)
            if (bitmap.GetPixel(x, y) != SkiaSharp.SKColors.White) painted = true;
        True(painted, "the content image painted nothing");
    }

    [Test]
    public static void AnchorAsAListItem_PaintsItsMarker()
    {
        // list-style-applies-to-009: the A tag has a dedicated paint path, which had no marker;
        // `a { display: list-item }` must paint its bullet like any list item box.
        var root = Parse("<a style=\"display: list-item\"></a>", "body { margin: 0 0 0 20px }");
        using var bitmap = Drawer.DrawToBitmap(40, 40, root, new Viewport { ViewportHeight = 40 });
        var ink = false;
        for (var y = 0; y < 40 && !ink; y++)
        for (var x = 0; x < 40 && !ink; x++)
            if (bitmap.GetPixel(x, y) != SkiaSharp.SKColors.White) ink = true;
        True(ink, "the anchor's list marker painted nothing");
    }

    [Test]
    public static void GeneratedBox_InheritsAPresentationalHint()
    {
        // content-145: the body's HTML text="green" hint is an inherited colour; the ::before
        // shares the Style object, not the hint override, so it must be copied explicitly.
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>body:before { content: 'x' }</style></head>" +
            "<body text=\"green\">text</body></html>", isSrcdoc: true, "http://test/", 800, 600);
        var pseudo = Find(page.Root, "#pseudo-before")!;
        True(pseudo.GetColor() == new SkiaSharp.SKColor(0, 128, 0), pseudo.GetColor().ToString());
    }

    [Test]
    public static void GeneratedBox_HasItsOwnDeclaredBorders_NotTheHosts()
    {
        // CSS 2.1 §8.5 / §12.1: a generated box's borders are its own declarations or the initial
        // values ('none', 'medium', its own 'color'), never its host's. Every generated box used
        // to have its borders suppressed outright, so 'div:before { border-style: solid }'
        // painted none (before/after-inheritable-002).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><style>body{margin:0;font-size:20px} #a{border:15px solid blue;color:green}" +
            " #a:before{border-color:orange;border-style:solid;content:'PASS'}" +
            " #b{border:6px solid blue} #b:before{content:'x'}</style>" +
            "<div id=\"a\"></div><div id=\"b\">host</div>", isSrcdoc: true, "http://test/", 300, 200);
        LayoutNode? ById(LayoutNode n, string id) => n.Id == id ? n : n.Children.Select(c => ById(c, id)).FirstOrDefault(f => f is not null);
        var declared = Find(ById(page.Root, "a")!, "#pseudo-before")!;
        var w = declared.GetBorderWidth();
        True(w.Top == 3f && w.Right == 3f && w.Bottom == 3f && w.Left == 3f,
            $"a declared 'border-style: solid' takes the initial 'medium' width, got {w.Top},{w.Right},{w.Bottom},{w.Left}");
        True(declared.GetBorderTopColor() == new SkiaSharp.SKColor(255, 165, 0), declared.GetBorderTopColor().ToString());
        var undeclared = Find(ById(page.Root, "b")!, "#pseudo-before")!;
        var u = undeclared.GetBorderWidth();
        True(u.Top == 0f && u.Right == 0f && u.Bottom == 0f && u.Left == 0f,
            $"a generated box must not take its host's border, got {u.Top},{u.Right},{u.Bottom},{u.Left}");

        BoxEngine.Layout(page.Root, 300, 200);
        using var bitmap = Drawer.DrawToBitmap(300, 200, page.Root, new Viewport { ViewportHeight = 200 });
        var orange = 0;
        for (var y = 0; y < 200; y++)
            for (var x = 0; x < 300; x++)
                if (bitmap.GetPixel(x, y) == new SkiaSharp.SKColor(255, 165, 0)) orange++;
        True(orange > 0, "the ::before box's orange border must paint");
    }

    [Test]
    public static void InsideMarker_DoesNotPaintItsItemsBackgroundOverItsFigure()
    {
        // §12.5.1/§14.2 (list-style-position-011/012): the marker box's background is transparent,
        // not its item's. The marker slot painted the item's silver over the blue disc.
        var root = Parse("<div id='t'>T</div>",
            "body{margin:0} #t{display:list-item;list-style-position:inside;background:silver;color:blue;font-size:85px}");
        using var bitmap = Drawer.DrawToBitmap(300, 200, root, new Viewport { ViewportHeight = 200 });
        var blue = 0;
        for (var y = 0; y < 100; y++)
        for (var x = 0; x < 55; x++)
        {
            var c = bitmap.GetPixel(x, y);
            if (c.Blue > 200 && c.Red < 60 && c.Green < 60) blue++;
        }
        True(blue > 100, $"the inside disc paints over the item's background, got {blue} blue pixels");
    }

    [Test]
    public static void GeneratedListItem_GetsAMarkerBoxThatLayoutSizes()
    {
        // §12.5/§12.5.1 (list-style-position-014/016): a floated ::before with 'display: list-item'
        // and an inside marker shrinks to its marker and text. Without a marker box it shrank to
        // the text alone, and the painter's marker pushed that text over what follows.
        var withMarker = Parse("<div id='t'>X</div>",
            "body{margin:0;font-size:40px} #t::before{content:'T';display:list-item;float:left;list-style-position:inside}");
        var noMarker = Parse("<div id='t'>X</div>",
            "body{margin:0;font-size:40px} #t::before{content:'T';display:list-item;float:left;list-style:none}");
        var w = Find(withMarker, "#pseudo-before")!;
        var n = Find(noMarker, "#pseudo-before")!;
        True(Find(w, "#pseudo-marker") is not null, "the generated list item has a marker box");
        True(w.Box.BorderBox.Width > n.Box.BorderBox.Width + 10f,
            $"the float is wider by its marker ({n.Box.BorderBox.Width} without), got {w.Box.BorderBox.Width}");
    }

    [Test]
    public static void GeneratedListItem_TextKeepsItsOwnColour()
    {
        // §6.2.1 (list-style-position-012/014/016): the text an inside-marker item moves into a
        // #text child inherits the generated box's own 'color', not its host's.
        var root = Parse("<div id='t'>X</div>",
            "#t{color:blue} #t::before{content:'T';display:list-item;list-style-position:inside;color:yellow}");
        var pseudo = Find(root, "#pseudo-before")!;
        var text = pseudo.Children.First(c => c.TagName == "#text");
        True(text.GetColor() == new SkiaSharp.SKColor(255, 255, 0), $"the generated text is yellow, got {text.GetColor()}");
    }

    [Test]
    public static void OutsideMarker_FallsBackPerCharacterLikeText()
    {
        // §15.3 (list-style-type-012): the 'georgian' marker "\u10D0." paints in the face that has
        // the glyph, as the same characters do in a line of text, not as the primary face's
        // missing-glyph box.
        var marker = Parse("<div>&nbsp;</div>",
            "body{margin:0 0 0 100px;font:20px Arial} div{display:list-item;list-style-type:georgian}");
        var text = Parse("<span>\u10D0.</span>", "body{margin:0 0 0 40px;font:20px Arial}");
        static (int L, int R) Ink(LayoutNode root, int x0, int x1)
        {
            using var bmp = Drawer.DrawToBitmap(200, 40, root, new Viewport { ViewportHeight = 40 });
            int l = int.MaxValue, r = -1;
            for (var y = 0; y < 40; y++)
            for (var x = x0; x < x1; x++)
                if (bmp.GetPixel(x, y).Red < 128) { l = Math.Min(l, x); r = Math.Max(r, x); }
            return (l, r);
        }
        var (ml, mr) = Ink(marker, 0, 100);
        var (tl, tr) = Ink(text, 40, 100);
        True(mr >= 0 && tr >= 0, "both paint ink");
        True(Math.Abs((mr - ml) - (tr - tl)) <= 1, $"the marker's ink is as wide as the text's ({tr - tl}px), got {mr - ml}px");
    }

    [Test]
    public static void OutsideMarker_SitsBesideTheFirstLineBoxAFloatShortened()
    {
        // §12.5.1/§9.5 (c565-list-pos-001's family): the outside marker belongs to the item's
        // first line box. When that line lies in a block child and a float shortens it, the
        // marker sits at the line box's start edge beside the float, not left of the item's
        // border box under the float.
        var root = Parse("<div id='f'></div><ul><li><p>X</p></li></ul>",
            "body{margin:0;font:20px Arial} #f{float:left;width:100px;height:60px}" +
            " ul{margin:0;padding:0 0 0 40px;list-style:disc outside} p{margin:0}");
        using var bitmap = Drawer.DrawToBitmap(300, 80, root, new Viewport { ViewportHeight = 80 });
        int Ink(int x0, int x1)
        {
            var n = 0;
            for (var y = 0; y < 30; y++)
            for (var x = x0; x < x1; x++)
                if (bitmap.GetPixel(x, y).Red < 128) n++;
            return n;
        }
        True(Ink(0, 40) == 0, $"no marker left of the item, under the float ({Ink(0, 40)} ink pixels)");
        True(Ink(60, 100) > 5, $"the marker sits beside the float, before the line's start ({Ink(60, 100)} ink pixels)");
    }

    [Test]
    public static void CounterInSquareStyle_PaintsTheListMarkersFigure()
    {
        // Ruling 18 (content-counter-004): 'counter(c, square)' renders the same filled square
        // as an inside 'list-style-type: square' marker, not the font's smaller U+25AA glyph.
        static SkiaSharp.SKRectI Ink(string body, string css)
        {
            var page = Parser.ParseChildPage("<!DOCTYPE html><style>body{margin:0;color:blue;font:16px sans-serif} " + css +
                "</style>" + body, isSrcdoc: true, "http://test/", 200, 100);
            BoxEngine.Layout(page.Root, 200, 100);
            using var bitmap = Drawer.DrawToBitmap(200, 100, page.Root, new Viewport { ViewportHeight = 100 });
            int l = 200, t = 100, r = -1, b = -1;
            for (var y = 0; y < 100; y++)
                for (var x = 0; x < 200; x++)
                {
                    var c = bitmap.GetPixel(x, y);
                    if (c.Blue > 128 && c.Red < 128) { l = Math.Min(l, x); t = Math.Min(t, y); r = Math.Max(r, x); b = Math.Max(b, y); }
                }
            return new SkiaSharp.SKRectI(l, t, r, b);
        }
        var counter = Ink("<div id='t'><span></span></div>",
            "#t{counter-reset:c} #t span{display:block;counter-increment:c} #t span:before{content:counter(c, square)}");
        var marker = Ink("<div><li></li></div>", "li{list-style:square inside}");
        True(counter.Right >= 0, "the counter's square must paint");
        True(counter == marker, $"the counter's square {counter} must match the marker's {marker}");
    }

    [Test]
    public static void Attr_FindsAnHtmlAttributeCaseInsensitively()
    {
        // content-attr-case-001: HTML attribute names are ASCII case-insensitive, so
        // `content: attr(Title)` reads the `title` attribute.
        var pseudo = Find(Parse("<div title=\"PASS\"></div>", "div:before { content: attr(Title); }"),
            "#pseudo-before");
        True(pseudo is not null, "no ::before");
        Equal("PASS", pseudo!.DisplayText);
    }

    [Test]
    public static void PseudoInherit_TakesTheHostsComputedValue()
    {
        // §6.2.1: 'inherit' on a generated box is the originating element's computed value.
        var root = Parse("<div>text</div>",
            "div { white-space: pre } div:before { content: 'a'; white-space: inherit }");
        var pseudo = Find(root, "#pseudo-before")!;
        True(pseudo.GetWhiteSpace() == WhiteSpace.Pre, pseudo.GetWhiteSpace().ToString());

        // first-letter-inherit-001: `div:first-letter { float: inherit }` floats the letter.
        var letter = Find(Parse("<div>text</div>", "div { float: left } div:first-letter { float: inherit }"),
            "#pseudo-first-letter")!;
        True(letter.GetFloat() == FloatType.Left, letter.GetFloat().ToString());
    }

    [Test]
    public static void CounterReset_RepeatedNameResetsOneInstance()
    {
        // §12.4: "If the same counter is specified more than once in the value of the
        // 'counter-reset' and 'counter-increment' properties, each reset/increment of the counter
        // is processed in the order specified" — the repeated name acts on the one instance this
        // declaration created (counters-root-000: `c 0 c 4 c 0` then `c 1 c 3` is 4, not 0.4.4.8).
        var root = Parse("<div><span class=\"c\"></span></div>",
            "html { counter-reset: c 0 c 4 c 0; counter-increment: c 1 c 3; } " +
            "body { counter-reset: c 3; counter-increment: c 5; } " +
            "span.c:before { content: counters(c, \".\"); }");
        Equal("4.8", Find(root, "#pseudo-before")!.DisplayText);
    }

    [Test]
    public static void HiddenElementsPseudo_DoesNotIncrement()
    {
        // §12.1/§12.4: a 'display: none' element generates no boxes, so its ::before does not
        // exist and cannot increment a counter either (counter-increment-display-004 renders
        // 1, 2, 3 with the hidden div's `div:before` skipped).
        var root = Parse("<div></div><div style=\"display: none\"></div><div></div><div></div>",
            "body { counter-reset: n; } div:before { counter-increment: n 1; content: counter(n); }");
        var texts = new List<string>();
        void Walk(LayoutNode node)
        {
            if (node.TagName == "#pseudo-before" && node.Parent?.GetDisplay() != DisplayType.None)
                texts.Add(node.DisplayText);
            foreach (var child in node.Children) Walk(child);
        }
        Walk(root);
        Equal("1,2,3", string.Join(",", texts));
    }

    [Test]
    public static void Attr_InGeneratedContent_FollowsAnAttributeChange()
    {
        // §12.2: attr(X) returns the attribute's value for the subject; a generated box reads it
        // as the document stands now, so an attribute set after load re-evaluates the text
        // (before-after-dynamic-attr-001: body's my-attr becomes "before" after onload).
        var root = Parse("<div id=\"d\" data-b=\"xyz\"></div>" +
                         "<script>var d = document.getElementById('d'); d.setAttribute('data-a', 'before');" +
                         "d.setAttribute('data-b', 'after!');</script>",
            "#d:before { content: attr(data-a); } #d:after { content: attr(data-b); }");
        var div = Find(root, "DIV");
        True(div is not null, "no DIV");
        Equal("before", Find(div!, "#pseudo-before")!.DisplayText);
        Equal("after!", Find(div!, "#pseudo-after")!.DisplayText);
    }

    [Test]
    public static void FirstLetter_PseudoTextTakesTheHostInheritedColor()
    {
        // §5.12.2: ::first-letter of a ::before applies to the generated text, and the split boxes
        // inherit from that pseudo box. Its own `color: green` lives in the pseudo's override
        // channel, which a #text child does not see (before-first-letter-selector-001 painted the
        // letter and its tail black).
        var root = Parse("<div></div>",
            "div:before { content: 'Filler Text'; color: green; } div:first-letter { font-size: 98px; }");
        var pseudo = Find(root, "#pseudo-before")!;
        var letter = Find(pseudo, "#pseudo-first-letter")!;
        True(letter.GetColor() == new SkiaSharp.SKColor(0, 128, 0), letter.GetColor().ToString());
        var tail = Find(pseudo, "#text")!;
        True(tail.GetColor() == new SkiaSharp.SKColor(0, 128, 0), tail.GetColor().ToString());
    }

    [Test]
    public static void OutsideMarker_OfAnItemWithAnEmptyBlockChild_AddsNoLineAboveIt()
    {
        // §12.5.1 places an outside marker outside the principal box; an in-flow block child is
        // content of the item even with no text, so the item gets no marker line of its own that
        // would push the block down (padding-left-applies-to-010's reference).
        var item = Find(Parse("<div id=item><div id=inner></div></div>",
            "#item { display: list-item; } #inner { height: 50px; }"), "DIV")!;
        True(item is not null, "no DIV");
        True(!item.Children.Any(c => c.TagName == "#pseudo-marker"),
            string.Join(",", item.Children.Select(c => c.TagName)));
        var inner = FindById(item, "inner")!;
        True(Math.Abs(inner.Box.BorderBox.Top - item.Box.ContentBox.Top) < 0.5f,
            $"inner block at {inner.Box.BorderBox.Top}, item content at {item.Box.ContentBox.Top}");
        True(Math.Abs(item.Box.ContentBox.Height - 50f) < 0.5f, $"item height {item.Box.ContentBox.Height}");
    }

    [Test]
    public static void FirstLetter_TakesItsLeadingPunctuationFromAnEarlierBox()
    {
        // §5.12.2: punctuation that precedes the first letter is part of ::first-letter, even when
        // it sits in another inline box: a ::before open-quote (first-letter-quote-002) or the
        // text of an enclosing inline (first-letter-quote-005).
        var quoted = Parse("<div><span>This is text</span></div>",
            "div:first-letter { color: green; } span:before { content: open-quote; } " +
            "span:after { content: close-quote; } span { quotes: '\"' '\"'; }");
        Equal("\"T", LettersIn(quoted));

        var nested = Parse("<div><a>\"<span>This is text</span>\"</a></div>",
            "div:first-letter { color: green; }");
        Equal("\"T", LettersIn(nested));
    }

    [Test]
    public static void FirstLetter_OfABeforesQuote_IsMadeAgainInARebuiltBefore()
    {
        // §5.12.2 / §6.4: first-letter-dynamic-001. The sheet that arrives after the parse brings
        // `:first-letter { color: green }`. The first letter is the quote of a ::before, and the
        // same sheet changes that ::before's ::after twin, so the element's boxes are rebuilt:
        // the letter must be made again, in the new box.
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>span:before { content: '\"'; } span:after { content: '\"'; }</style>" +
            "</head><body><p><span>Foo</span></p></body></html>", isSrcdoc: true, "http://test/", 800, 600);
        page.Engine!.RawEngine.Execute("var sheet = document.createElement('style'); document.getElementsByTagName('head')[0].appendChild(sheet);" +
                                       "sheet.textContent = ':after { border: 3px solid green; } :first-letter { color: green; }';");
        var p = Find(page.Root, "P")!;
        var letters = LettersInTree(p);
        Equal("\"F", string.Concat(letters.Select(l => l.DisplayText)));
        True(letters.All(l => l.GetColor() == new SkiaSharp.SKColor(0, 128, 0)),
            string.Join(",", letters.Select(l => $"{l.DisplayText}:{l.GetColor()}")));
        Equal("\"Foo\"", TextUnder(p));
    }

    [Test]
    public static void FirstLetter_SkipsAnOutOfFlowBox()
    {
        // §5.12.2: an absolutely positioned box is not on the first line, so the first letter is
        // the text run after it (first-letter-abspos).
        var root = Parse("<div><span>F</span>PASS</div>",
            "div::first-letter { color: green; } span { position: absolute; color: transparent; }");
        Equal("P", LettersIn(root));
    }

    [Test]
    public static void FirstLetter_IsRebuiltAfterADynamicTextChange()
    {
        // §5.12.2: the split is a function of the block's first-line text. nested-003 appends the
        // text after layout and nested-002 clears the block's own text so the letter moves into
        // the child; re-projection keeps the block's box, so the split must be rebuilt by hand.
        var appended = Parse("<div><span></span></div>" +
                             "<script>var s = document.getElementsByTagName('span')[0];" +
                             "document.body.offsetWidth;" +
                             "s.appendChild(document.createTextNode('This is text'));</script>",
            "div { color: black; } div:first-letter { color: green; }");
        Equal("T", LettersIn(appended));

        var cleared = Parse("<div>This is more text<span>This is text</span></div>" +
                            "<script>document.body.offsetWidth;" +
                            "document.getElementsByTagName('div')[0].firstChild.data = '';</script>",
            "div { color: black; } div:first-letter { color: green; }");
        Equal("T", LettersIn(cleared));
    }

    [Test]
    public static void FirstLetter_WhoseRuleStopsMatching_IsUndone()
    {
        // §5.12.2: the first letter is a function of the block's ::first-letter declarations as
        // well as of its text. An element styled at the parse kept those declarations after
        // `div.id = "y"` stopped matching `div#x:first-letter`, and re-split its new text into a
        // blue letter (first-letter-dynamic-003a floats it, -003b does not). The document is
        // served as XHTML, as those tests are: its script runs on the finished tree.
        foreach (var declarations in new[] { "color: blue; float: left;", "color: blue; float: none;" })
            WithXhtmlPage(
                $"<style>div#x:first-letter {{ {declarations} }}</style>",
                "<body><div id=\"x\">Need at least two letters here</div>" +
                "<script>document.body.offsetWidth; var d = document.getElementById('x'); d.id = 'y';" +
                "d.firstChild.data = 'Text';</script></body>",
                page =>
                {
                    var div = ById(page.Root, "y") ?? throw new Exception("no #y");
                    var letter = Find(div, "#pseudo-first-letter");
                    True(letter is null, $"a letter box '{letter?.DisplayText}' survived its rule");
                    True(div.FirstLetterStyles is not { Count: > 0 }, "the element kept its ::first-letter declarations");
                    Equal("Text", TextUnder(div));
                });
    }

    private static LayoutNode? ById(LayoutNode node, string id) =>
        node.Id == id ? node : node.Children.Select(c => ById(c, id)).FirstOrDefault(found => found is not null);

    [Test]
    public static void FirstLetter_FromASheetAddedAfterTheParse_IsSplitAndFollowsTheSheet()
    {
        // §6.4 / §5.12.2: a <style> filled by script after the parse is part of the cascade. Its
        // ::first-letter declarations reached the elements, but no split was built from them
        // (first-letter-dynamic-001's `:first-letter { color: green; }`).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head></head><body><p><span>Foo</span></p><p>Bar</p></body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        var engine = page.Engine!.RawEngine;
        engine.Execute("var sheet = document.createElement('style'); document.getElementsByTagName('head')[0].appendChild(sheet);" +
                       "sheet.textContent = 'p:first-letter { color: green; }';");
        var letters = LettersInTree(page.Root);
        True(letters.Count == 2 && letters.All(l => l.GetColor() == new SkiaSharp.SKColor(0, 128, 0)),
            string.Join(",", letters.Select(l => $"{l.DisplayText}:{l.GetColor()}")));
        Equal("FB", string.Concat(letters.Select(l => l.DisplayText)));

        // A later change to the sheet reaches the letter, and dropping the rule removes the splits.
        engine.Execute("sheet.textContent = 'p:first-letter { color: red; }';");
        letters = LettersInTree(page.Root);
        True(letters.Count == 2 && letters.All(l => l.GetColor() == new SkiaSharp.SKColor(255, 0, 0)),
            string.Join(",", letters.Select(l => $"{l.DisplayText}:{l.GetColor()}")));
        engine.Execute("sheet.textContent = '';");
        letters = LettersInTree(page.Root);
        True(letters.Count == 0, $"{letters.Count} letter boxes without a rule");
        Equal("FooBar", TextUnder(Body(page.Root)));
    }

    [Test]
    public static void FirstLetter_InsideARebuiltGeneratedBox_IsMadeAgain()
    {
        // §5.12.2: the first letter may be the first character of a ::before's content. A sheet
        // that changes the ::before's declarations rebuilds that box, and the split that lived
        // in the old one is made again in the new one.
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>div:before { content: 'Alpha'; } div:first-letter { color: green; }</style>" +
            "</head><body><div id='d'></div></body></html>", isSrcdoc: true, "http://test/", 800, 600);
        var div = FindById(page.Root, "d")!;
        Equal("A", LettersIn(page.Root));
        page.Engine!.RawEngine.Execute("var sheet = document.createElement('style'); document.getElementsByTagName('head')[0].appendChild(sheet);" +
                                       "sheet.textContent = 'div:before { color: red; }';");
        var before = Find(div, "#pseudo-before") ?? throw new Exception("no ::before");
        True(before.GetColor() == new SkiaSharp.SKColor(255, 0, 0), $"::before {before.GetColor()}");
        var letter = Find(div, "#pseudo-first-letter");
        True(letter is { DisplayText: "A" } && letter.Parent == before, $"letter '{letter?.DisplayText}' under {letter?.Parent?.TagName}");
        True(letter!.GetColor() == new SkiaSharp.SKColor(0, 128, 0), $"letter {letter!.GetColor()}");
        Equal("Alpha", TextUnder(div));
    }

    private static List<LayoutNode> LettersInTree(LayoutNode root)
    {
        var letters = new List<LayoutNode>();
        void Walk(LayoutNode node)
        {
            if (node.TagName == "#pseudo-first-letter") letters.Add(node);
            foreach (var child in node.Children) Walk(child);
        }
        Walk(root);
        return letters;
    }

    private static string TextUnder(LayoutNode node) =>
        node.DisplayText + string.Concat(node.Children.Select(TextUnder));

    private static LayoutNode Body(LayoutNode root) => Find(root, "BODY")!;

    [Test]
    public static void PseudoElementRules_OfAStyleElementParsedAfterAMidParseLayoutRead_Apply()
    {
        // §6.4: every sheet of the document cascades, whenever it arrived. A script that reads
        // layout mid-parse projects the partial document and lifts the ::before/::after rules of
        // the sheets present then; the final parse skipped the lift, so a <style> later in the
        // markup kept its pseudo-element rules in the CSSOM, where they matched nothing.
        var root = Parse("<p><span>Foo</span></p><script>document.body.offsetWidth;</script>" +
                         "<style>span:after { color: green; content: 'new'; }</style>",
            "span:after { content: 'old'; }");
        var after = Find(root, "#pseudo-after");
        True(after is not null, "span:after must still generate its box");
        Equal("new", after!.DisplayText);
        True(after.GetColor() == new SkiaSharp.SKColor(0, 128, 0), after.GetColor().ToString());
    }

    [Test]
    public static void StyleSheetFilledByScriptAfterTheParse_RestylesTheGeneratedBoxes()
    {
        // §6.4/§12.1: a <style> filled after the parse (an XHTML document runs its scripts after
        // the tree is built — first-letter-dynamic-001's `*:after { border: 3px solid green }`)
        // re-matches every element's ::before/::after. The rebuilt ::after reads the quote depth
        // of its place in the document: rebuilt at depth 0, its close-quote emitted nothing.
        var (page, _) = ScriptedGenerated("span:before { content: open-quote; } span:after { content: close-quote; }" +
            " span { quotes: '<' '>'; }", "<p><span>Foo</span></p>",
            "var s = document.createElement('style'); document.getElementsByTagName('head')[0].appendChild(s);" +
            "s.textContent = '*:after { color: green; }';");
        var after = Find(page.Root, "#pseudo-after");
        True(after is not null, "span:after must keep its box");
        Equal(">", after!.DisplayText);
        True(after.GetColor() == new SkiaSharp.SKColor(0, 128, 0), $"the new sheet's ::after rule must apply, got {after.GetColor()}");
        Equal("<", Find(page.Root, "#pseudo-before")!.DisplayText);
    }

    [Test]
    public static void GeneratedBoxes_ThatCopyFromTheirElement_FollowAClassChange()
    {
        // §6.2.1 / §12.3.2: a ::before/::after box that copies from its element — 'inherit' takes
        // the element's computed value, and open-quote/close-quote take the characters of its
        // 'quotes' — is a function of that value. Such a box was rebuilt for a 'style' change
        // only: a class that changes the value reached the element and not its boxes.
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>span:before { content: open-quote; border: inherit; }" +
            "span:after { content: close-quote; } span.marked { quotes: '<' '>'; border: 2px solid green; }</style>" +
            "</head><body><p><span id='s'>Foo</span></p></body></html>", isSrcdoc: true, "http://test/", 800, 600);
        var span = FindById(page.Root, "s")!;
        var initial = Find(span, "#pseudo-before")!;
        Equal("\u201C", initial.DisplayText);
        True(initial.GetBorderWidth().Top == 0f, $"no border before the class change, got {initial.GetBorderWidth().Top}");
        page.Engine!.RawEngine.Execute("document.getElementById('s').setAttribute('class', 'marked');");
        var before = Find(span, "#pseudo-before")!;
        Equal("<", before.DisplayText);
        // The closing quote keeps its depth: the ::before's open-quote was counted.
        Equal(">", Find(span, "#pseudo-after")!.DisplayText);
        var border = before.GetBorderWidth();
        True(border.Top == 2f && border.Left == 2f, $"'border: inherit' must copy the class's border, got {border.Top},{border.Left}");
    }

    [Test]
    public static void RebuiltBefore_StaysAfterTheInsideListMarker()
    {
        // §12.5.1: the inside list marker is the first inline box of the line, ahead of ::before.
        // A sheet that changes the ::before's declarations rebuilds that box; inserted at index 0
        // it landed in front of the marker.
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>li { list-style-position: inside; } li:before { content: 'B'; }</style>" +
            "</head><body><ul><li id='li'>text</li></ul></body></html>", isSrcdoc: true, "http://test/", 800, 600);
        var item = FindById(page.Root, "li")!;
        Equal("#pseudo-marker,#pseudo-before,#text", string.Join(",", item.Children.Select(c => c.TagName)));
        page.Engine!.RawEngine.Execute("var sheet = document.createElement('style'); document.getElementsByTagName('head')[0].appendChild(sheet);" +
                                       "sheet.textContent = 'li:before { color: red; }';");
        var before = Find(item, "#pseudo-before")!;
        True(before.GetColor() == new SkiaSharp.SKColor(255, 0, 0), $"the new sheet must reach the rebuilt ::before, got {before.GetColor()}");
        Equal("#pseudo-marker,#pseudo-before,#text", string.Join(",", item.Children.Select(c => c.TagName)));
    }

    [Test]
    public static void OutsideMarker_SitsLeftOfTheBorderBox()
    {
        // §12.5.1 'outside': the marker box is outside the principal block box. Placed against the
        // content edge, an empty item's disc landed on its own 1in black left border and could
        // not be seen (border-left-width-applies-to-010).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><style>body{margin:0} div{border-left:96px solid blue;display:list-item;" +
            "height:96px;margin-left:50px;color:black}</style><div></div>", isSrcdoc: true, "http://test/", 300, 200);
        BoxEngine.Layout(page.Root, 300, 200);
        var item = Find(page.Root, "DIV")!;
        var borderLeft = (int)item.Box.BorderBox.Left;
        Equal(50, borderLeft);
        using var bitmap = Drawer.DrawToBitmap(300, 200, page.Root, new Viewport { ViewportHeight = 200 });
        var ink = 0;
        for (var y = 0; y < 96; y++)
            for (var x = 0; x < borderLeft; x++)
            {
                var c = bitmap.GetPixel(x, y);
                if (c.Red < 128 && c.Green < 128 && c.Blue < 128) ink++;
            }
        True(ink > 0, "the disc must paint left of the item's border box");
    }

    [Test]
    public static void ListMarker_BesideASiblingFloat_FollowsTheFirstLine()
    {
        // §12.5.1 / §9.5: the marker belongs to the item's first line box, and a line box takes
        // the band the floats of its formatting context leave. Measured from the item's own box,
        // an outside marker landed off the left edge, under the float, and an inside marker was
        // drawn under it too (list-style-applies-to-017 and its image/type/position twins).
        foreach (var (position, markerFrom, markerTo) in new[] { ("outside", 60, 100), ("inside", 100, 112) })
        {
            var page = Parser.ParseChildPage(
                "<!DOCTYPE html><style>body{margin:0}</style>" +
                "<div style='float:left;width:100px;height:100px'></div>" +
                $"<div style='display:list-item;list-style:square;list-style-position:{position}'></div>",
                isSrcdoc: true, "http://test/", 300, 200);
            BoxEngine.Layout(page.Root, 300, 200);
            using var bitmap = Drawer.DrawToBitmap(300, 200, page.Root, new Viewport { ViewportHeight = 200 });
            var marker = DarkIn(bitmap, markerFrom, markerTo, 0, 24);
            var under = DarkIn(bitmap, 0, 60, 0, 24);
            True(marker > 0 && under == 0, $"{position}: {marker} dark px where the marker belongs, {under} under the float");
        }
    }

    private static int DarkIn(SkiaSharp.SKBitmap bitmap, int x0, int x1, int y0, int y1)
    {
        var dark = 0;
        for (var y = y0; y < y1; y++)
            for (var x = x0; x < x1; x++)
            {
                var c = bitmap.GetPixel(x, y);
                if (c.Red < 128 && c.Green < 128 && c.Blue < 128) dark++;
            }
        return dark;
    }

    [Test]
    public static void XhtmlScriptStyleAttribute_ReachesTheElementAndItsInheritingPseudo()
    {
        // §6.4.3: a script's setAttribute('style', …) is an inline declaration. A generic element
        // of a document parsed as XML has no live inline style, so the XHTML body of
        // before-after-dynamic-restyle-001 kept no border, and its `body:before { border:
        // inherit }` box (§6.2.1) copied nothing. No class changes here, so the ::before must be
        // rebuilt by the style change itself.
        WithXhtmlPage(
            "<style>body:before { content: 'Before'; border: inherit; }</style>",
            "<body onload=\"document.body.setAttribute('style', 'border: 2px solid green;')\"></body>",
            page =>
            {
                var bw = Find(page.Root, "BODY")!.GetBorderWidth();
                True(bw.Top == 2f && bw.Left == 2f, $"the script's inline border must reach the body, got {bw.Top},{bw.Left}");
                var before = Find(page.Root, "#pseudo-before");
                True(before is not null, "body:before must keep its box");
                var pw = before!.GetBorderWidth();
                True(pw.Top == 2f && pw.Left == 2f, $"'border: inherit' must copy the new inline border, got {pw.Top},{pw.Left}");
            });
    }

    [Test]
    public static void XhtmlStyleCdata_KeepsCharacterReferencesLiteral()
    {
        // XML 1.0 §2.7: CDATA content is character data, not markup — `&#x46;` inside
        // <![CDATA[ ]]> is those six characters. The XML parser has already resolved the sheet,
        // so decoding it again rendered content-177's ::before as "TEST FAIL". Outside CDATA
        // the XML parser resolves the reference itself, once.
        WithXhtmlPage(
            "<style><![CDATA[ #a:before { content: '&#x46;'; } ]]></style>" +
            "<style>#b:before { content: '&#x46;&amp;#x41;'; }</style>",
            "<body><p id=\"a\"></p><p id=\"b\"></p></body>",
            page =>
            {
                LayoutNode? ById(LayoutNode n, string id) => n.Id == id ? n : n.Children.Select(c => ById(c, id)).FirstOrDefault(f => f is not null);
                Equal("&#x46;", Find(ById(page.Root, "a")!, "#pseudo-before")!.DisplayText);
                Equal("F&#x41;", Find(ById(page.Root, "b")!, "#pseudo-before")!.DisplayText);
            });
    }

    /// <summary>Serves an XHTML document as application/xhtml+xml and hands the laid-out page
    /// to <paramref name="check"/>.</summary>
    internal static void WithXhtmlPage(string head, string body, Action<Page> check)
    {
        var app = TestWebServer.CreateBuilder().Build();
        app.Run(async ctx =>
        {
            ctx.Response.ContentType = "application/xhtml+xml; charset=utf-8";
            await ctx.Response.WriteAsync(
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
                $"<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title>x</title>{head}</head>{body}</html>");
        });
        app.Start();
        try
        {
            using var session = new Lite.Network.BrowserSession();
            var page = Parser.TraversePage(new Lite.Network.NavigationRequest(app.Urls.Single() + "/doc.xht"), 400, 300, session);
            True(Parser.IsXmlDocument, "the document mode must be XML");
            check(page);
        }
        finally { app.StopAsync().Wait(); }
    }

    [Test]
    public static void OutsideMarker_SitsRightOfTheBorderBoxUnderRtl()
    {
        // §12.5.1 / §9.10: an 'outside' marker sits outside the principal box on the start side
        // of its lines, which is the right under 'direction: rtl' (bidi-override-003/004: "PASS
        // followed by a bullet on the right"). The disc painted left of the item whatever the
        // direction.
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><style>body{margin:0} div{display:list-item;direction:rtl;height:40px;" +
            "margin:0 100px;color:black}</style><div></div>", isSrcdoc: true, "http://test/", 300, 100);
        BoxEngine.Layout(page.Root, 300, 100);
        var item = Find(page.Root, "DIV")!;
        var left = (int)item.Box.BorderBox.Left;
        var right = (int)Math.Ceiling(item.Box.BorderBox.Right);
        Equal(100, left);
        using var bitmap = Drawer.DrawToBitmap(300, 100, page.Root, new Viewport { ViewportHeight = 100 });
        int Ink(int x0, int x1)
        {
            var ink = 0;
            for (var y = 0; y < 40; y++)
                for (var x = x0; x < x1; x++)
                {
                    var c = bitmap.GetPixel(x, y);
                    if (c.Red < 128 && c.Green < 128 && c.Blue < 128) ink++;
                }
            return ink;
        }
        True(Ink(right, 300) > 0, "the rtl item's disc must paint right of its border box");
        Equal(0, Ink(0, left));
    }

    [Test]
    public static void ListStyleShorthand_UrlAndNone_SetsTheImageAndNoType()
    {
        // §12.5.1: "A value of 'none' within the 'list-style' property sets whichever of
        // 'list-style-type' and 'list-style-image' are not otherwise specified to 'none'."
        // `list-style: url(x) none` is an image with no type (list-style-020's .five).
        var item = Find(Parse("<div></div>", "div { display: list-item; list-style: url(diamond.png) none; }"), "DIV")!;
        Equal("diamond.png", item.GetListStyleImage());
        True(item.GetListStyleType() == ListStyleType.None, item.GetListStyleType().ToString());
        True(item.GetListStylePosition() == ListStylePosition.Outside, item.GetListStylePosition().ToString());
    }

    [Test]
    public static void ListStyleShorthand_OneNoneWithoutTypeOrImage_SetsBoth()
    {
        // A lone 'none' names neither property, so it sets both to none.
        var item = Find(Parse("<div></div>", "div { display: list-item; list-style: none; }"), "DIV")!;
        True(item.GetListStyleType() == ListStyleType.None, item.GetListStyleType().ToString());
        True(item.GetListStyleImage() is null, item.GetListStyleImage() ?? "none");
    }

    [Test]
    public static void ListStyleShorthand_TwoNones_NameEachProperty()
    {
        // 'none none' is valid and sets both; the type stays none while the image is null.
        var item = Find(Parse("<div></div>", "div { display: list-item; list-style: none none; }"), "DIV")!;
        True(item.GetListStyleType() == ListStyleType.None, item.GetListStyleType().ToString());
        True(item.GetListStyleImage() is null, item.GetListStyleImage() ?? "none");
    }

    [Test]
    public static void ListStyleShorthand_TypeAndImagePlusNone_IsIgnoredWhole()
    {
        // §12.5.1: "However, if both are otherwise specified, the declaration is in error (and
        // thus ignored)." All nine .seven declarations of list-style-020 are of that shape; the
        // element keeps the base rule's disc, not one half of the last declaration.
        var item = Find(Parse("<div></div>",
            "div { display: list-item; list-style: disc; } " +
            "div { list-style: none url(red.png) square; list-style: square url(red.png) none; }"), "DIV")!;
        True(item.GetListStyleType() == ListStyleType.Disc, item.GetListStyleType().ToString());
        True(item.GetListStyleImage() is null, item.GetListStyleImage() ?? "none");
    }

    [Test]
    public static void ListStyleShorthand_ExplicitLonghandAfterTheShorthand_Wins()
    {
        // §6.4.1: within one declaration block the later declaration wins, so a longhand after
        // the shorthand is not reset by the shorthand's initial values.
        var item = Find(Parse("<div></div>",
            "div { display: list-item; list-style: none; list-style-image: url(dot.png); }"), "DIV")!;
        Equal("dot.png", item.GetListStyleImage());
    }

    [Test]
    public static void ListStyleShorthand_InheritTakesTheParentsThreeValues()
    {
        // §6.2.1: 'inherit' on the shorthand sets every longhand to the parent's computed value
        // (list-style-017/018: `div span { list-style: inherit }` takes `square inside`).
        var root = Parse("<div><span>text</span></div>",
            "div { list-style: square inside; } span { display: list-item; list-style: disc outside; } " +
            "div span { list-style: inherit; }");
        var span = Find(root, "SPAN")!;
        True(span.GetListStyleType() == ListStyleType.Square, span.GetListStyleType().ToString());
        True(span.GetListStylePosition() == ListStylePosition.Inside, span.GetListStylePosition().ToString());
    }

    [Test]
    public static void ContentList_UrlToken_IsItsOwnInlineBox()
    {
        // §12.2: 'content' is a list of strings/uris/counters/attr()/quotes; a url() between two
        // strings is an inline replaced box between them, not a dropped token
        // (before-after-display-types-001's outline square).
        var root = Parse("<div></div>", "div:before { content: 'a' url(bullet.png) 'b'; }");
        var pseudo = Find(root, "#pseudo-before")!;
        Equal("#text,#pseudo-image,#text", string.Join(",", pseudo.Children.Select(c => c.TagName)));
        Equal("a", pseudo.Children[0].DisplayText);
        Equal("b", pseudo.Children[2].DisplayText);
        using var bitmap = new SkiaSharp.SKBitmap(4, 4);
        pseudo.Children[1].Image = bitmap;
        True(Layout.BoxEngine.IsReplacedImage(pseudo.Children[1]), "the url() box is not replaced");
        True(pseudo.GetDisplay() == DisplayType.Inline, pseudo.GetDisplay().ToString());
    }

    [Test]
    public static void ContentList_LoneUrl_KeepsThePseudoBoxAsTheReplacedElement()
    {
        // The single-url form stays on the pseudo box itself (content-004's bitmap); only a
        // mixed list needs child boxes.
        var root = Parse("<div></div>", "div:before { content: url(bullet.png); }");
        var pseudo = Find(root, "#pseudo-before")!;
        True(pseudo.Children.Count == 0, string.Join(",", pseudo.Children.Select(c => c.TagName)));
    }

    [Test]
    public static void EmptyPositionedPseudo_PaintsItsBox()
    {
        // §12.2/§14.2: `#test:before { content:""; position:fixed; width:50px; height:100px;
        // background:blue }` is a real box with a background; the inline paint path is keyed on
        // text, so the empty generated box painted nothing (before-after-positioned-002/003).
        var root = Parse("<div id='t'></div>",
            "#t:before { content: ''; position: fixed; right: 0; bottom: 0; width: 50px; height: 100px; background: blue; }");
        using var bitmap = Drawer.DrawToBitmap(800, 600, root, new Viewport { ViewportHeight = 600 });
        var blue = false;
        for (var y = 0; y < 600 && !blue; y++)
        for (var x = 0; x < 800 && !blue; x++)
            if (bitmap.GetPixel(x, y) == SkiaSharp.SKColors.Blue) blue = true;
        True(blue, "the positioned generated box painted no background");
    }

    [Test]
    public static void Counters_WithAnUnknownStyle_IsAnInvalidDeclaration()
    {
        // §12.4.2: counter styles are <'list-style-type'> keywords; an unknown one makes the
        // whole 'content' declaration invalid and ignored (content-counters-018's `unknowntype`
        // must fall back to the earlier valid declaration, not render "1000.1000").
        var root = Parse("<div id='t'></div>",
            "#t { counter-reset: f 1000; } #t:before { content: counters(f, \".\", unknowntype); }");
        True(Find(root, "#pseudo-before") is null, "an invalid counters() still generated a box");
    }

    [Test]
    public static void Counters_AnInvalidLastContentLeavesTheEarlierValidOneStanding()
    {
        // §4.2 + §12.2: an unknown counter style makes 'content: counters(f, ".", unknowntype)'
        // invalid at parse time, so it is ignored and the block's earlier valid declaration
        // stands (content-counters-018: its first line rendered empty because the invalid
        // last declaration replaced the valid first one).
        var root = Parse("<div id='t'></div>",
            "#t { counter-reset: c 0 f 1000; counter-increment: c; } " +
            "#t:before { content: counters(c, \".\"); content: counters(f, \".\", unknowntype); }");
        var before = Find(root, "#pseudo-before");
        True(before is not null, "the earlier valid content generated no box");
        Equal("1", before!.DisplayText);
    }

    [Test]
    public static void CounterIncrementInherit_TakesTheParentsDeclaration()
    {
        // §6.2.1: `counter-increment: inherit` copies the parent's computed declaration
        // (counter-increment-054 renders 5 then 10).
        var root = Parse("<div id='w'><div id='t'></div></div>",
            "#w { counter-increment: ident 5; } #t { counter-increment: inherit; } " +
            "div:before { content: counter(ident); }");
        var texts = new List<string>();
        void Walk(LayoutNode node)
        {
            if (node.TagName == "#pseudo-before") texts.Add(node.DisplayText);
            foreach (var child in node.Children) Walk(child);
        }
        Walk(root);
        Equal("5,10", string.Join(",", texts));
    }

    [Test]
    public static void FirstLetter_SplitInsideATextChild_IsLaidOut()
    {
        // When the block's first text is a #text child (mixed content), the ::first-letter split
        // is nested inside that child. The block's inline-run test saw an empty #text and skipped
        // the run, so the letter and the tail both laid out at x=0 and painted over each other
        // (first-letter-abspos rendered "PASS" as overlapping glyphs).
        var root = Parse("<div><span style='position: absolute; color: transparent'>F</span>PASS</div>",
            "div::first-letter { color: green }");
        var letter = Find(root, "#pseudo-first-letter")!;
        LayoutNode? tail = null;
        void Walk(LayoutNode n)
        {
            if (n.TagName == "#text" && n.DisplayText == "ASS") tail = n;
            foreach (var c in n.Children) Walk(c);
        }
        Walk(root);
        True(tail is not null, "no tail box");
        True(tail!.Box.ContentBox.Left > letter.Box.ContentBox.Left + 5f,
            $"letter at {letter.Box.ContentBox.Left}, tail at {tail.Box.ContentBox.Left}");
    }

    [Test]
    public static void FirstLetter_LaysOutItsOwnMarginAndPaddingNotTheBlocks()
    {
        // §5.12.2: the margin and padding properties apply to ::first-letter. The letter box
        // reserved none of them (first-letter-selector-012/013's 15px margin and 24px padding),
        // and once it does, the block's own 40px side margin must not leak into it.
        var root = Parse("<p id='m'>Filler</p><p id='p'>Filler</p><p id='n'>Filler</p>",
            "p { margin-left: 40px; } #m:first-letter { margin: 15px; } #p:first-letter { padding: 24px; } " +
            "#n:first-letter { color: green; }");
        LayoutNode P(string id) => FindById(root, id)!;
        float Gap(string id)
        {
            var letter = Find(P(id), "#pseudo-first-letter")!;
            var tail = letter.Parent!.Children[letter.Parent.Children.IndexOf(letter) + 1];
            return tail.Box.ContentBox.Left - letter.Box.ContentBox.Right;
        }
        float Indent(string id) => Find(P(id), "#pseudo-first-letter")!.Box.ContentBox.Left - P(id).Box.ContentBox.Left;
        True(Math.Abs(Indent("m") - 15f) < 0.5f && Math.Abs(Gap("m") - 15f) < 0.5f,
            $"margin: indent {Indent("m")}, gap {Gap("m")}");
        True(Math.Abs(Indent("p") - 24f) < 0.5f && Math.Abs(Gap("p") - 24f) < 0.5f,
            $"padding: indent {Indent("p")}, gap {Gap("p")}");
        True(Math.Abs(Indent("n")) < 0.5f && Math.Abs(Gap("n")) < 0.5f,
            $"no edges declared: indent {Indent("n")}, gap {Gap("n")}");
    }

    [Test]
    public static void FirstLetter_ReachesTheFirstInFlowBlockChild()
    {
        // §5.12.1: the first formatted line of `div#test` is its inner div's first line, so
        // `div#test:first-letter` styles that "A" (first-letter-selector-028). A child with its
        // own ::first-letter keeps its own split.
        var root = Parse("<div id='test'> <div>Adivtest</div> </div><div id='own'><p>Bp</p></div>",
            "#test:first-letter { color: blue; } #own:first-letter, p:first-letter { color: green; }");
        var letter = Find(FindById(root, "test")!, "#pseudo-first-letter");
        True(letter is { DisplayText: "A" } && letter.Parent?.TagName == "DIV" && letter.Parent.Parent?.TagName == "DIV",
            $"letter '{letter?.DisplayText}' under {letter?.Parent?.TagName}");
        var own = FindById(root, "own")!;
        var letters = new List<LayoutNode>();
        void Walk(LayoutNode n) { if (n.TagName == "#pseudo-first-letter") letters.Add(n); foreach (var c in n.Children) Walk(c); }
        Walk(own);
        True(letters.Count == 1 && letters[0].DisplayText == "B", $"{letters.Count} letters in #own");
    }

    private static LayoutNode? FindById(LayoutNode node, string id)
    {
        if (node.Attributes.TryGetValue("id", out var value) && value == id) return node;
        foreach (var child in node.Children)
            if (FindById(child, id) is { } found) return found;
        return null;
    }

    private const string CounterSheet =
        "#test, .reset { counter-reset: c; } .increment:before { content: counters(c, '.') '-'; } " +
        ".increment { counter-increment: c; }";

    [Test]
    public static void InsertedElement_GetsItsGeneratedBoxAndRenumbersTheCounters()
    {
        // §12.1/§12.4: an element inserted by script gets the ::before its rules give, and the
        // counters of every later box follow the new tree (counter-increment-000 rendered
        // "1-new-2-3-": no box for the new span, the later ones kept their parse-time values).
        var (page, text) = ScriptedGenerated(CounterSheet,
            "<div id='test'><span class='increment'></span><span class='increment'></span><span class='increment'></span></div>",
            "var t=document.getElementById('test'); var s=document.createElement('span'); s.setAttribute('class','increment'); " +
            "s.appendChild(document.createTextNode('new-')); t.insertBefore(s, t.childNodes.item(1));");
        True(text() == "1-2-3-4-", $"after the insertion: '{text()}'");
        // Removal renumbers too (counter-increment-001).
        page.Engine!.RawEngine.Execute("var t=document.getElementById('test'); t.removeChild(t.childNodes.item(0));");
        True(text() == "1-2-3-", $"after the removal: '{text()}'");
    }

    [Test]
    public static void ClassChange_RebuildsTheGeneratedBoxesAndScopes()
    {
        // §12.4.1: a class that adds a counter-reset nests a new scope for its descendants, and a
        // class that stops matching '.increment:before' drops that box (counter-reset-002,
        // counter-increment-002). An inline 'counter-increment' counts as well.
        var (_, text) = ScriptedGenerated(CounterSheet,
            "<div id='test'><span class='increment'></span><span><span id='one'><span class='increment'></span></span></span>" +
            "<span id='gone' class='increment'></span><span id='inline' class='use'></span><span class='increment'></span></div>",
            "document.getElementById('one').setAttribute('class','reset'); " +
            "document.getElementById('gone').removeAttribute('class'); " +
            "document.getElementById('inline').setAttribute('style','counter-increment: c');");
        // 1, then 1.1 under the new reset, then the inline increment makes the last box 3.
        True(text() == "1-1.1-3-", $"after the class changes: '{text()}'");
    }

    private static (Page Page, Func<string> Text) ScriptedGenerated(string css, string body, string script)
    {
        var page = Parser.ParseChildPage($"<!DOCTYPE html><html><head><style>{css}</style></head><body>{body}</body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        page.Engine!.RawEngine.Execute(script);
        string Text()
        {
            var text = new System.Text.StringBuilder();
            void Walk(LayoutNode node)
            {
                if (node.TagName == "#pseudo-before") text.Append(node.DisplayText);
                foreach (var child in node.Children) Walk(child);
            }
            Walk(page.Root);
            return text.ToString();
        }
        return (page, Text);
    }

    private static string LettersIn(LayoutNode root)
    {
        var text = "";
        void Walk(LayoutNode node)
        {
            if (node.TagName == "#pseudo-first-letter") text += node.DisplayText;
            foreach (var child in node.Children) Walk(child);
        }
        Walk(root);
        return text;
    }

    private static LayoutNode Parse(string body, string css)
    {
        var page = Parser.ParseChildPage(
            $"<!DOCTYPE html><html><head><style>{css}</style></head><body>{body}</body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        Lite.Layout.BoxEngine.Layout(page.Root, 800, 600);
        return page.Root;
    }

    private static LayoutNode? Find(LayoutNode node, string tag)
    {
        if (node.TagName == tag) return node;
        foreach (var child in node.Children)
            if (Find(child, tag) is { } found) return found;
        return null;
    }

    private static (LayoutNode Pseudo, LayoutNode Cell) BeforeInCell(string pseudoDeclarations)
    {
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><html><head><style>td { vertical-align: middle; } " +
            $"td:before {{ content: 'x'; {pseudoDeclarations} }}</style></head>" +
            "<body><table><tr><td></td></tr></table></body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        LayoutNode? cell = null, pseudo = null;
        void Walk(LayoutNode node)
        {
            if (node.TagName == "TD") cell = node;
            if (node.TagName == "#pseudo-before") pseudo = node;
            foreach (var child in node.Children) Walk(child);
        }
        Walk(page.Root);
        True(cell is not null && pseudo is not null, "table cell or ::before missing");
        return (pseudo!, cell!);
    }
}
