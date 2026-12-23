using System.Net;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using Lite.Network;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Outside list markers (§12.5.1), generated content that generates nothing (§12.2) and
/// style sheets named by the HTTP 'Link' header, as the authored reference pages need them.</summary>
public static class ListMarkerTests
{
    private static (LayoutNode Root, SKBitmap Pixels) Render(string css, string body)
    {
        var page = Parser.ParseChildPage("<!DOCTYPE html><html><head><style>html,body{margin:0} ul,ol{margin:0;padding:0 0 0 100px}" + css +
            "</style></head><body>" + body + "</body></html>", isSrcdoc: true, "http://test/", 300, 200);
        return (page.Root, Drawer.DrawToBitmap(300, 200, page.Root, new Viewport { ViewportHeight = 200, OverlayScrollbars = true }));
    }

    private static IEnumerable<LayoutNode> Walk(LayoutNode n) => n.Children.SelectMany(Walk).Prepend(n);
    private static LayoutNode Find(LayoutNode root, string id) => Walk(root).First(n => n.Id == id);

    private static SKRectI Ink(SKBitmap bitmap, Func<SKColor, bool> wanted)
    {
        var (l, t, r, b) = (int.MaxValue, int.MaxValue, -1, -1);
        for (var y = 0; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++)
                if (wanted(bitmap.GetPixel(x, y)))
                    (l, t, r, b) = (Math.Min(l, x), Math.Min(t, y), Math.Max(r, x + 1), Math.Max(b, y + 1));
        return new SKRectI(l, t, r, b);
    }

    private static string Square(int size)
    {
        using var bitmap = new SKBitmap(size, size);
        bitmap.Erase(SKColors.Red);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return "data:image/png;base64," + Convert.ToBase64String(data.ToArray());
    }

    [Test]
    public static void NumberMarker_EndsOneSpaceBeforeTheItem()
    {
        // c563-list-type-001: "1. " is the marker, so its text stops where its own space starts.
        var (_, pixels) = Render("li{font:40px/50px Ahem;list-style:upper-alpha} span{display:block;height:50px;margin-left:10px;background:blue}",
            "<ol><li><span></span></li></ol>");
        using (pixels)
            // Ahem's space is one em (40px) wide.
            Equal(60, Ink(pixels, c => c.Red < 128 && c.Blue < 128).Right);
    }

    [Test]
    public static void ImageMarker_StandsOnTheBaselineAndTheLineHoldsIt()
    {
        // c564-list-img-000, c566-list-stl-001.
        foreach (var (body, size, line) in new[] { ("X", 10, 20), ("X", 36, 40), ("", 36, 40) })
        {
            var (root, pixels) = Render($"li{{font:20px/20px Ahem;color:blue;list-style-image:url({Square(size)})}}", $"<ul><li id=i>{body}</li></ul>");
            using (pixels)
            {
                // Ahem: 16px above the baseline, 4px below.
                Equal($"{line}", $"{Find(root, "i").Box.BorderBox.Height}");
                var baseline = line - 4;
                Equal($"{new SKRectI(93 - size, baseline - size, 93, baseline)}", $"{Ink(pixels, c => c == SKColors.Red)}");
                if (body.Length > 0)
                    Equal($"{new SKRectI(100, baseline - 16, 120, line)}", $"{Ink(pixels, c => c == SKColors.Blue)}");
            }
        }
    }

    [Test]
    public static void ImageMarker_OnlyRaisesTheFirstLine()
    {
        var (root, pixels) = Render($"li{{width:20px;font:20px/20px Ahem;list-style-image:url({Square(36)})}}", "<ul><li id=i>X X</li></ul>");
        pixels.Dispose();
        Equal("60", $"{Find(root, "i").Box.BorderBox.Height}");
    }

    [Test]
    public static void InheritedContent_GeneratesNoBox()
    {
        // content-160: 'content' computes to 'normal' on the element, so that is what is inherited.
        foreach (var value in new[] { "inherit", "INHERIT", "initial", "normal", "none" })
        {
            var (root, pixels) = Render($"div{{content:'FAIL'}} div:before,div:after{{content:{value}}}", "<div>text</div>");
            pixels.Dispose();
            True(!Walk(root).Any(n => n.TagName.StartsWith("#pseudo")), $"content: {value} generated a box");
        }
    }

    [Test]
    public static void LinkHeader_NamesItsStyleSheets()
    {
        var sheets = LinkHeader.StyleSheets(["<a.css>; rel=\"stylesheet\", <b,c;d.css>; media=\"print, tv\"; REL=StyleSheet",
            "<x>; rel=\"next\", <alt.css>; rel=\"alternate stylesheet\", <y.css>; title=\"a, rel=stylesheet\", bad; rel=stylesheet"]);
        Equal("a.css|;b,c;d.css|print, tv", string.Join(";", sheets.Select(s => $"{s.Href}|{s.Media}")));
        Equal(0, LinkHeader.StyleSheets(["", "<", "<a"]).Count);
    }

    [Test]
    public static void LinkHeaderSheets_ComeBeforeTheDocumentsOwnAndStayHidden()
    {
        // HTML 4.01 §14.6, cascade-import-002.
        using var listener = new HttpListener();
        var port = FreePort();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        _ = Task.Run(() =>
        {
            try
            {
                while (true)
                {
                    var context = listener.GetContext();
                    var (type, text) = context.Request.Url!.AbsolutePath switch
                    {
                        "/one.css" => ("text/css", "#a{color:lime} #b{color:red} #c{color:red}"),
                        "/two.css" => ("text/css", "#b{color:lime} #c{color:red}"),
                        _ => ("text/html", "<!DOCTYPE html><head><style>#c{color:lime}</style></head><body><p id=a>a<p id=b>b<p id=c>c" +
                            "<script>document.body.title = document.querySelectorAll('style').length + ' ' + document.head.childNodes.length</script>"),
                    };
                    if (type == "text/html")
                        context.Response.AppendHeader("Link", "<one.css>; rel=\"stylesheet\", </two.css>; rel=\"stylesheet\"");
                    context.Response.ContentType = type;
                    context.Response.Close(System.Text.Encoding.UTF8.GetBytes(text), willBlock: true);
                }
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException) { }
        });
        var root = Parser.TraversePage(new NavigationRequest($"http://127.0.0.1:{port}/page.html")).Root;
        foreach (var id in new[] { "a", "b", "c" })
            Equal(SKColors.Lime.ToString(), Find(root, id).GetColor().ToString());
        Equal("1 1", Walk(root).First(n => n.TagName == "BODY").Attributes.GetValueOrDefault("title"));
        listener.Stop();
    }

    private static int FreePort()
    {
        var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        try { return ((IPEndPoint)probe.LocalEndpoint).Port; }
        finally { probe.Stop(); }
    }
}
