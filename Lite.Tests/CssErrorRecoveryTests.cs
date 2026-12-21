using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>CSS 2.1 §4.2 error recovery in the vendored AngleSharp.Css (patch 001): malformed
/// statements and declarations are skipped observing strings and the matching pairs (), [] and
/// {}; a BAD_STRING or BAD_URI invalidates its construct. Each case is lifted from the official
/// suite (at-rule-*, uri-*), where the unpatched parser resynchronised at the wrong token.</summary>
public static class CssErrorRecoveryTests
{
    private static ICssStyleSheet Parse(string css) => new CssParser().ParseStyleSheet(css);

    private static string? Declared(ICssStyleSheet sheet, string selector, string property)
    {
        string? value = null;
        foreach (var rule in sheet.Rules)
            if (rule is ICssStyleRule style && style.SelectorText == selector &&
                style.Style.GetPropertyValue(property) is { Length: > 0 } v)
                value = v;
        return value;
    }

    [Test]
    public static void PercentageRgb_ClampsToTheGamut()
    {
        // Patch 002: 101% clips to 255 (the unclamped byte cast wrapped it to 2); rounding is
        // upstream's (colors-001 needs 50% to be #80, i.e. CSS 'green' at 0% 50% 0%).
        var sheet = Parse("a { color: rgb(50%, 1%, 101%) } b { color: rgb(-5%, 100%, 0%) }");
        Equal("rgba(128, 3, 255, 1)", Declared(sheet, "a", "color"));
        Equal("rgba(0, 255, 0, 1)", Declared(sheet, "b", "color"));
    }

    [Test]
    public static void StrayAtSign_DropsTheMalformedRuleSetThroughItsBlock()
    {
        // at-rule-001: '@ import' is not an at-keyword, so everything up to the end of the
        // following block is one malformed rule set — the div rule must not survive the ';'.
        var sheet = Parse("@ import \"x.css\";\ndiv { color: red }\n* { color: green }");
        Equal(null, Declared(sheet, "div", "color"));
        Equal("rgba(0, 128, 0, 1)", Declared(sheet, "*", "color"));
    }

    [Test]
    public static void UnclosedUrl_IsABadUriAndDropsTheDeclaration()
    {
        // uri-003: url("x"; never closes, so it is not a URI token.
        var sheet = Parse("div { background: url(\"red_box.png\";\n}");
        Equal(null, Declared(sheet, "div", "background-image"));
        // uri-016: whitespace inside an unquoted url( makes a BAD_URI up to the ')'.
        sheet = Parse(".one { background: red url(test/* test); color: green; }");
        Equal(null, Declared(sheet, ".one", "background-color"));
        Equal("rgba(0, 128, 0, 1)", Declared(sheet, ".one", "color"));
    }

    [Test]
    public static void BadString_DropsOnlyItsDeclaration()
    {
        var sheet = Parse("p { color: red; color: \"broken\n; background-color: green }");
        Equal("rgba(255, 0, 0, 1)", Declared(sheet, "p", "color"));
        Equal("rgba(0, 128, 0, 1)", Declared(sheet, "p", "background-color"));
    }

    [Test]
    public static void UnknownAtRule_PreludeObservesBracketPairs()
    {
        // at-rule-013: the ';' inside [ ] does not end @foo; the one after the ( ) group does.
        var sheet = Parse("@media all { #a { color: green; } @foo [; #a { color: red; } ] (; } ) ; #b { color: green; } }");
        var media = (ICssMediaRule)sheet.Rules[0];
        var selectors = media.Rules.OfType<ICssStyleRule>().Select(r => r.SelectorText).ToArray();
        Equal("#a,#b", string.Join(",", selectors));
        Equal("rgba(0, 128, 0, 1)", media.Rules.OfType<ICssStyleRule>().First().Style.GetPropertyValue("color"));
    }

