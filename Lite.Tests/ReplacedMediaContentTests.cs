using Lite;
using Lite.Models;
using SkiaSharp;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// HB4 wave 1 — the replaced-element rules that the embedding tests turn on (REC §14.4, with
/// §4.8.6 for what a media element "represents" and §4.8.9 for the video poster):
///
/// 1. A media element is a replaced element, so what is written inside it is fallback content
///    and never renders — not the text, not an image, not an <c>embed</c>.
/// 2. A media element with neither <c>src</c>, a picked <c>&lt;source&gt;</c> nor a poster
///    "represents nothing" and paints nothing. A bare <c>&lt;video&gt;</c> is transparent, not
///    a black 300x150 letterbox.
/// 3. An element that does have a resource keeps the letterbox (the engine paints no real frame
///    yet) — that is the shape <c>Lite.Tests/MediaTests.Media_VideoRendersBoxAndControls</c> pins.
/// 4. A poster sizes the video box (its width/height content attributes are absent) and is
///    painted.
///
/// The WPT counterparts are <c>html/semantics/embedded-content/the-video-element/video_content_*</c>,
/// <c>the-audio-element/audio_00{1,2}.htm</c>,
/// <c>the-embed-element/embed-represent-nothing-03.html</c> and
/// <c>the-video-element/video_dynamic_poster_*</c>.
/// </summary>
public static class ReplacedMediaContentTests
{
    private static (Lite.Scripting.JsEngine Engine, LayoutNode Root) Load(string body)
    {
        var page = Parser.ParseChildPage("<body>" + body + "</body>", isSrcdoc: true, "http://test/", 640, 480);
        return (page.Engine, page.Root);
    }

    private static SKBitmap Render(LayoutNode root) =>
        Lite.Drawer.DrawToBitmap(400, 400, root, new Lite.Layout.Viewport { ViewportHeight = 400 });

    private static LayoutNode? FindByTag(LayoutNode node, string tag)
    {
        if (node.TagName == tag) return node;
        foreach (var child in node.Children)
            if (FindByTag(child, tag) is { } found) return found;
        return null;
    }

    private static string DataUriPng(int width, int height, SKColor color)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap)) canvas.Clear(color);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return "data:image/png;base64," + Convert.ToBase64String(data.ToArray());
    }

    /// <summary>Any red pixel — the WPT fixtures say "test passes if there is no red".</summary>
    private static bool HasRed(SKBitmap bitmap)
    {
        for (var y = 0; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++)
            {
                var pixel = bitmap.GetPixel(x, y);
                if (pixel.Red > 150 && pixel.Green < 100 && pixel.Blue < 100) return true;
            }
        return false;
    }

    [Test]
    public static void VideoChildren_AreNeverRendered()
    {
        var (_, root) = Load("<video id='v'><p style='color:#ff0000'>FAIL</p></video>");
        using var bitmap = Render(root);

        True(!HasRed(bitmap), "text inside a <video> is fallback content and must not paint");
        // ...and it does not contribute a line box either: the box is the 300x150 default object
        // size, not a box stretched to the paragraph.
        var video = FindByTag(root, "VIDEO")!;
        True(Math.Abs(video.Box.ContentBox.Height - 150f) < 1f,
            $"video box height should be the 150 default, got {video.Box.ContentBox.Height}");
    }

    [Test]
    public static void AudioChildren_AreNeverRendered()
    {
        var red = DataUriPng(40, 20, new SKColor(255, 0, 0));
        var (_, root) = Load($"<audio><img src='{red}'></audio>");
        using var bitmap = Render(root);
        True(!HasRed(bitmap), "an <img> inside an <audio> is fallback content and must not paint");
    }

    [Test]
    public static void EmbeddedContentInsideAVideo_IsNeverRendered()
    {
        // embed-represent-nothing-03: the media ancestor is a replaced element, so the <embed>
        // inside it renders nothing whatever the embed itself would have done.
        var red = DataUriPng(16, 16, new SKColor(255, 0, 0));
        var (_, root) = Load(
            "<style>embed{background-color:red;height:100px;width:100px}</style>" +
            $"<video><embed src='{red}' type='image/png'></video>");
        using var bitmap = Render(root);
        True(!HasRed(bitmap), "an <embed> inside a <video> must not render");
    }

    [Test]
    public static void VideoWithoutResource_PaintsNothing()
    {
        // §4.8.6: no src, no <source>, no poster — the element represents nothing, so it paints
        // nothing. The page background is what shows through.
        var (_, root) = Load("<video id='v'></video><p>after</p>");
        using var bitmap = Render(root);

        var video = FindByTag(root, "VIDEO")!;
        var box = video.Box.ContentBox;
        True(box.Width > 0 && box.Height > 0, "the replaced box still occupies its default size");
        var pixel = bitmap.GetPixel((int)box.MidX, (int)box.Top + 10);
        True(pixel.Red > 200 && pixel.Green > 200 && pixel.Blue > 200,
            $"a resource-less <video> must be transparent, got {pixel}");
    }

    [Test]
    public static void VideoWithSource_KeepsTheLetterbox()
    {
        // The regression guard for MediaTests.Media_VideoRendersBoxAndControls: an element that
        // does have a resource is presented, and with no decoded frame the engine's letterbox
        // stands in for it.
        var (_, root) = Load("<video id='v' width='200' height='120' src='movie.mp4'></video>");
        using var bitmap = Render(root);

        var video = FindByTag(root, "VIDEO")!;
        var box = video.Box.ContentBox;
        var pixel = bitmap.GetPixel((int)box.MidX, (int)box.Top + 10);
        True(pixel.Red < 80 && pixel.Green < 80 && pixel.Blue < 80,
            $"a <video> with a source should keep the dark letterbox, got {pixel}");
    }

    [Test]
    public static void VideoPoster_SizesTheBoxAndIsPainted()
    {
        // §4.8.9: with no width/height content attributes the poster is the video's intrinsic
        // size, so the box is the poster's 60x30 rather than the 300x150 default object size.
        var poster = DataUriPng(60, 30, new SKColor(0, 0, 255));
        var (_, root) = Load($"<video poster='{poster}'></video>");
        using var bitmap = Render(root);

        var video = FindByTag(root, "VIDEO")!;
        var box = video.Box.ContentBox;
        True(Math.Abs(box.Width - 60f) < 1f, $"poster width should size the box, got {box.Width}");
        True(Math.Abs(box.Height - 30f) < 1f, $"poster height should size the box, got {box.Height}");

        var pixel = bitmap.GetPixel((int)box.MidX, (int)box.MidY);
        True(pixel.Blue > 150 && pixel.Red < 100, $"the poster should be painted, got {pixel}");
    }

    [Test]
    public static void VideoPosterAttributesStillWin()
    {
        // The width/height attributes are the intrinsic size when they are given; the poster only
        // decides it in their absence.
        var poster = DataUriPng(60, 30, new SKColor(0, 0, 255));
        var (_, root) = Load($"<video poster='{poster}' width='120' height='90'></video>");
        using var bitmap = Render(root);

        var video = FindByTag(root, "VIDEO")!;
        var box = video.Box.ContentBox;
        True(Math.Abs(box.Width - 120f) < 1f, $"width attribute should win, got {box.Width}");
        True(Math.Abs(box.Height - 90f) < 1f, $"height attribute should win, got {box.Height}");
    }
}
