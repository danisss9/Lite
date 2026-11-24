using Lite;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Regression pins for AngleSharp.Css value-computation crashes surfaced by the
/// 18-19 November HTML5 banking baseline (P0 crash closure).</summary>
public static class CssValueComputeTests
{
    [Test]
    public static void TextShadow_TwoLengthFormWithoutBlurOrColor_DoesNotThrow()
    {
        // select-as-listbox-default-styles.tentative.html sets `text-shadow: 0px 0px;`
        // (omitted blur radius and color); CssShadowValue.Compute used to NRE on null _blurRadius/_color.
        var page = Parser.ParseChildPage(
            "<!doctype html><style>div { text-shadow: 0px 0px; }</style><div>ok</div>",
            isSrcdoc: true, "http://test/", 800, 600);
        True(page.Root is not null, "Page with two-length text-shadow should parse and style without throwing.");
    }

    [Test]
    public static void CssAnyValue_CompositeConverter_DoesNotStackOverflow()
    {
        // caret-display-list-002.html and select-fixedpos-crash.html triggered infinite recursion
        // in CssAnyValue.Compute when a composite converter returned another CssAnyValue.
        var page = Parser.ParseChildPage(
            "<!doctype html><style>select { position: fixed; inset: auto; appearance: none; } " +
            "div { caret-color: auto; text-shadow: 1px 2px; }</style>" +
            "<select><option>a</option></select><div>ok</div>",
            isSrcdoc: true, "http://test/", 800, 600);
        True(page.Root is not null, "Page with raw/unknown CSS values should compute without overflowing the stack.");
    }
}