    [Test]
    public static void ComponentScan_RejectsMalformedValues()
    {
        True(CssComponentScan.IsWellFormedValue("red url(a.png) no-repeat"), "a plain value is well formed");
        True(CssComponentScan.IsWellFormedValue("url( \"a b.png\" )"), "a quoted url with spaces is a URI token");
        True(!CssComponentScan.IsWellFormedValue("url(\"a.png\";"), "an unclosed url( is a BAD_URI");
        True(!CssComponentScan.IsWellFormedValue("url(a b.png)"), "whitespace inside an unquoted url is a BAD_URI");
        True(!CssComponentScan.IsWellFormedValue("\"broken\nred"), "a newline ends a BAD_STRING");
        True(!CssComponentScan.IsWellFormedValue("red; color: blue"), "a top-level ';' ends the value");
    }

    [Test]
    public static void EscapedNewlineInString_IsRemoved()
    {
        // Patch 008, CSS 2.1 4.3.7: "the newline itself has to be escaped with a backslash. The
        // newline is subsequently removed from the string" (escapes-000, escaped-newline-001).
        // Upstream appended Environment.NewLine, which put a CR LF into the generated text.
        var sheet = Parse("p { content: \"Th\\\nis \" } q { content: 'a\\\nb' }");
        Equal("\"This \"", Declared(sheet, "p", "content"));
        Equal("\"ab\"", Declared(sheet, "q", "content"));
    }

    [Test]
    public static void EndOfSheet_ClosesOpenConstructs()
    {
        // Patch 009, CSS 2.1 4.2: "User agents must close all open constructs (for example:
        // blocks, parentheses, brackets, rules, strings, and functions) at the end of the style
        // sheet." eof-002 ends inside rgb(, uri-017 inside url(" and url(.
        Equal("rgba(0, 128, 0, 1)", Declared(Parse("div { color: rgb(0, 128, 0"), "div", "color"));
        Equal("url(\"green.png\")", Declared(Parse("p { background-image: url(\"green.png"), "p", "background-image"));
        Equal("url(\"green.png\")", Declared(Parse("p { background-image: url(green.png"), "p", "background-image"));
        // Only the end of the sheet closes them: the scan of a value cut short by Lite's raw
        // rescue still reports the unclosed url( as malformed.
        True(!CssComponentScan.IsWellFormedValue("url(\"a.png\""), "an unclosed url( in a standalone value");
    }

    [Test]
    public static void SheetUrls_ResolveAgainstTheSheetNotTheDocument()
    {
        // CSS 2.1 §4.3.4: partial URLs are relative to the style sheet's source (c64-uri-000).
        const string sheet = "http://example.test/css/support/a.css";
        var rebased = Lite.Parser.RebaseUrls(
            "p { background: red url(support/x.png); }\n" +
            "q { background-image: URL( 'y.png' ); }\n" +
            "/* url(comment.png) */ s::before { content: \"url(text.png)\"; }\n" +
            "t { background: url(#frag) url(data:image/png;base64,AA==) url(http://other.test/z.png); }\n" +
            "u { background: myurl(not.png); }", sheet);
        True(rebased.Contains("url(\"http://example.test/css/support/support/x.png\")"), rebased);
        True(rebased.Contains("url(\"http://example.test/css/support/y.png\")"), rebased);
        True(rebased.Contains("/* url(comment.png) */"), "comments are copied verbatim");
        True(rebased.Contains("\"url(text.png)\""), "strings are copied verbatim");
        True(rebased.Contains("url(#frag)") && rebased.Contains("url(data:image/png;base64,AA==)") &&
             rebased.Contains("url(http://other.test/z.png)"), "fragment, data and absolute URLs stay");
        True(rebased.Contains("myurl(not.png)"), "only the url( function is rewritten");

        // An @import'ed sheet's URLs are relative to the imported sheet.
        var inlined = Lite.Parser.InlineImportsCore("@import url(sub/b.css);", "http://example.test/page.html",
            (_, _) => ("p { background: url(img.png); }", "utf-8"));
        True(inlined.Contains("url(\"http://example.test/sub/img.png\")"), inlined);
    }

