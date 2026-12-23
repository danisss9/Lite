using Lite.Extensions;
using Lite.Models;

namespace Lite.Layout;

/// <summary>
/// CSS 2.1 §5.12.1 over inline content: "&lt;P::first-line&gt; … &lt;/P::first-line&gt;" wraps what
/// stands on the first formatted line, so an inline box on it inherits from the pseudo-element and
/// the rest of the same box from the block. While a run lays out its first line, each text item is
/// measured with a stand-in for its node (its "look") whose ancestors end in that pseudo-element;
/// once the line is done, what is left goes back to its own node. The painter draws the fragments
/// of the first line with the look. A block whose content is its own text keeps the simpler path of
/// <see cref="TextMeasure.WrapTextWithFirstLine"/>.
/// </summary>
internal static partial class BoxEngine
{
    /// <summary>The ::first-line declarations for the lines of <paramref name="container"/>'s run,
    /// or null when its lines take none, or all take them (an atomic inline on another block's
    /// first line).</summary>
    private static Dictionary<string, string>? FirstLineStylesForRun(LayoutNode? container)
    {
        if (container is null || FirstLineStylesOf(container, out var everyLine) is not { Count: > 0 } styles || everyLine) return null;
        for (var n = container; n is not null && n.TagName != "HTML"; n = n.Parent)
        {
            // An anonymous piece of a broken inline (§9.2.1.1) is a run of its own.
            if (n.GetFloat() != FloatType.None && !ReferenceEquals(container.FirstLineStyles, styles)) return null;
        }
        return styles;
    }

    /// <summary>Gives every text of the run its first-line look and measures it in it.</summary>
    private static void EnterFirstLine(List<InlineItem> items, LayoutNode container, Dictionary<string, string> styles)
    {
        var looks = new Dictionary<LayoutNode, LayoutNode>(ReferenceEqualityComparer.Instance)
        {
            [container] = FirstLineBox(container, styles),
        };
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.Kind is not (InlineItemKind.Text or InlineItemKind.Strut)) continue;
            var look = LookOf(item.Node, looks, container);
            var text = item.Text;
            if (text is not null && styles.ContainsKey("text-transform") && !StyleResolver.DeclaresOwnValue(item.Node, "text-transform"))
                text = StyleExtensions.ApplyTextTransform(text, look.GetTextTransform(), item.Node.GetLanguage());
            items[i] = Remeasured(item with { FirstLine = look, RestText = text == item.Text ? null : item.Text, Text = text });
        }
    }

    /// <summary>The first line is done: the item, or what is left of it, has its node's own style.</summary>
    private static InlineItem LeaveFirstLine(InlineItem item)
    {
        if (item.FirstLine is null) return item;
        var text = item.Text;
        // The transformed text goes back to what it was made from: find where the rest of it stands
        // there (its start was split off, and its last space may have been trimmed).
        if (text is { Length: > 0 } && item.RestText is { } whole)
        {
            var transformed = StyleExtensions.ApplyTextTransform(whole, item.FirstLine.GetTextTransform(), item.Node.GetLanguage());
            var at = transformed.LastIndexOf(text, StringComparison.Ordinal);
            if (at >= 0 && transformed.Length == whole.Length) text = whole.Substring(at, text.Length);
        }
        return Remeasured(item with { FirstLine = null, RestText = null, Text = text });
    }

    private static InlineItem Remeasured(InlineItem item)
    {
        using var font = TextMeasure.CreateFont(item.Look);
        var lineHeight = item.Look.GetLineHeight(item.Look.GetFontSize());
        if (item.Text is not { } text)
            return item with { Height = lineHeight, ContentH = lineHeight, Ascent = TextMeasure.ComputeAscent(font, lineHeight) };
        var (letterSpacing, wordSpacing) = TextMeasure.SpacingOf(item.Look);
        var (width, height, ascent) = TextMeasure.MeasureSingleLine(text, font, lineHeight, letterSpacing, wordSpacing, item.Look);
        return item with { Width = width, Height = height, ContentW = width, ContentH = height, Ascent = ascent };
    }

    /// <summary>The ::first-line box itself: the block's inherited values under its declarations.</summary>
    private static LayoutNode FirstLineBox(LayoutNode container, Dictionary<string, string> styles)
    {
        var box = new LayoutNode(null, "#first-line", "", container.Style) { Parent = container };
        foreach (var (prop, value) in container.StyleOverrides)
            if (PropertyTable.IsInherited(prop)) box.StyleOverrides[prop] = value;
        box.StyleOverrides["font-size"] = Px(container.GetFontSize());
        if (!container.IsNormalLineHeight() && StyleResolver.EffectiveValue(container, "line-height") is { } lineHeight &&
            !float.TryParse(lineHeight, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _))
            box.StyleOverrides["line-height"] = Px(container.GetLineHeight(container.GetFontSize()));
        // The block's own line is drawn by the block, which stays an ancestor.
        box.StyleOverrides["text-decoration"] = box.StyleOverrides["text-decoration-line"] = "none";
        foreach (var (prop, value) in styles)
            if (prop != "content") box.StyleOverrides[prop] = value;
        if (styles.ContainsKey("text-decoration") && !styles.ContainsKey("text-decoration-line")) box.StyleOverrides.Remove("text-decoration-line");
        box.FirstLineKnown = true;
        return box;
    }

    private static LayoutNode LookOf(LayoutNode node, Dictionary<LayoutNode, LayoutNode> looks, LayoutNode container)
    {
        if (looks.TryGetValue(node, out var known)) return known;
        var parent = node.Parent is { } up ? LookOf(up, looks, container) : looks[container];
        var look = new LayoutNode(null, node.TagName, "", node.Style) { Parent = parent, DomNode = node.DomNode, DynamicRules = node.DynamicRules, FirstLineKnown = true };
        CopyDict(node.StyleOverrides, look.StyleOverrides);
        CopyDict(node.MediaOverrides, look.MediaOverrides);
        CopyDict(node.AnimationOverrides, look.AnimationOverrides);
        foreach (var prop in looks[container].StyleOverrides.Keys)
        {
            if (!PropertyTable.IsInherited(prop) || prop == "font-size" || StyleResolver.DeclaresOwnValue(node, prop)) continue;
            if (parent.StyleOverrides.TryGetValue(prop, out var inherited)) look.StyleOverrides[prop] = inherited;
        }
        // The cascade settled the weight outside the style maps ('bolder' of a <strong>).
        if (!looks[container].StyleOverrides.ContainsKey("font-weight") || StyleResolver.DeclaresOwnValue(node, "font-weight"))
            look.ComputedFontWeight = node.ComputedFontWeight;
        var size = parent.GetFontSize();
        if (StyleResolver.DeclaresOwnValue(node, "font-size"))
        {
            // An absolute size is the node's own; a relative one is a share of its parent's.
            var own = (node.StyleOverrides.GetValueOrDefault("font-size")
                ?? (node.DomNode is AngleSharp.Dom.IElement element ? Parser.ComputeExplicitStyleFor(element)?.GetPropertyValueSafe("font-size") : null) ?? "").Trim();
            var basis = node.Parent?.GetFontSize() ?? 0f;
            size = basis > 0f && (own.EndsWith('%') || own.EndsWith("em") && !own.EndsWith("rem") || own.EndsWith("ex") || own is "larger" or "smaller")
                ? node.GetFontSize() / basis * size : node.GetFontSize();
        }
        look.StyleOverrides["font-size"] = Px(size);
        looks[node] = look;
        return look;
    }

    private static string Px(float value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "px";
}
