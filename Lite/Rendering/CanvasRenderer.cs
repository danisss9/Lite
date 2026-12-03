using Lite.Models;
using SkiaSharp;

namespace Lite.Rendering;

/// <summary>Renders the bitmap from a CanvasRenderingContext2D onto the page.</summary>
internal static class CanvasRenderer
{
    internal static void Render(SKCanvas canvas, LayoutNode canvasNode)
    {
        var box = canvasNode.Box;
        // If JS has drawn onto this canvas, its bitmap is stored in canvasNode.Image. A canvas
        // nothing has drawn on is transparent black (HTML §4.12.5: the bitmap is initialized to
        // transparent black), so the element's own background shows through it.
        if (canvasNode.Image != null)
            canvas.DrawBitmap(canvasNode.Image, box.ContentBox);
    }
}