    [Test]
    public static void AtImport_HonorsLeadingPositionEofClosureAndEscapedUrls()
    {
        // CSS 2.1 §6.3: @import is ignored after any non-ignored statement other than @charset/@import.
        var fetched = new List<string>();
        (string Css, string Charset)? Fetch(string url, string? _)
        {
            fetched.Add(url);
            return ("p { color: green; }", "utf-8");
        }

        var afterRule = Lite.Parser.InlineImportsCore(
            "body { color: green; }\n@import url(\"red.css\");",
            "http://example.test/page.html",
            Fetch);
        Equal(0, fetched.Count);
        True(afterRule.Contains("@import"), "non-leading @import stays untouched for the CSS parser");

        // CSS 2.1 §6.3 + §4.2: garbage before @import also terminates the @import prologue (at-import-011).
        var afterGarbage = Lite.Parser.InlineImportsCore(
            "# :unknownpseudo\n@import \"red.css\";\np { color: green; }",
            "http://example.test/page.html",
            Fetch);
        Equal(0, fetched.Count);
        True(afterGarbage.Contains("# :unknownpseudo"), "garbage before @import is preserved");

        // CSS 2.1 §4.2: open string, open url(, and missing semicolon at EOF all close cleanly (eof-005/006, uri-018).
        var eofString = Lite.Parser.InlineImportsCore("@import \"green.css", "http://example.test/page.html", Fetch);
        True(eofString.Contains("color: green"), "unclosed string @import at EOF expands");
        Equal("http://example.test/green.css", fetched[^1]);

        var eofNoSemi = Lite.Parser.InlineImportsCore("@import \"green2.css\"", "http://example.test/page.html", Fetch);
        True(eofNoSemi.Contains("color: green"), "@import without trailing semicolon at EOF expands");
        Equal("http://example.test/green2.css", fetched[^1]);

        var eofUrl = Lite.Parser.InlineImportsCore("@import url(green3.css", "http://example.test/page.html", Fetch);
        True(eofUrl.Contains("color: green"), "unclosed url( @import at EOF expands");
        Equal("http://example.test/green3.css", fetched[^1]);

        // CSS 2.1 §4.3.4: escaped parens inside unquoted url(...) unescape before resolution (cascade-import-001).
        fetched.Clear();
        Lite.Parser.InlineImportsCore(
            "@import url(data:text/css,@import%20url\\(data:text/css,p%7Bcolor:red%7D\\););",
            "http://example.test/page.html",
            Fetch);
        Equal(1, fetched.Count);
        Equal("data:text/css,@import%20url(data:text/css,p%7Bcolor:red%7D);", fetched[0]);
    }

