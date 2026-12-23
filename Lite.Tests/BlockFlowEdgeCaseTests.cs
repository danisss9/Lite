using Lite;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Layout rules the authored CSS 2.1 reference pages exposed.</summary>
public static class BlockFlowEdgeCaseTests
{
    private static LayoutNode Load(string css, string body, bool overlay = true)
    {
        var page = Parser.ParseChildPage("<!DOCTYPE html><html><head><style>html,body{margin:0}" + css + "</style></head><body>" + body + "</body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        Drawer.DrawToBitmap(800, 600, page.Root, new Viewport { ViewportHeight = 600, OverlayScrollbars = overlay }).Dispose();
        return page.Root;
    }

    private static LayoutNode Find(LayoutNode node, string id) => Walk(node).First(n => n.Id == id);
    private static IEnumerable<LayoutNode> Walk(LayoutNode n) => n.Children.SelectMany(Walk).Prepend(n);

    [Test]
    public static void BodyBottomMargin_IsPartOfTheRootHeight()
    {
        // §8.3.1: the root's margins do not collapse. background-bg-pos-205: the root ends where
        // the negative margin leaves it, which places a 'bottom' background on the canvas.
        foreach (var (margin, height) in new[] { (-50, 50f), (30, 130f) })
        {
            var root = Load($"#i{{height:100px;margin-bottom:{margin}px}}", "<div id=i></div>");
            True(root.Box.BorderBox.Height == height, $"margin {margin}: the root is {root.Box.BorderBox.Height}px tall, not {height}");
        }
        var mixed = Load("#i{margin-bottom:-50px} #k{height:100px} p{margin:0 0 20px}", "<div id=i><div id=k></div><p></p></div>");
        True(mixed.Box.BorderBox.Height == 70f, $"100 + 20 - 50, got {mixed.Box.BorderBox.Height}");
    }

    [Test]
    public static void NewlineEndingABlock_AddsNoLine()
    {
        // background-attachment-004: '<pre>a\n\n</pre>' is two lines, not three.
        foreach (var ws in new[] { "pre", "pre-wrap", "pre-line" })
        foreach (var (text, lines) in new[] { ("a", 1), ("a\n", 1), ("a\n\n", 2), ("a\n\nb", 3) })
        {
            var box = Find(Load($"#t{{white-space:{ws};font:20px/30px Arial}}", $"<div id=t>{text}</div>"), "t").Box.BorderBox;
            True(box.Height == lines * 30f, $"{ws}: {text.Replace("\n", "\\n")} is {box.Height / 30f} lines, not {lines}");
        }
    }

    [Test]
    public static void ZeroWidthInlineBlock_TakesNoRoom()
    {
        // §10.3.9: only 'auto' shrinks to fit.
        var root = Load("span{display:inline-block} #z{width:0;white-space:nowrap}", "<div><span id=z>wide text</span><span id=n>next</span></div>");
        True(Find(root, "z").Box.BorderBox.Width == 0f, $"width: 0 gave {Find(root, "z").Box.BorderBox.Width}");
        True(Find(root, "n").Box.BorderBox.Left == 0f, $"the next box starts at {Find(root, "n").Box.BorderBox.Left}");
    }

    [Test]
    public static void SpaceAfterAForcedBreak_IsRemovedInsideAnOverride()
    {
        // bidi-004a: the override carried the line's leading space to the middle of the line.
        float Right(string gap) => Walk(Load("#o{unicode-bidi:bidi-override;direction:rtl}",
                $"<div><span id=o>aaa<br>{gap}bbb</span> ccc</div>"))
            .Where(n => n.DisplayText is not null).Max(n => n.Box.BorderBox.Right);
        True(Right("\n   ") == Right(""), $"{Right("\n   ")} with a space after the break, {Right("")} without");
    }

    [Test]
    public static void OverlayScrollbars_TakeNoRoomFromThePage()
    {
        float Width(bool overlay) => Load("#t{height:2000px}", "<div id=t></div>", overlay).Box.BorderBox.Width;
        True(Width(true) == 800f, $"overlay: {Width(true)}");
        True(Width(false) == 800f - BoxEngine.ScrollGutter, $"classic: {Width(false)}");
    }

    private const string Words = "one two three four five six seven eight nine ten eleven twelve thirteen";

    [Test]
    public static void JustifiedLine_SharesItsRoomAmongEveryInlineBox()
    {
        // c5525-fltwidth-000: a line holding more than one inline box was left ragged (§16.2).
        foreach (var dir in new[] { "ltr", "rtl" })
        {
            var root = Load($"#t{{width:200px;font:20px Arial;text-align:justify;direction:{dir}}}", $"<div id=t><b>zero</b> {Words}</div>");
            var lines = Walk(Find(root, "t")).SelectMany(n => n.InlineFragments ?? []).GroupBy(f => MathF.Round(f.Rect.Top)).OrderBy(g => g.Key).ToList();
            True(lines.Count > 3, $"{lines.Count} lines");
            foreach (var line in lines.SkipLast(1))
                True(MathF.Abs(line.Min(f => f.Rect.Left)) < 0.6f && MathF.Abs(line.Max(f => f.Rect.Right) - 200f) < 0.6f,
                    $"{dir}: the line at {line.Key} spans {line.Min(f => f.Rect.Left)}..{line.Max(f => f.Rect.Right)}");
            var last = lines[^1];
            True(dir == "ltr" ? last.Min(f => f.Rect.Left) == 0f && last.Max(f => f.Rect.Right) < 190f
                              : MathF.Abs(last.Max(f => f.Rect.Right) - 200f) < 0.6f && last.Min(f => f.Rect.Left) > 10f,
                $"{dir}: the last line spans {last.Min(f => f.Rect.Left)}..{last.Max(f => f.Rect.Right)}");
        }
    }

    [Test]
    public static void LinkOverTwoLines_PaintsEachLineWhereItWasPlaced()
    {
        var page = Parser.ParseChildPage("<!DOCTYPE html><style>body{margin:0;color:white} #t{width:150px;font:20px/30px Arial} a{color:red;text-decoration:none}</style>" +
            "<div id=t>wwwww <a href=x>iii mmmmmmmm</a></div>", isSrcdoc: true, "http://test/", 800, 600);
        using var bitmap = Drawer.DrawToBitmap(800, 600, page.Root, new Viewport { ViewportHeight = 600 });
        var link = Walk(page.Root).First(n => n.TagName == "A");
        var fragments = Walk(link).SelectMany(n => n.InlineFragments ?? []).ToList();
        True(fragments.Count == 2 && fragments[0].Rect.Left > 50f, $"{fragments.Count} fragments");
        for (var y = 0; y < 30; y++)
        for (var x = 0; x < (int)fragments[0].Rect.Left - 1; x++)
            True(bitmap.GetPixel(x, y).Green > 200, $"link ink at {x},{y}, left of its first line");
    }

    [Test]
    public static void SmallCaps_WrapByTheRoomTheyTake()
    {
        float Width(string font) => Find(Load($"#t{{float:left;font:{font} 20px/30px Arial}}", "<div id=t>aaaa bbbb</div>"), "t").Box.BorderBox.Width;
        var (normal, small) = (Width("normal"), Width("small-caps"));
        True(MathF.Abs(small - normal) > 2f, $"widths {normal} and {small}");
        var between = (int)((small + normal) / 2f);
        var height = Find(Load($"#t{{width:{between}px;font:small-caps 20px/30px Arial}}", "<div id=t>aaaa bbbb</div>"), "t").Box.BorderBox.Height;
        True(height == (small > normal ? 60f : 30f), $"{small}px of small caps in {between}px took {height}px");
    }

    [Test]
    public static void CollapsedLeadingSpace_TakesNoRoomWhenAWordIsFitted()
    {
        var width = Find(Load("#t{float:left;font:20px/30px Arial}", "<div id=t>aa bb</div>"), "t").Box.BorderBox.Width + 1f;
        var height = Find(Load(FormattableString.Invariant($"#t{{width:{width}px;font:20px/30px Arial}}"),
            "<div id=t><span>aa </span><span> bb cc dd</span></div>"), "t").Box.BorderBox.Height;
        True(height == 60f, $"'aa bb' and 'cc dd' are two lines, got {height / 30f}");
    }

    [Test]
    public static void FallbackGlyph_KeepsTheInlineBoxOfItsLine()
    {
        // c5521-brdr-l-001: beside an arrow another face renders, an inline's box lost its font's
        // line gap, and a trailing space at the line's end stayed inside it.
        LayoutNode Span(string text) => Find(Load("#t{width:60px;font:16px serif}", $"<div id=t><span id=s>{text}</span>wwwwwwww</div>"), "s");
        float Height(string text) { var s = Span(text); return BoxEngine.InlineContentArea(s, s.Box).ContentBox.Height; }
        True(Height("a\u21E6") == Height("a"), $"{Height("a\u21E6")}px with a fallback glyph, {Height("a")}px without");
        var trimmed = BoxEngine.InlineContentArea(Span("a\u21E6 "), Span("a\u21E6 ").Box).ContentBox.Width;
        True(MathF.Abs(trimmed - Span("a\u21E6").Box.ContentBox.Width) < 0.1f, $"the trailing space stayed: {trimmed}");
    }

    [Test]
    public static void DefinitionTerm_IsNotBold()
    {
        var root = Load("", "<dl><dt id=t>term</dt><dd id=d>text</dd></dl>");
        Equal(TextMeasure.ComputedFontWeight(Find(root, "d")), TextMeasure.ComputedFontWeight(Find(root, "t")));
    }
}
