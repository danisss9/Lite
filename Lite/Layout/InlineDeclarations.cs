using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;
using AngleSharp.Dom;
using Lite.Extensions;
using Lite.Models;
using Lite.Scripting.Dom;

namespace Lite.Layout;

/// <summary>An element's inline declaration block (CSSOM §6.6.1): the declarations of its
/// <c>style</c> attribute, in order, a later one winning. The attribute is the only store:
/// <c>element.style</c> edits this block and writes it back, and the cascade reads it from there.</summary>
internal sealed class InlineDeclarations
{
    internal readonly record struct Declaration(string Property, string Value, bool Important);

    /// <summary>What a block gives each property it sets, the longhands of its shorthands included.
    /// A longhand whose value cannot be told from the shorthand's text has an empty one.</summary>
    internal sealed class DeclaredProperties : Dictionary<string, Declaration>
    {
        internal DeclaredProperties() : base(StringComparer.OrdinalIgnoreCase) { }

        /// <summary>Whether the block sets <paramref name="property"/>, itself or through a
        /// shorthand; a shorthand counts once all of its longhands are set.</summary>
        internal bool Covers(string property, bool importantOnly = false)
        {
            if (TryGetValue(property, out var own)) return own.Important || !importantOnly;
            var longhands = LonghandsOf(property);
            return longhands.Length > 0 &&
                   longhands.All(l => TryGetValue(l, out var set) && (set.Important || !importantOnly));
        }
    }

    // The end marker of a value under test: a value that swallows it does not end where it should.
    private const string EndMarker = "--lite-end";

    private static readonly Dictionary<string, string[]> MoreShorthands = new(StringComparer.OrdinalIgnoreCase)
    {
        ["background"] = [.. Parser.LonghandsOf("background"), "background-size", "background-origin", "background-clip"],
        ["border-radius"] = ["border-top-left-radius", "border-top-right-radius", "border-bottom-right-radius", "border-bottom-left-radius"],
        ["flex"] = ["flex-grow", "flex-shrink", "flex-basis"],
        ["flex-flow"] = ["flex-direction", "flex-wrap"],
        ["gap"] = ["row-gap", "column-gap"],
        ["overflow"] = ["overflow-x", "overflow-y"],
    };

    [ThreadStatic] private static CssParser? _valueParser;

    private readonly List<Declaration> _items = [];

    internal static string[] LonghandsOf(string property) =>
        MoreShorthands.TryGetValue(property, out var longhands) ? longhands : Parser.LonghandsOf(property);

    /// <summary>The longhands a property stands for: its own, or itself.</summary>
    internal static string[] Leaves(string property) =>
        LonghandsOf(property) is { Length: > 0 } longhands ? longhands : [property];

    internal static bool IsCssWideKeyword(string value) =>
        value.Trim().ToLowerInvariant() is "inherit" or "initial" or "unset" or "revert";

    internal static InlineDeclarations Of(LayoutNode node) => Parse(node.DomNode is IElement element
        ? element.GetAttribute("style")
        : node.Attributes.GetValueOrDefault("style"));

    internal static InlineDeclarations Parse(string? text)
    {
        var block = new InlineDeclarations();
        foreach (var (property, value, important) in Parser.EnumerateDeclarations(text ?? ""))
        {
            var index = block._items.FindIndex(d => d.Property == property);
            if (index >= 0)
            {
                // §6.4.2: within the block too, !important beats a later normal declaration.
                if (block._items[index].Important && !important) continue;
                block._items.RemoveAt(index);
            }
            block._items.Add(new(property, value, important));
        }
        return block;
    }

    public override string ToString() =>
        string.Join("; ", _items.Select(d => $"{d.Property}: {d.Value}{(d.Important ? " !important" : "")}"));