    [Test]
    public static void AtImport_IgnoredStatementsDoNotEndTheImportPrologue()
    {
        // CSS 2.1 §6.3: only a NON-IGNORED statement other than @charset/@import makes a later
        // @import ignored; §4.2 ignores unknown at-rules, malformed known at-rules and rule sets
        // with an invalid selector, so an @import after them still applies.
        const string Base = "http://example.test/page.html";
        var fetched = new List<string>();
        (string Css, string Charset)? Fetch(string url, string? _)
        {
            fetched.Add(url);
            return (".import { color: green; }", "utf-8");
        }

        string Inline(string css)
        {
            fetched.Clear();
            return Lite.Parser.InlineImportsCore(css, Base, Fetch);
        }

        // at-import-009: known but invalid at-rules.
        var known = Inline("@media;\n@page;\n@charset;\n@import \"green.css\";");
        Equal(1, fetched.Count);
        True(known.Contains(".import { color: green; }"), "@import after '@media;' and '@page;' expands");
        // at-rule-008: an unknown at-rule, with or without a block.
        Inline("@badat-rule foo;\n@import \"green.css\";");
        Equal(1, fetched.Count);
        Inline("@unknown-block x { a: b; }\n@import \"green.css\";");
        Equal(1, fetched.Count);
        // at-import-010 / at-rule-009: rule sets with an invalid selector, block included.
        Inline("# { background: red; }\n:unknownpseudo { background: red; }\n@import \"green.css\";");
        Equal(1, fetched.Count);
        Inline("1badselector\n{\n someprop:someval;\n}\n@import \"green.css\";");
        Equal(1, fetched.Count);

        // Valid statements still end the prologue: an empty rule set (at-rule-007), a valid
        // @media block (at-rule-004) and @font-face.
        Inline("foo{}\n@import \"red.css\";");
        Equal(0, fetched.Count);
        Inline("@media print { p { color: red; } }\n@import \"red.css\";");
        Equal(0, fetched.Count);
        Inline("@font-face { font-family: x; }\n@import \"red.css\";");
        Equal(0, fetched.Count);
        // at-import-011: an ignored rule set's prelude runs through ';' to its '{', so the
        // @import inside it belongs to the ignored statement, and 'p {...}' ends the prologue.
        var garbage = Inline("# :unknownpseudo\n@import \"red.css\";\n.import { color: red; }\np { color: green; }\n@import \"red.css\";");
        Equal(0, fetched.Count);
        True(garbage.Contains("# :unknownpseudo"), "the ignored statement is kept for the CSS parser");
    }

    [Test]
    public static void AtImport_ImportedSheetClosesItsOwnConstructs()
    {
        // CSS 2.1 §4.2 "Unexpected end of style sheet" + §6.3: an imported sheet is a sheet of
        // its own, so a statement or construct still open at its end closes there and never
        // reaches into the importing sheet's rules (at-charset-034: UTF-8 bytes behind a
        // UTF-16BE BOM decode to one run of identifier characters with no '{').
        const string Base = "http://example.test/page.html";
        string Imported(string importedCss)
        {
            var css = Lite.Parser.InlineImportsCore("@import \"x.css\";\ndiv { color: green }", Base,
                (_, _) => (importedCss, "utf-16be"));
            return new AngleSharp.Css.Parser.CssParser().ParseStyleSheet(css).Rules
                .OfType<ICssStyleRule>().LastOrDefault(r => r.SelectorText == "div")?.Style.GetPropertyValue("color") ?? "";
        }

        Equal("rgba(0, 128, 0, 1)", Imported("⻦颟鿤몔ഊ†捯汯爺⁲敤㬍੽"));
        Equal("rgba(0, 128, 0, 1)", Imported("p { color: red"));          // open block
        Equal("rgba(0, 128, 0, 1)", Imported("p { content: \"open"));     // open string
        Equal("rgba(0, 128, 0, 1)", Imported("p { color: red } /* open")); // open comment
        Equal("rgba(0, 128, 0, 1)", Imported("p:not(.a"));                 // open function in a prelude
        Equal("rgba(0, 128, 0, 1)", Imported("@media screen"));            // at-rule prelude
        Equal("rgba(0, 128, 0, 1)", Imported("p { background: url(a.png"));

        // A complete sheet is passed through untouched.
        const string Complete = "@charset \"x\"; p { color: red; } <!-- q { a: b } -->";
        Equal(Complete, Lite.Parser.CloseOpenConstructs(Complete));
        Equal("p { a: \"b\"}", Lite.Parser.CloseOpenConstructs("p { a: \"b"));
        Equal("x[a]{}", Lite.Parser.CloseOpenConstructs("x[a"));
        Equal("@media x;", Lite.Parser.CloseOpenConstructs("@media x"));
    }

