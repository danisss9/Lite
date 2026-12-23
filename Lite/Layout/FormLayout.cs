using Lite.Extensions;
using Lite.Models;

namespace Lite.Layout;

internal static class FormLayout
{
    public const float TextInputWidth  = 150f;
    public const float TextInputHeight = 20f;
    public const float CheckboxSize    = 13f;
    public const float RadioSize       = 13f;
    public const float ButtonPaddingX  = 8f;
    public const float ButtonPaddingY  = 4f;
    public const float ElementGap      = 4f;
    public const float TextareaWidth   = 300f;
    public const float TextareaHeight  = 80f;
    public const float SelectWidth     = 150f;
    public const float SelectHeight    = 22f;
    public const float RangeWidth      = 150f;
    public const float RangeHeight     = 20f;
    public const float ProgressWidth   = 160f;
    public const float ProgressHeight  = 16f;
    public const float MeterWidth      = 80f;
    public const float MeterHeight     = 16f;

    /// <summary>Intrinsic content width for a native form control with auto CSS width.
    /// Table and shrink-to-fit sizing need the same value that inline layout paints.</summary>
    internal static float? IntrinsicWidth(LayoutNode node)
    {
        if (node.TagName == "INPUT")
        {
            var type = node.Attributes.GetValueOrDefault("type", "text").ToLowerInvariant();
            if (type == "hidden") return 0f;
            if (type == "checkbox") return CheckboxSize;
            if (type == "radio") return RadioSize;
            if (type == "range") return RangeWidth;
            if (type is "submit" or "reset" or "button" or "image")
            {
                return ButtonWidth(node);
            }
            if (int.TryParse(node.Attributes.GetValueOrDefault("size"), out var columns) && columns > 0)
            {
                using var font = TextMeasure.CreateFont(node);
                return Math.Clamp(columns, 1, 1000) * font.MeasureText("0") + 4f;
            }
            return TextInputWidth;
        }
        if (node.TagName == "BUTTON") return ButtonWidth(node);
        return node.TagName switch
        {
            "SELECT" => SelectWidth,
            "TEXTAREA" => TextareaSize(node).Width,
            "PROGRESS" => ProgressWidth,
            "METER" => MeterWidth,
            _ => null
        };
    }

    /// <summary>The content size of a native control whose CSS size is 'auto', whatever its
    /// 'display' (§10.3.4 sends a block-level replaced box to §10.3.2); null for other elements.</summary>
    internal static (float Width, float Height)? IntrinsicSize(LayoutNode node)
    {
        if (node.TagName == "TEXTAREA") return TextareaSize(node);
        if (IntrinsicWidth(node) is not { } width) return null;
        var height = node.TagName switch
        {
            "SELECT" => SelectHeight,
            "PROGRESS" => ProgressHeight,
            "METER" => MeterHeight,
            "INPUT" => node.Attributes.GetValueOrDefault("type", "text").ToLowerInvariant() switch
            {
                "hidden" => 0f,
                "checkbox" => CheckboxSize,
                "radio" => RadioSize,
                "range" => RangeHeight,
                _ => TextInputHeight,
            },
            _ => ButtonHeight(node), // BUTTON, as on a line
        };
        return (width, height);
    }

    /// <summary>A text area's content size when CSS says 'auto' (HTML §15.5.16): 'cols' average
    /// characters plus the scrollbar, and 'rows' lines. Lite's own size stands for an attribute
    /// that is missing or not a positive number.</summary>
    internal static (float Width, float Height) TextareaSize(LayoutNode node)
    {
        int? Count(string attribute) =>
            int.TryParse(node.Attributes.GetValueOrDefault(attribute), out var n) && n > 0 ? Math.Min(n, 10000) : null;
        var (width, height) = (TextareaWidth, TextareaHeight);
        if (Count("cols") is { } columns)
        {
            using var font = TextMeasure.CreateFont(node);
            width = columns * font.MeasureText("0") + ElementScrollState.BarWidth;
        }
        if (Count("rows") is { } rows) height = rows * node.GetLineHeight(node.GetFontSize());
        return (width, height);
    }

    /// <summary>The text a button shows (HTML §4.10.5.1.18-22): a BUTTON's content; an INPUT's
    /// 'value', empty included, else the default label of its type ('button' has none).</summary>
    internal static string ButtonLabel(LayoutNode node)
    {
        if (node.TagName == "BUTTON")
            return node.RenderedText() is { Length: > 0 } own ? own : string.Concat(node.Children.Select(TextOf));
        return node.Attributes.TryGetValue("value", out var value) ? value
            : node.Attributes.GetValueOrDefault("type", "").ToLowerInvariant() switch { "submit" => "Submit", "reset" => "Reset", _ => "" };

        static string TextOf(LayoutNode child) => child.GetDisplay() == DisplayType.None ? ""
            : child.DisplayText + string.Concat(child.Children.Select(TextOf));
    }

    private static float ButtonWidth(LayoutNode node)
    {
        using var font = TextMeasure.CreateFont(node);
        return font.MeasureText(ButtonLabel(node))
            + (StatesPadding(node, "left") ? 0f : ButtonPaddingX) + (StatesPadding(node, "right") ? 0f : ButtonPaddingX);
    }

    private static float ButtonHeight(LayoutNode node)
    {
        var line = node.GetLineHeight(node.GetFontSize());
        return StatesPadding(node, "top") || StatesPadding(node, "bottom") ? line : Math.Max(13f + ButtonPaddingY * 2, line + 3f);
    }

    /// <summary>Whether the page sets this padding itself; the control's own then gives way.</summary>
    private static bool StatesPadding(LayoutNode node, string side) =>
        !string.IsNullOrWhiteSpace(node.TryResolveStyle("padding-" + side, out var own) ? own
            : node.Style.GetPropertyValueSafe("padding-" + side));

    internal static bool IsButton(LayoutNode node) => node.TagName == "BUTTON" ||
        node.TagName == "INPUT" && node.Attributes.GetValueOrDefault("type", "").ToLowerInvariant() is "submit" or "reset" or "button";

    /// <summary>Where a button's label sits: the baseline of one line centred in its content box.
    /// The button shares it with the text beside it (table-height-algorithm-026).</summary>
    internal static float ButtonBaseline(LayoutNode node, float height)
    {
        using var font = TextMeasure.CreateFont(node);
        var line = node.GetLineHeight(node.GetFontSize());
        return (height - line) / 2f + TextMeasure.ComputeAscent(font, line);
    }
}
