using System.Text;
using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using AngleSharp.Xml.Parser;
using Lite.Scripting.Runtime;

namespace Lite.Scripting.Dom;

/// <summary>DOM Parsing and Serialization <c>DOMParser.prototype.parseFromString(str, type)</c>.
/// Supports <c>text/html</c> and the four XML MIME types (<c>text/xml</c>, <c>application/xml</c>,
/// <c>application/xhtml+xml</c>, <c>image/svg+xml</c>), honoring HTML5 §9.2 XHTML DTD named
/// character references and returning a <c>&lt;parsererror&gt;</c> document on XML well-formedness
/// errors.</summary>
internal static class JsDomParser
{
    private static readonly IBrowsingContext SharedContext = BrowsingContext.New(Configuration.Default.WithXml());
    private static readonly HtmlParser SharedHtmlParser = new(new HtmlParserOptions(), SharedContext);
    private static readonly XmlParser SharedXmlParser = new(new XmlParserOptions(), SharedContext);

    internal static JsDocument ParseFromString(Engine engine, string? str, string? type)
    {
        var input = str ?? "";
        var mime = type ?? "";
        if (mime is not ("text/html" or "text/xml" or "application/xml" or "application/xhtml+xml" or "image/svg+xml"))
            throw JsErrors.Dom(engine, "TypeError", $"Failed to execute 'parseFromString' on 'DOMParser': The provided value '{mime}' is not a valid enum value of type SupportedType.");

        IDocument parsed;
        if (mime == "text/html")
        {
            parsed = SharedHtmlParser.ParseDocument(input);
        }
        else
        {
            var utf8 = System.Text.Encoding.UTF8.GetBytes(input);
            var rewritten = XhtmlNamedEntities.Apply(utf8);
            var xmlText = System.Text.Encoding.UTF8.GetString(rewritten);
            try
            {
                parsed = SharedXmlParser.ParseDocument(xmlText);
            }
            catch (Exception ex)
            {
                var msg = System.Net.WebUtility.HtmlEncode(ex.Message);
                parsed = SharedXmlParser.ParseDocument(
                    $"<parsererror xmlns=\"http://www.mozilla.org/newlayout/xml/parsererror.xml\">XML Parsing Error: {msg}</parsererror>");
            }
        }

        return JsDomImplementation.WrapDocument(engine, parsed);
    }
}