    [Test]
    public static void SelectorValidation_EnforcesCss21GrammarAndCaseInsensitivePseudos()
    {
        // Patch 010, CSS 2.1 §4.1.7 / §5.2.1: empty selector items drop the rule (bad-selector-001).
        Equal(0, Parse("body,,div { color: red; }").Rules.Length);
        Equal(0, Parse(",div { color: red; }").Rules.Length);
        Equal(0, Parse("div, { color: red; }").Rules.Length);

        // CSS 2.1 §5.10 / §5.12: nothing may follow a pseudo-element (pseudo-014/016, c25-pseudo-elmnt-000).
        Equal(0, Parse("p:first-line[id=\"p1\"], #p1 { color: red; }").Rules.Length);
        Equal(0, Parse("p:first-line+p, #p1 { color: red; }").Rules.Length);
        Equal(0, Parse("p:first-line.two { color: red; }").Rules.Length);

        // CSS 2.1 §4.1.3: class/ID identifiers cannot start with digit or '-' + digit (ident-003).
        Equal(0, Parse(".-1ident, .three { color: red; }").Rules.Length);
        Equal(0, Parse("#-1ident, .four { color: red; }").Rules.Length);
        Equal(1, Parse(".-ident, .one { color: green; }").Rules.Length);
        // …nor with two hyphens: the whole list is ignored so `.one` keeps its green (ident-020).
        Equal(0, Parse(".--ident, .one { color: red; }").Rules.Length);
        Equal(0, Parse("#--ident, .two { color: red; }").Rules.Length);

        // CSS 2.1 §4.1.3: pseudo-class and pseudo-element names are ASCII case-insensitive (pseudo-007/008).
        var pseudoSheet = Parse("div:fiRsT-cHiLd { color: green; } div:bEfOre { content: 'A'; } div:aFtEr { content: 'B'; }");
        Equal(3, pseudoSheet.Rules.Length);
        Equal("rgba(0, 128, 0, 1)", Declared(pseudoSheet, "div:first-child", "color"));
        Equal("\"A\"", Declared(pseudoSheet, "div:before", "content"));
        Equal("\"B\"", Declared(pseudoSheet, "div:after", "content"));
    }

    [Test]
    public static void ColorSyntax_RejectsFourDigitHexAndMixedRgbUnits()
    {
        // Patch 011, CSS 2.1 §4.3.6: 4-digit hex (#1000) and mixed integer/percentage rgb() are invalid
        // (color-030, outline-color-030, colors-004).
        Equal((string?)null, Declared(Parse("div { color: #1000; }"), "div", "color"));
        Equal((string?)null, Declared(Parse("div { color: #11223344; }"), "div", "color"));
        Equal((string?)null, Declared(Parse("div { color: rgb(100%, 0, 0); }"), "div", "color"));
        Equal("rgba(0, 128, 0, 1)", Declared(Parse("div { color: #008000; }"), "div", "color"));
        Equal("rgba(0, 128, 0, 1)", Declared(Parse("div { color: rgb(0, 128, 0); }"), "div", "color"));
        Equal("rgba(255, 0, 0, 1)", Declared(Parse("div { color: rgb(100%, 0%, 0%); }"), "div", "color"));
    }

    [Test]
    public static void DeclarationPropertyValidationAndSelectorEscapedNewline()
    {
        // Patch 012, CSS 2.1 §4.1.1: property names must be IDENT tokens, not STRING (quoted-keywords-001).
        Equal((string?)null, Declared(Parse("div { 'color': red; }"), "div", "color"));
        // CSS 2.1 §4.2: missing property name ':red;' skips to ';' and preserves 'color: green' (malformed-decl-008).
        Equal("rgba(0, 128, 0, 1)", Declared(Parse("div { :red; color: green; }"), "div", "color"));
        // CSS 2.1 §4.3.7: escaped newline in a selector string is removed (strings-000).
        var sheet = Parse("p[title=\"this is\\\n a test\"] { color: green; }");
        Equal(1, sheet.Rules.Length);
        Equal("p[title=\"this is a test\"]", ((ICssStyleRule)sheet.Rules[0]).SelectorText);
    }

