using Lite;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Pins the HTML §4.8.1 Image named constructor (S3 batch 3): new Image(width?,
/// height?) returns a DETACHED img element with the width/height content attributes set,
/// and Image.prototype IS HTMLImageElement.prototype exposed as a non-writable,
/// non-enumerable, non-configurable own property — the exact descriptor
/// html/semantics/embedded-content/the-img-element/Image-constructor.html asserts.
///
/// Both ways: the negative assertions fail if the registration is wrong — Image must not
/// BE HTMLImageElement (it is a named constructor over it), the created element must be
/// detached, and the prototype descriptor must not stay writable/configurable.</summary>
public static class Html5BatchS3ImageTests
{
    private static JsEngine Parsed(string html)
    {
        var engine = Parser.ParseChildPage(html, isSrcdoc: true, "http://test/", 800, 600).Engine!;
        JsEngine.Instance = engine;
        return engine;
    }

    private static void Run(JsEngine engine, string js) => engine.RawEngine.Execute(js);

    private static string Eval(JsEngine engine, string expr) => engine.RawEngine.Evaluate(expr).ToString() ?? "";

    [Test]
    public static void Image_ConstructorReturnsDetachedImgElement()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            var img = new Image();
            globalThis.out = [img.localName, img.namespaceURI, img.parentNode === null,
              img instanceof HTMLImageElement, img instanceof Image, img instanceof HTMLElement,
              Object.getPrototypeOf(img) === HTMLImageElement.prototype].join('|');
            """);
        Equal("img|http://www.w3.org/1999/xhtml|true|true|true|true|true", Eval(engine, "out"));
    }

    [Test]
    public static void Image_SharesHtmlImageElementPrototypeWithStrictDescriptor()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            var desc = Object.getOwnPropertyDescriptor(Image, 'prototype');
            globalThis.out = [Image.prototype === HTMLImageElement.prototype,
              Image.name, Object.getPrototypeOf(Image) === Function.prototype,
              Object.getPrototypeOf(Image.prototype) === HTMLElement.prototype,
              desc.writable, desc.enumerable, desc.configurable,
              Image !== HTMLImageElement].join('|');
            """);
        Equal("true|Image|true|true|false|false|false|true", Eval(engine, "out"));
    }

    [Test]
    public static void Image_WidthHeightSetContentAttributes()
    {
        var engine = Parsed("<!doctype html><body></body></html>");
        Run(engine, """
            var img = new Image(100, 200);
            var plain = new Image();
            globalThis.out = [img.getAttribute('width'), img.getAttribute('height'),
              plain.getAttribute('width'), plain.getAttribute('height')].join('|');
            """);
        Equal("100|200||", Eval(engine, "out")); // JS join renders null as the empty string
    }
}
