using SkiaSharp;

namespace Lite.Models;

/// <summary>The CSS 2.1 §18.1 cursor keywords, plus <see cref="Auto"/> (resolved by context
/// when the pointer position is known: a text cursor over text, otherwise the default arrow)
/// and <see cref="Custom"/> (a loaded url() cursor image, see <see cref="HitRegion.CursorImage"/>).</summary>
public enum CursorType
{
    Default, Pointer, Text, Auto, Custom, Crosshair, Move,
    EResize, NeResize, NwResize, NResize, SeResize, SwResize, SResize, WResize,
    Wait, Help, Progress,
}

public enum InputAction { None, TextInput, Checkbox, Button, Radio, NumberUp, NumberDown, Range, SelectDropdown, FileOpen, MediaToggle }

public record HitRegion(SKRect Bounds, CursorType Cursor, string? Href = null, Guid NodeKey = default, InputAction InputAction = InputAction.None)
{
    /// <summary>The frame page whose document holds <see cref="NodeKey"/>; null for the top page.</summary>
    internal Page? OwnerPage { get; init; }

    /// <summary>Where the owner page's document origin lies in the top page's content coordinates.</summary>
    internal float OwnerOffsetX { get; init; }
    internal float OwnerOffsetY { get; init; }

    /// <summary>The region of a box painted (dx, dy) away from its layout position.</summary>
    internal HitRegion Moved(float dx, float dy) => this with
    {
        Bounds = new SKRect(Bounds.Left + dx, Bounds.Top + dy, Bounds.Right + dx, Bounds.Bottom + dy),
        OwnerOffsetX = OwnerPage is null ? 0f : OwnerOffsetX + dx,
        OwnerOffsetY = OwnerPage is null ? 0f : OwnerOffsetY + dy,
    };

    /// <summary>The absolute URL of the url() cursor image a <see cref="CursorType.Custom"/>
    /// region shows.</summary>
    public string? CursorImage { get; init; }

    /// <summary>A text fragment painted under 'cursor: auto'. It only tells the cursor lookup
    /// that the pointer is over text; clicks, hover and focus skip it.</summary>
    public bool CursorOnly { get; init; }

    /// <summary>The cursor shown at a point: the topmost region containing it decides, an
    /// 'auto' box resolves to the text cursor where a text fragment lies on top and to the
    /// default arrow elsewhere (CSS 2.1 §18.1 'auto').</summary>
    /// <param name="claims">An optional filter the window applies before a region may answer:
    /// it refuses regions that only cover a margin (CSS 2.1 §8.1), so the cursor over a gap
    /// between two boxes is the cursor of what is painted behind them.</param>
    public static (CursorType Type, string? Image) CursorAt(IReadOnlyList<HitRegion> regions, float x, float y,
        Func<HitRegion, bool>? claims = null)
    {
        for (var i = regions.Count - 1; i >= 0; i--)
        {
            var region = regions[i];
            if (!region.Bounds.Contains(x, y)) continue;
            if (claims is not null && !claims(region)) continue;
            return region.Cursor switch
            {
                CursorType.Auto => (CursorType.Default, null),
                CursorType.Custom => (CursorType.Custom, region.CursorImage),
                var type => (type, null),
            };
        }
        return (CursorType.Default, null);
    }
}