    [Test]
    public static void BangImportant_AllowsWhitespaceBeforeTheKeyword()
    {
        // Patch 013, CSS 2.1 §4.1.9: the priority is '!' followed by optional whitespace and
        // 'important' - the official suite spells it '! important' (cascade-012's imported
        // sheet). Upstream required the exact string "!important", so the declaration lost its
        // priority and a later normal rule won.
        var sheet = Parse("a { color: green ! important } b { color: red !important } " +
                          "c { color: blue !  IMPORTANT } d { color: black important }");
        foreach (var selector in new[] { "a", "b", "c" })
        {
            var rule = sheet.Rules.OfType<ICssStyleRule>().First(r => r.SelectorText == selector);
            Equal("important", rule.Style.GetPropertyPriority("color"));
            True(rule.Style.GetPropertyValue("color") is { Length: > 0 } value && !value.Contains('!'),
                $"{selector}: the priority is not part of the value, got {rule.Style.GetPropertyValue("color")}");
        }
        // Without the bang it is not a priority; the value itself stays.
        var d = sheet.Rules.OfType<ICssStyleRule>().First(r => r.SelectorText == "d");
        Equal("", d.Style.GetPropertyPriority("color"));
    }

    [Test]
    public static void NegativeBorderWidth_InvalidatesTheDeclaration()
    {
        // Patch 016, CSS 2.1 §8.5.1: border widths cannot be negative, and §4.2 drops an
        // invalid declaration whole. Upstream accepted '-1px' as a <line-width>, so
        // 'border: red solid -1px' replaced the earlier green 8px border (border-width-010).
        var sheet = Parse("a { border-color: green; border-width: 8px; border-style: solid; border: red solid -1px }" +
                          " b { border-top-width: -2px } c { border-width: 1px -3px } d { border: 0 solid; border-top-width: 2px }");
        var a = sheet.Rules.OfType<ICssStyleRule>().First(r => r.SelectorText == "a");
        Equal("8px", a.Style.GetPropertyValue("border-top-width"));
        Equal("rgba(0, 128, 0, 1)", a.Style.GetPropertyValue("border-top-color"));
        var b = sheet.Rules.OfType<ICssStyleRule>().First(r => r.SelectorText == "b");
        Equal("", b.Style.GetPropertyValue("border-top-width"));
        var c = sheet.Rules.OfType<ICssStyleRule>().First(r => r.SelectorText == "c");
        Equal("", c.Style.GetPropertyValue("border-right-width"));
        // Zero and positive widths stay valid.
        var d = sheet.Rules.OfType<ICssStyleRule>().First(r => r.SelectorText == "d");
        Equal("2px", d.Style.GetPropertyValue("border-top-width"));
        Equal("0", d.Style.GetPropertyValue("border-left-width"));
    }

    [Test]
    public static void MatchingPairs_CloseOnlyWithTheirOwnCloser()
    {
        // Patch 017, CSS 2.1 §4.2 ("observing the rules for matching pairs of (), [], {}") and
        // CSS Syntax 3 §5.4.7: inside '(' a ']' or '}' is an ordinary token. One counter for ()
        // and [] closed `[ ( ] )` at the ']', so the '}' after it ended the div rule and
        // `#div4{color: red}` became a rule of its own (blocks-001).
        var sheet = Parse("div { \\} \"string}\\\" }\" #div1{color:red} {}#div5{color: red}\n" +
                          "( } #div2{color: red} ) [ } #div3{color: red} ] [ ( ] ) } #div4{color: red} ] }\n" +
                          "#ok { color: green }");
        foreach (var id in new[] { "#div1", "#div2", "#div3", "#div4", "#div5" })
            Equal(null, Declared(sheet, id, "color"));
        Equal("rgba(0, 128, 0, 1)", Declared(sheet, "#ok", "color"));
        // An unknown at-rule's prelude: the ';' inside '[' does not end it.
        sheet = Parse("@foo [ ( ] ) ; #x { color: red } ] ;\n#y { color: green }");
        Equal(null, Declared(sheet, "#x", "color"));
        Equal("rgba(0, 128, 0, 1)", Declared(sheet, "#y", "color"));
        // A malformed declaration-block item: the '}' inside '[' does not close the block.
        sheet = Parse("#p { 12 [ ( ] ) } color: red ] ; color: green }");
        Equal("rgba(0, 128, 0, 1)", Declared(sheet, "#p", "color"));
    }

