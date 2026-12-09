using Lite;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Phase 3 (#12) — initial / inherit / unset cascade-wide keywords for non-parsed styles.</summary>
public static class CssWideKeywordTests
{
    private static readonly ICssStyleDeclarationProvider _style = new();
    private sealed class ICssStyleDeclarationProvider
    {
        public AngleSharp.Css.Dom.ICssStyleDeclaration S { get; } = Parser.ParseFragment("<div></div>")[0].Style;
    }

    private static (LayoutNode parent, LayoutNode child) Pair()
    {
        var parent = new LayoutNode(null, "DIV", "", _style.S);
        var child = new LayoutNode(null, "SPAN", "", _style.S);
        parent.AddChild(child);
        return (parent, child);
    }

    [Test]
    public static void Initial_ResolvesToPropertyInitialValue()
    {
        var (_, child) = Pair();
        child.StyleOverrides["color"] = "initial";
        StyleResolver.ResolveCssWideKeyword(child, "color");
        Equal("black", child.StyleOverrides.GetValueOrDefault("color"));
    }

    [Test]
    public static void Inherit_TakesParentValue()
    {
        var (parent, child) = Pair();
        parent.StyleOverrides["color"] = "purple";
        child.StyleOverrides["color"] = "inherit";
        StyleResolver.ResolveCssWideKeyword(child, "color");
        Equal("purple", child.StyleOverrides.GetValueOrDefault("color"));
    }

    [Test]
    public static void Inherit_BorderWidth_TakesTheParentsComputedValue()
    {
        // §6.2.1: 'inherit' takes the parent's COMPUTED value. AngleSharp substitutes the
        // parent's SPECIFIED '1em' into the child's cascade, which the child's 2em font would
        // rescale; the override channel carries 'inherit' so StyleResolver resolves it against
        // the parent's computed 16px (inherit-computed-002).
        var page = Parser.ParseChildPage(
            "<!DOCTYPE html><style>#outer{border-width:1em;border-style:solid}" +
            " #p{font-size:2em;border-width:inherit;border-style:solid}</style>" +
            "<div id='outer'><p id='p'>x</p></div>", isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        LayoutNode? F(LayoutNode n) => n.Id == "p" ? n : n.Children.Select(F).FirstOrDefault(r => r != null);
        var p = F(page.Root)!;
        True(p.StyleOverrides.TryGetValue("border-top-width", out var width),
            "the border width must resolve on the override channel");
        Equal("16px", width);
    }

    [Test]
    public static void Unset_InheritedProperty_BehavesAsInherit()
    {
        var (parent, child) = Pair();
        parent.StyleOverrides["color"] = "green";
        child.StyleOverrides["color"] = "unset";       // color inherits → take parent
        StyleResolver.ResolveCssWideKeyword(child, "color");
        Equal("green", child.StyleOverrides.GetValueOrDefault("color"));
    }

    [Test]
    public static void Unset_NonInheritedProperty_BehavesAsInitial()
    {
        var (parent, child) = Pair();
        parent.StyleOverrides["display"] = "flex";
        child.StyleOverrides["display"] = "unset";     // display does NOT inherit → initial (inline)
        StyleResolver.ResolveCssWideKeyword(child, "display");
        Equal("inline", child.StyleOverrides.GetValueOrDefault("display"));
    }

    [Test]
    public static void ListStyleImage_ParsesUrlFromPropertyAndShorthand()
    {
        var (_, a) = Pair();
        a.StyleOverrides["list-style-image"] = "url('http://x/bullet.png')";
        Equal("http://x/bullet.png", a.GetListStyleImage());

        var (_, b) = Pair();
        b.StyleOverrides["list-style"] = "square url(\"http://x/dot.gif\") inside";
        Equal("http://x/dot.gif", b.GetListStyleImage());
    }

    [Test]
    public static void StylesheetEncoding_FollowsTransportThenBomAndCharset()
    {
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        // CSS 2.1 §4.4. Decoding every sheet as UTF-8 both mangles one in a legacy encoding and
        // leaves the U+FEFF of a BOM at the front of the text, which breaks its first selector.
        var utf8 = System.Text.Encoding.UTF8;

        var bom = utf8.GetPreamble().Concat(utf8.GetBytes("#a { color: green }")).ToArray();
        Equal("#a { color: green }", Parser.DecodeCss(bom, null, null, null, out var used1));
        Equal("utf-8", used1);

        // A legacy @charset applies when transport metadata is absent.
        var declared = "@charset \"shift-JIS\";\n.\u5e73\u548c { color: green }";
        var sjis = System.Text.Encoding.GetEncoding("shift-jis").GetBytes(declared);
        True(Parser.DecodeCss(sjis, null, null, null, out _).Contains("\u5e73\u548c"),
            "an @charset-declared encoding must decode legacy text");
        Equal(utf8.GetString(sjis), Parser.DecodeCss(sjis, "utf-8", null, null, out var transport));
        Equal("utf-8", transport);
        // CSS Syntax 3 §3.2 / WHATWG Encoding Decode (batch-7 ruling 26): a BOM overrides
        // the HTTP transport charset (WPT at-charset-001, character-encoding-028, -041).
        Equal("#a { color: green }", Parser.DecodeCss(bom, "iso-8859-5", null, null, out var bomOverLegacy));
        Equal("utf-8", bomOverLegacy);
        Equal("#a { color: green }", Parser.DecodeCss(bom, "utf-8", null, null, out _));
        var utf16LeBom = System.Text.Encoding.Unicode.GetPreamble()
            .Concat(System.Text.Encoding.Unicode.GetBytes("#a { color: green }")).ToArray();
        Equal("#a { color: green }", Parser.DecodeCss(utf16LeBom, "utf-8", null, null, out var bomOverUtf8));
        Equal("utf-16le", bomOverUtf8);

        // CSS Syntax 3 §3.2 (batch-7 ruling 26): an unknown @charset label is ignored rather
        // than dropping the sheet, falling through to the referrer/UTF-8 encoding (WPT character-encoding-018).
        var unknownCharset = utf8.GetBytes("@charset \"unknown-encoding-xyz\";\n.hello { color: green }");
        True(Parser.DecodeCss(unknownCharset, null, null, "utf-8", out var usedFallback).Contains(".hello { color: green }"),
            "an unknown @charset label must be ignored and fall through to referrer/UTF-8");
        Equal("utf-8", usedFallback);
        // CSS 2.1 §4.4's "as specified" row: a BOM followed by an @charset naming a NON-Unicode
        // encoding cannot decode to a stream that begins with its own @charset rule, so the
        // whole sheet is ignored (character-encoding-017's UTF-8 BOM + iso-8859-15). A Unicode
        // @charset keeps the BOM read.
        var bomCharset15 = bom.AsSpan(0, 3).ToArray()
            .Concat(System.Text.Encoding.ASCII.GetBytes("@charset \"iso-8859-15\";\n.hello { color: red }"))
            .ToArray();
        Equal("", Parser.DecodeCss(bomCharset15, null, null, null, out _));
        var bomCharset16 = bom.AsSpan(0, 3).ToArray()
            .Concat(System.Text.Encoding.ASCII.GetBytes("@charset \"UTF-16BE\";\n#div1 { color: green }"))
            .ToArray();
        True(Parser.DecodeCss(bomCharset16, null, null, null, out _).Contains("#div1"),
            "a Unicode @charset loses to the BOM, not the whole sheet");
        // A debugger stops on first-chance ArgumentException if the resolver probes
        // UTF_8 before trying UTF-8, even though decoding eventually succeeds.
        var unsupportedUtf8Probes = 0;
        EventHandler<System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs> onFirstChance = (_, e) =>
        {
            if (e.Exception is ArgumentException argument &&
                argument.Message.Contains("UTF_8", StringComparison.OrdinalIgnoreCase))
                unsupportedUtf8Probes++;
        };
        AppDomain.CurrentDomain.FirstChanceException += onFirstChance;
        try
        {
            Equal("#a { color: green }", Parser.DecodeCss(bom, "UTF-8", null, null, out _));
            Equal("#a { color: green }", Parser.DecodeCss(bom, "utf-8", null, null, out _));
        }
        finally { AppDomain.CurrentDomain.FirstChanceException -= onFirstChance; }
        Equal(0, unsupportedUtf8Probes);

        // With neither, the linking element's charset attribute is consulted before the fallback.
        var plain = System.Text.Encoding.GetEncoding("shift-jis").GetBytes(".\u5e73\u548c { color: green }");
        True(Parser.DecodeCss(plain, null, "shift-JIS", null, out _).Contains("\u5e73\u548c"),
            "the link element's charset attribute must be honoured");
        True(Parser.DecodeCss(plain, null, null, "shift-JIS", out _).Contains("\u5e73\u548c"),
            "and the referring document's encoding after it");
    }

    [Test]
    public static void StylesheetEncoding_DetectsUtf16CharsetWithoutBom()
    {
        // CSS Syntax Level 3 3.2 (the behavior the WPT at-charset twins pin): a BOM-less
        // sheet whose bytes spell @charset in NUL-interleaved UTF-16 does NOT match the ASCII
        // byte pattern, so no @charset is found and the sheet decodes through the fallback
        // chain - UTF-8 here - whose read drops the non-ASCII rule. (The old CSS 2.1 REC 4.4
        // table read decoded the pattern's own endianness; the official no-BOM cases that need
        // it are the ones their own WPT twins reject, recorded in the 12 November checkpoint
        // as the defective-classification queue.)
        var be = System.Text.Encoding.BigEndianUnicode.GetBytes("@charset \"utf-16\"; .p平 { color: green }");
        True(!Parser.DecodeCss(be, null, null, null, out var usedBe).Contains("平"),
            "a BOM-less NUL-interleaved UTF-16 sheet must fall through to UTF-8 (the rule drops)");
        Equal("utf-8", usedBe);
        var le = System.Text.Encoding.Unicode.GetBytes("@charset \"UTF-16\"; .p平 { color: green }");
        True(!Parser.DecodeCss(le, null, null, null, out var usedLe).Contains("平"),
            "a BOM-less NUL-interleaved UTF-16LE sheet must fall through to UTF-8 as well");
        Equal("utf-8", usedLe);
        // A non-utf-16 declaration inside UTF-16 bytes decodes as UTF-8 per the spec, which
        // mangles it - the observed bytes, not a silently recovered text.
        var misdeclared = System.Text.Encoding.BigEndianUnicode.GetBytes("@charset \"shift-JIS\"; .p { color: green }");
        True(!Parser.DecodeCss(misdeclared, null, null, null, out var usedOther).Contains("平"),
            "a non-utf-16 declaration must not keep the UTF-16 decode");
        Equal("utf-8", usedOther);
    }
}