    internal DeclaredProperties Declared()
    {
        var declared = new DeclaredProperties();
        void Put(Declaration d)
        {
            if (!declared.TryGetValue(d.Property, out var set) || d.Important || !set.Important) declared[d.Property] = d;
        }
        foreach (var d in _items)
        {
            Put(d);
            var values = LonghandValues(d);
            foreach (var longhand in LonghandsOf(d.Property))
                Put(new(longhand, values.GetValueOrDefault(longhand, ""), d.Important));
        }
        return declared;
    }

    internal string Get(string property)
    {
        var declared = Declared();
        if (declared.TryGetValue(property, out var own)) return own.Value;
        // A css-wide keyword is stored on the longhands; it is the shorthand's value as well.
        var values = LonghandsOf(property)
            .Select(l => declared.TryGetValue(l, out var set) ? set.Value : "").Distinct().ToList();
        return values.Count == 1 && IsCssWideKeyword(values[0]) ? values[0] : "";
    }

    /// <summary>Declares a property (CSSOM "set a CSS declaration"). False when
    /// <paramref name="value"/> is not one value: it ends the declaration, carries a priority of
    /// its own, or is illegal for the property.</summary>
    internal bool Set(string property, string value, bool important)
    {
        var parsed = Parser.EnumerateDeclarations($"{property}: {value}; {EndMarker}: 1").ToList();
        if (parsed.Count < 2 || parsed[^1].Property != EndMarker) return false;
        parsed.RemoveAt(parsed.Count - 1);
        if (parsed.Any(d => d.Important || d.Value != value || d.Property != property && !IsCssWideKeyword(value)))
            return false;

        var leaves = Leaves(property);
        bool Overlaps(Declaration d) => Leaves(d.Property).Any(l => leaves.Contains(l, StringComparer.OrdinalIgnoreCase));
        // An !important shorthand would keep winning over the new normal declaration.
        if (!important && _items.Any(d => d.Important && Overlaps(d))) Carve(leaves);
        // A declaration keeps its place unless one after it sets the same thing.
        var index = _items.FindIndex(d => d.Property == property);
        if (parsed.Count == 1 && index >= 0 && !_items.Skip(index + 1).Any(Overlaps))
        {
            _items[index] = new(property, value, important);
            return true;
        }
        _items.RemoveAll(d => Leaves(d.Property).All(l => leaves.Contains(l, StringComparer.OrdinalIgnoreCase)));
        _items.AddRange(parsed.Select(d => new Declaration(d.Property, d.Value, important)));
        return true;
    }

    /// <summary>Removes a property (CSSOM removeProperty()): a shorthand takes its longhands along,
    /// and a longhand leaves the rest of its shorthand declared. False when nothing declares it.</summary>
    internal bool Remove(string property) => Carve(Leaves(property));

    private bool Carve(string[] leaves)
    {
        var changed = false;
        for (var i = _items.Count - 1; i >= 0; i--)
        {
            var d = _items[i];
            var own = Leaves(d.Property);
            var kept = own.Where(l => !leaves.Contains(l, StringComparer.OrdinalIgnoreCase)).ToList();
            if (kept.Count == own.Length) continue;
            var values = LonghandValues(d);
            _items.RemoveAt(i);
            _items.InsertRange(i, kept.Where(values.ContainsKey).Select(l => new Declaration(l, values[l], d.Important)));
            changed = true;
        }
        return changed;
    }

    /// <summary>The value a shorthand declaration gives each of its longhands.</summary>
    private static Dictionary<string, string> LonghandValues(Declaration d)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var longhands = LonghandsOf(d.Property);
        if (longhands.Length == 0) return values;
        foreach (var (longhand, value) in JsStyle.Expand(d.Property, d.Value)) values[longhand] = value;
        if (values.Count > 0) return values;
        // 'font', 'list-style', 'outline', 'flex': the CSS parser knows their grammar.
        var parsed = (_valueParser ??= new CssParser()).ParseDeclaration($"{d.Property}: {d.Value}");
        foreach (var longhand in longhands)
            if (parsed?.GetPropertyValueSafe(longhand)?.Trim() is { Length: > 0 } value) values[longhand] = value;
        return values;
    }
}