    private static string? DeclaredIn(ICssRuleList rules, string selector, string property)
    {
        string? value = null;
        foreach (var rule in rules)
            if (rule is ICssStyleRule style && style.SelectorText == selector &&
                style.Style.GetPropertyValue(property) is { Length: > 0 } v)
                value = v;
            else if (rule is ICssGroupingRule group && DeclaredIn(group.Rules, selector, property) is { } inner)
                value = inner;
        return value;
    }

    [Test]
    public static void StatementsEndAtTheirOwnBlockOrTheEnclosingClose()
    {
        // Patch 014, CSS 2.1 §4.2 / CSS Syntax 3 §5.4. A top-level stray '}' is a token of the
        // malformed at-rule, which runs on to its ';' (matching-brackets-001): ending at the '}'
        // let the rest of the prelude swallow the next rule.
        var sheet = Parse("@foo ] } ) test-token [ ; # { color: red } ] ;\n#semicolon { color: green }");
        Equal("rgba(0, 128, 0, 1)", Declared(sheet, "#semicolon", "color"));
        // Inside a group, an at-rule without ';' ends at the group's '}' and does not eat the
        // rule after the group (at-rule-013's `@import "x" }`).
        sheet = Parse("@media all { #eob { background: transparent } @import \"x.css\" }\n#eob { color: green }");
        Equal("rgba(0, 128, 0, 1)", Declared(sheet, "#eob", "color"));
        Equal("rgba(0, 0, 0, 0)", DeclaredIn(sheet.Rules, "#eob", "background-color"));
        sheet = Parse("@media all { #c { color: green } @import \"x.css\" [; #c { color: red } ] }\n#d { color: green }");
        Equal("rgba(0, 128, 0, 1)", DeclaredIn(sheet.Rules, "#c", "color"));
        Equal("rgba(0, 128, 0, 1)", Declared(sheet, "#d", "color"));
        // A declaration-block item that is not a declaration ends at its own block or ';'
        // (CSS Syntax 3 "consume a block's contents"; malformed-decl-block-001).
        sheet = Parse("#p3 {@foo {color: red} color: green}\n" +
                      "#p6 {color: orange; 12 @page {color: red} color: green}\n" +
                      "#p7 {@foo {color: red}; color: green}\n" +
                      "#p4 {12; color: green}\n#p5 {color: green; 12 color: red}");
        foreach (var id in new[] { "#p3", "#p6", "#p7", "#p4", "#p5" })
            Equal("rgba(0, 128, 0, 1)", Declared(sheet, id, "color"));
        // A *known* at-rule inside a declaration block is a malformed declaration that runs to
        // the end of the declaration, so the trailing declaration after its block is dropped
        // (declarations-009 #c/#d); an unknown at-keyword is skipped through its block and the
        // next declaration still applies (#e). A leading anonymous block belongs to the malformed
        // declaration, so the string/block item runs on to its ';' (blocks-and-strings-001).
        sheet = Parse("#c { color: green; @media { #c { color: red !important } } color: red; }\n" +
                      "#d { color: red; @media { #c { color: red !important } }; color: green; }\n" +
                      "#e { color: green; @foo [ color: red; } #e { color: red; } ] }\n" +
                      "#g { {{}}[]''; color: green; }");
        foreach (var id in new[] { "#c", "#d", "#e", "#g" })
            Equal("rgba(0, 128, 0, 1)", Declared(sheet, id, "color"));
        // A malformed nested rule inside a declaration block stops at that block's '}' and
        // the following rule survives.
        sheet = Parse("a { color: green; *zoom: 1 }\nb { color: green }");
        Equal("rgba(0, 128, 0, 1)", Declared(sheet, "a", "color"));
        Equal("rgba(0, 128, 0, 1)", Declared(sheet, "b", "color"));
    }

