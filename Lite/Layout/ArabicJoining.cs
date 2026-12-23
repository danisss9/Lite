using Lite.Extensions;
using Lite.Models;
using SkiaSharp;

namespace Lite.Layout;

/// <summary>
/// The letters of an Arabic word join: each takes the shape for its place in the word. The painter
/// draws one glyph per character, so the shape is chosen here, as the letter's presentation form
/// (Unicode's Arabic Presentation Forms), wherever the letter's face has it. The text keeps its
/// length: the second letter of a lam-alef pair becomes an invisible joiner.
/// </summary>
internal static class ArabicJoining
{
    private const char Tatweel = '\u0640', Joiner = '\u200D';

    /// <summary>First presentation form and number of forms, in the order isolated, final, initial, medial:
    /// two forms for a letter that joins only the one before it, four for one that joins both.</summary>
    private static readonly Dictionary<char, (char First, int Count)> Forms = new()
    {
        ['\u0621'] = ('\uFE80', 1), ['\u0622'] = ('\uFE81', 2), ['\u0623'] = ('\uFE83', 2), ['\u0624'] = ('\uFE85', 2),
        ['\u0625'] = ('\uFE87', 2), ['\u0626'] = ('\uFE89', 4), ['\u0627'] = ('\uFE8D', 2), ['\u0628'] = ('\uFE8F', 4),
        ['\u0629'] = ('\uFE93', 2), ['\u062A'] = ('\uFE95', 4), ['\u062B'] = ('\uFE99', 4), ['\u062C'] = ('\uFE9D', 4),
        ['\u062D'] = ('\uFEA1', 4), ['\u062E'] = ('\uFEA5', 4), ['\u062F'] = ('\uFEA9', 2), ['\u0630'] = ('\uFEAB', 2),
        ['\u0631'] = ('\uFEAD', 2), ['\u0632'] = ('\uFEAF', 2), ['\u0633'] = ('\uFEB1', 4), ['\u0634'] = ('\uFEB5', 4),
        ['\u0635'] = ('\uFEB9', 4), ['\u0636'] = ('\uFEBD', 4), ['\u0637'] = ('\uFEC1', 4), ['\u0638'] = ('\uFEC5', 4),
        ['\u0639'] = ('\uFEC9', 4), ['\u063A'] = ('\uFECD', 4), ['\u0641'] = ('\uFED1', 4), ['\u0642'] = ('\uFED5', 4),
        ['\u0643'] = ('\uFED9', 4), ['\u0644'] = ('\uFEDD', 4), ['\u0645'] = ('\uFEE1', 4), ['\u0646'] = ('\uFEE5', 4),
        ['\u0647'] = ('\uFEE9', 4), ['\u0648'] = ('\uFEED', 2), ['\u0649'] = ('\uFEEF', 2), ['\u064A'] = ('\uFEF1', 4),
        ['\u067E'] = ('\uFB56', 4), ['\u0686'] = ('\uFB7A', 4), ['\u0698'] = ('\uFB8A', 2), ['\u06A9'] = ('\uFB8E', 4),
        ['\u06AF'] = ('\uFB92', 4), ['\u06CC'] = ('\uFBFC', 4),
    };

    private static bool IsMark(char c) => char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark;
    private static bool JoinsNext(char? c) => c is Tatweel or Joiner || c is { } l && Forms.TryGetValue(l, out var f) && f.Count == 4;
    private static bool JoinsPrevious(char? c) => c is Tatweel or Joiner || c is { } l && Forms.TryGetValue(l, out var f) && f.Count > 1;

    /// <summary><paramref name="text"/>, the logical text of <paramref name="node"/>, in its joined shapes.
    /// A word goes on across the edges of inline boxes.</summary>
    public static string Join(string text, LayoutNode node)
    {
        var any = false;
        foreach (var c in text) any |= c >= '\u0621' && c <= '\u06CC';
        if (!any) return text;
        using var font = TextMeasure.CreateFont(node);
        return Join(text, Neighbour(node, -1), Neighbour(node, 1), (letter, form) =>
            TextMeasure.MixedRuns(letter.ToString(), font, node) is [var run, ..] && run.Face.GetGlyph(form) != 0);
    }

    internal static string Join(string text, char? before, char? after, Func<char, char, bool> hasForm)
    {
        var result = text.ToCharArray();
        for (var i = 0; i < text.Length; i++)
        {
            if (!Forms.TryGetValue(text[i], out var forms) || result[i] != text[i]) continue;
            var p = i - 1;
            while (p >= 0 && IsMark(text[p])) p--;
            var n = i + 1;
            while (n < text.Length && IsMark(text[n])) n++;
            var joinsBefore = forms.Count > 1 && JoinsNext(p >= 0 ? text[p] : before);
            if (text[i] == '\u0644' && n == i + 1 && n < text.Length &&
                text[n] switch { '\u0622' => '\uFEF5', '\u0623' => '\uFEF7', '\u0625' => '\uFEF9', '\u0627' => '\uFEFB', _ => '\0' } is var pair and not '\0')
            {
                var ligature = (char)(pair + (joinsBefore ? 1 : 0));
                if (hasForm(text[i], ligature))
                {
                    result[i] = ligature;
                    result[n] = Joiner;
                    continue;
                }
            }
            var joinsAfter = forms.Count == 4 && JoinsPrevious(n < text.Length ? text[n] : after);
            var form = (char)(forms.First + (joinsBefore ? 1 : 0) + (joinsAfter ? 2 : 0));
            if (hasForm(text[i], form)) result[i] = form;
        }
        return new string(result);
    }

    /// <summary>The character next to the node's text in its line of inline content.</summary>
    private static char? Neighbour(LayoutNode node, int step)
    {
        for (var n = node; n.Parent is { } parent; n = parent)
        {
            if (n.GetDisplay() != DisplayType.Inline) return null;
            for (var i = parent.Children.IndexOf(n) + step; i >= 0 && i < parent.Children.Count; i += step)
                if (EdgeCharacter(parent.Children[i], step) is { } c) return c;
        }
        return null;
    }

    private static char? EdgeCharacter(LayoutNode node, int step)
    {
        if (node.GetDisplay() == DisplayType.None) return null;
        if (node.GetDisplay() != DisplayType.Inline || node.TagName is "BR" or "IMG") return ' ';
        if (node.Children.Count == 0)
        {
            var text = node.DisplayText ?? "";
            for (var i = step > 0 ? 0 : text.Length - 1; i >= 0 && i < text.Length; i += step)
                if (!IsMark(text[i])) return text[i];
            return null;
        }
        for (var i = step > 0 ? 0 : node.Children.Count - 1; i >= 0 && i < node.Children.Count; i += step)
            if (EdgeCharacter(node.Children[i], step) is { } c) return c;
        return null;
    }
}