    [Test]
    public static void TopLevelStrayCloseBrace_StaysInMalformedRulePrelude()
    {
        // Patch 019, CSS 2.1 §4.2 ("Malformed statements"): a top-level stray '}' in a rule
        // prelude is an ordinary token of that prelude, so the following '{ background: red }'
        // block belongs to the invalid selector and is dropped (font-family-invalid-characters-003).
        var sheet = Parse(
            "#div3 { font-family: test}foo, Ahem; }\n" +
            "body { background: red; }\n" +
            "#ok { color: green; }");
        Equal(null, Declared(sheet, "body", "background-color"));
        Equal("rgba(0, 128, 0, 1)", Declared(sheet, "#ok", "color"));

        // Matching pairs inside a declaration block: an open '(' or '[' must not let an inner '}'
        // close the rule in either the CSS parser or the raw-background rescue
        // (font-family-invalid-characters-002/004).
        var html =
            "<!DOCTYPE html><style>" +
            "#div2 { font-family: test(foo, Ahem; } body { background: red;}) }" +
            "#div3 { font-family: test[foo, Ahem; } body { background: red;}] }" +
            "</style><body><div id='div2'>2</div></body>";
        var page = Parser.ParseChildPage(html, isSrcdoc: true, "http://test/", 800, 600);
        Lite.Models.LayoutNode? body = null;
        void Walk(Lite.Models.LayoutNode n) { if (n.TagName == "BODY") body = n; foreach (var c in n.Children) Walk(c); }
        Walk(page.Root);
        True(body != null, "expected BODY node");
        Equal(SkiaSharp.SKColors.Transparent.ToString(), Lite.Extensions.StyleExtensions.GetBackgroundColor(body!).ToString());
    }

    [Test]
    public static void FontShorthand_ResetsOmittedSubpropertiesToInitial()
    {
        // Patch 020, CSS 2.1 §15.8: 'font: 16px serif' must reset line-height, font-style,
        // font-variant and font-weight to their initial 'normal' values rather than letting
        // an ancestor's 'font: 20px/1 Ahem' leak line-height: 1 (numbers-units-018).
        var sheet = Parse("p { font: 16px serif; }");
        Equal("normal", Declared(sheet, "p", "line-height"));
        Equal("normal", Declared(sheet, "p", "font-style"));
        Equal("normal", Declared(sheet, "p", "font-variant"));
        Equal("normal", Declared(sheet, "p", "font-weight"));
    }

    [Test]
    public static void HexEscape_LineFeedTerminator_KeepsTheDeclaration()
    {
        // Patch 010: CSS 2.1 4.1.3 — a hex escape is up to six hex digits plus ONE optional
        // whitespace terminator, and the terminator belongs to the escape. The raw-value
        // scanner (ContentFrom/AppendQuoted) used to read only one character past the
        // backslash, so the line feed terminating '\00000a' was mistaken for a raw newline
        // (BAD_STRING) and the whole declaration was dropped — escaped-newline-001's
        // 'content: "Filler\<LF>…Text\00000a<LF>…Filler Text"' rendered no ::before at all.
        var sheet = Parse("div:before { content: \"Text\\00000a\nMore\"; }");
        Equal("\"Text\\a More\"", Declared(sheet, "div:before", "content"));

        // A raw (unescaped) newline inside a string is still a BAD_STRING and drops only
        // its own declaration — the recovery the class exists to pin.
        sheet = Parse("p { color: red; content: \"broken\n; background-color: green }");
        Equal(null, Declared(sheet, "p", "content"));
        Equal("rgba(0, 128, 0, 1)", Declared(sheet, "p", "background-color"));
    }
}
