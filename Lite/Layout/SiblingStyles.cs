using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;
using AngleSharp.Dom;
using Lite.Models;
using Lite.Scripting.Dom;

namespace Lite.Layout;

/// <summary>
/// §5.7, §5.11.1: rules such as <c>li:first-child</c> and <c>h1 + p</c> read an element's place among
/// its siblings, so a script that adds, removes or moves one element changes the style of others.
/// This remembers the child lists the styles were computed from. Before a layout, it compares them
/// with the document and restyles the elements for which such a rule started or stopped matching,
/// so a script's many insertions cost one pass. A document without such rules has none of this.
/// </summary>
internal sealed class SiblingStyles
{
    /// <summary>A rule that reads the order of siblings. <see cref="Source"/> is null for a
    /// pseudo-element rule, whose declarations the generated boxes hold.</summary>
    internal sealed record Rule(Parser.CssRule? Source, Compound[] Compounds)
    {
        /// <summary>Whether a part reads the order in a way that is not modelled here.</summary>
        internal bool Unreadable { get; } = Compounds.Any(c => c.Unreadable);
    }

    /// <param name="Combinator">How it relates to the compound before it.</param>
    /// <param name="Test">What it asks apart from the place; null when that is nothing.</param>
    internal sealed record Compound(char Combinator, ISelector? Test, List<Place> Places, bool Unreadable);

    /// <summary>:nth-child(An+B) and its relatives; Only is :only-child or :only-of-type.</summary>
    internal readonly record struct Place(bool Negated, bool Only, int Step, int Offset, bool FromEnd, bool OfType);

    /// <summary>The element children of one parent.</summary>
    private sealed class Siblings(IElement[] elements)
    {
        private int _last;
        internal IElement[] Elements { get; } = elements;

        internal static Siblings Of(INode parent) => new(parent.ChildNodes.OfType<IElement>().ToArray());

        /// <summary>The elements are asked for in order, so the next one is the likely answer.</summary>
        internal int IndexOf(IElement element)
        {
            if (_last < Elements.Length && ReferenceEquals(Elements[_last], element)) return _last;
            if (_last + 1 < Elements.Length && ReferenceEquals(Elements[_last + 1], element)) return ++_last;
            var index = Array.IndexOf(Elements, element);
            if (index >= 0) _last = index;
            return index;
        }

        internal bool Holds(INode parent)
        {
            var count = 0;
            for (var node = 0; node < parent.ChildNodes.Length; node++)
                if (parent.ChildNodes[node] is IElement element &&
                    (count == Elements.Length || !ReferenceEquals(Elements[count++], element))) return false;
            return count == Elements.Length;
        }
    }

    private readonly DocumentState _owner;
    private readonly Rule[] _rules;
    private Rule[] _pseudoRules = [];
    private int _pseudoRulesRead;
    /// <summary>The children of each element that has some, as they were at the last pass.</summary>
    private Dictionary<IElement, Siblings> _styled = [];
    /// <summary>The elements whose attributes a script has changed since then.</summary>
    private readonly HashSet<IElement> _changed = [];

    private SiblingStyles(DocumentState owner, Rule[] rules, SiblingStyles? previous)
    {
        (_owner, _rules) = (owner, rules);
        ReadPseudoRules();
        if (previous is null) Remember();
        else (_styled, _changed) = (previous._styled, previous._changed);
    }

    /// <summary>For the document's current rules; null when none reads the order of siblings. The styles
    /// already computed stay the ones <paramref name="previous"/> describes.</summary>
    internal static SiblingStyles? For(DocumentState owner, SiblingStyles? previous = null)
    {
        if (owner.Document?.DocumentElement is null) return null;
        var rules = owner.StyleRules.Where(rule => ReadsOrder(rule.Selector))
            .Select(rule => Compile(rule.Selector, rule)).OfType<Rule>().ToArray();
        return rules.Length > 0 || owner.ParserContext?.PseudoElementRules.Any(rule => ReadsOrder(rule.Selector)) == true
            ? new SiblingStyles(owner, rules, previous) : null;
    }

    /// <summary>Pseudo-element rules are only ever added, when a sheet arrives.</summary>
    private void ReadPseudoRules()
    {
        if (_owner.ParserContext?.PseudoElementRules is not { } rules || rules.Count == _pseudoRulesRead) return;
        _pseudoRulesRead = rules.Count;
        _pseudoRules = rules.Where(rule => ReadsOrder(rule.Selector)).SelectMany(rule => SelectorEngine.SplitOnCommas(rule.Selector))
            .Select(selector => Compile(selector, null)).OfType<Rule>().ToArray();
    }

    // ---- Selectors ----

    private static readonly string[] OrderNames = [":first-child", ":last-child", ":only-child", ":nth-", ":first-of-type", ":last-of-type", ":only-of-type"];

    private static bool ReadsOrder(string selector) => selector.IndexOfAny(['+', '~']) >= 0 || NamesOrder(selector);

    private static bool NamesOrder(string text) => OrderNames.Any(name => text.Contains(name, StringComparison.OrdinalIgnoreCase));

    private static Rule? Compile(string selector, Parser.CssRule? source)
    {
        var parts = SelectorEngine.ParseCombinatorSequence(selector);
        var compounds = parts.Select(part => Compile(part.Combinator, part.Selector)).ToArray();
        return compounds.Any(c => c.Combinator is '+' or '~' || c.Places.Count > 0 || c.Unreadable) ? new Rule(source, compounds) : null;
    }

    private static Compound Compile(char combinator, string text)
    {
        var rest = new System.Text.StringBuilder();
        var places = new List<Place>();
        var unreadable = false;
        for (var i = 0; i < text.Length;)
        {
            var start = i;
            if (text[i] == '\\') i = Math.Min(i + 2, text.Length);
            else if (text[i] == '[') i = text.IndexOf(']', i) is var close and >= 0 ? close + 1 : text.Length;
            else if (text[i] == ':')
            {
                for (i++; i < text.Length && (text[i] is ':' or '-' or '_' || char.IsLetterOrDigit(text[i])); i++)
                    if (text[i] == ':' && i > start + 1) break;
                if (i < text.Length && text[i] == '(')
                    for (var depth = 0; i < text.Length;)
                    {
                        if (text[i] == '(') depth++;
                        else if (text[i] == ')') depth--;
                        i++;
                        if (depth == 0) break;
                    }
                var pseudo = text[start..i].ToLowerInvariant();
                if (PlaceOf(pseudo) is { } place) { places.Add(place); continue; }
                if (pseudo.StartsWith(":not(", StringComparison.Ordinal) && PlaceOf(pseudo[5..^1].Trim()) is { } not)
                {
                    places.Add(not with { Negated = true });
                    continue;
                }
                if (pseudo.Contains('(') && ReadsOrder(pseudo)) { unreadable = true; continue; }
                // The state of the pointer, the focus and the links is not the order's concern.
                if (pseudo.StartsWith("::", StringComparison.Ordinal) || StatePseudo.IsMatch(pseudo)) continue;
            }
            else i++;
            rest.Append(text, start, i - start);
        }
        ISelector? test = null;
        if (rest.Length > 0 && rest.ToString() != "*")
        {
            test = new CssSelectorParser().ParseSelector(rest.ToString());
            unreadable |= test is null;
        }
        return new Compound(combinator, test, places, unreadable);
    }

    private static readonly System.Text.RegularExpressions.Regex StatePseudo =
        new(":(hover|focus|active|link|visited|lang|before|after|first-line|first-letter)\\b", System.Text.RegularExpressions.RegexOptions.Compiled);

    private static Place? PlaceOf(string pseudo)
    {
        switch (pseudo)
        {
            case ":first-child": return new(false, false, 0, 1, false, false);
            case ":last-child": return new(false, false, 0, 1, true, false);
            case ":only-child": return new(false, true, 0, 0, false, false);
            case ":first-of-type": return new(false, false, 0, 1, false, true);
            case ":last-of-type": return new(false, false, 0, 1, true, true);
            case ":only-of-type": return new(false, true, 0, 0, false, true);
        }
        foreach (var (name, fromEnd, ofType) in new[]
        {
            (":nth-child(", false, false), (":nth-last-child(", true, false), (":nth-of-type(", false, true), (":nth-last-of-type(", true, true),
        })
            if (pseudo.StartsWith(name, StringComparison.Ordinal) && SelectorEngine.ParseNth(pseudo[name.Length..^1]) is var (step, offset))
                return new(false, false, step, offset, fromEnd, ofType);
        return null;
    }

    // ---- Matching ----

    /// <summary>Which child lists a selector is matched against: the current ones, or those the styles
    /// were computed from.</summary>
    private sealed class Order(Func<INode, Siblings?> childrenOf, HashSet<IElement>? changed)
    {
        /// <summary>Whether an answer 'no' may be wrong: the place or the attributes an element had
        /// are not known.</summary>
        internal bool Unsure;

        internal bool Matches(Compound[] compounds, IElement element, int at)
        {
            var compound = compounds[at];
            if (compound.Test is { } test && !test.Match(element, null))
            {
                if (changed?.Contains(element) == true) Unsure = true;
                return false;
            }
            if (compound.Places.Count > 0 && !HasPlaces(compound.Places, element)) return false;
            if (at == 0) return true;
            switch (compound.Combinator)
            {
                case '>':
                    return element.ParentElement is { } parent && Matches(compounds, parent, at - 1);
                case ' ':
                    for (var up = element.ParentElement; up is not null; up = up.ParentElement)
                        if (Matches(compounds, up, at - 1)) return true;
                    return false;
                default:
                    if (Find(element, out var siblings) is not (>= 0 and var index)) return false;
                    if (compound.Combinator == '+') return index > 0 && Matches(compounds, siblings!.Elements[index - 1], at - 1);
                    while (--index >= 0)
                        if (Matches(compounds, siblings!.Elements[index], at - 1)) return true;
                    return false;
            }
        }

        private int Find(IElement element, out Siblings? siblings)
        {
            siblings = element.ParentElement is { } parent ? childrenOf(parent) : new Siblings([element]);
            var index = siblings?.IndexOf(element) ?? -1;
            if (index < 0) Unsure = true;
            return index;
        }

        private bool HasPlaces(List<Place> places, IElement element)
        {
            var index = Find(element, out var siblings);
            if (index < 0) return false;
            var elements = siblings!.Elements;
            foreach (var place in places)
            {
                int before = index, after = elements.Length - 1 - index;
                if (place.OfType)
                {
                    before = after = 0;
                    for (var i = 0; i < elements.Length; i++)
                        if (i != index && elements[i].LocalName == element.LocalName && elements[i].NamespaceUri == element.NamespaceUri)
                            if (i < index) before++; else after++;
                }
                var has = place.Only ? before + after == 0 : SelectorEngine.IsNth(place.Step, place.Offset, (place.FromEnd ? after : before) + 1);
                if (has == place.Negated) return false;
            }
            return true;
        }

        internal bool Matches(Rule rule, IElement element)
        {
            Unsure = false;
            return Matches(rule.Compounds, element, rule.Compounds.Length - 1);
        }
    }

    // ---- Keeping up ----

    /// <summary>The sibling rules that matched an element when it was styled on its own.</summary>
    internal sealed record Matched(object Rules, Rule[] Matching);

    /// <summary>Notes what an element's style was computed from when it is styled between two passes:
    /// the lists of the last pass do not tell.</summary>
    internal void RecordStyle(LayoutNode node) => node.SiblingRules = MatchedNow(node, _rules) ?? node.SiblingRules;

    /// <summary><see cref="RecordStyle"/> for its ::before, ::after and ::first-letter rules.</summary>
    internal void RecordPseudoStyle(LayoutNode node)
    {
        ReadPseudoRules();
        node.SiblingPseudoRules = MatchedNow(node, _pseudoRules) ?? node.SiblingPseudoRules;
    }

    private static Matched? MatchedNow(LayoutNode node, Rule[] rules, Order? now = null)
    {
        if (node.DomNode is not IElement element || rules.Length == 0) return null;
        now ??= Current();
        return new Matched(rules, rules.Where(rule => now.Matches(rule, element)).ToArray());
    }

    /// <summary>Notes the same for a subtree that was projected with its styles.</summary>
    internal void RecordTree(LayoutNode root)
    {
        ReadPseudoRules();
        var now = Current();
        var pending = new Stack<LayoutNode>();
        pending.Push(root);
        while (pending.TryPop(out var node))
        {
            node.SiblingRules = MatchedNow(node, _rules, now);
            node.SiblingPseudoRules = MatchedNow(node, _pseudoRules, now);
            foreach (var child in node.Children) pending.Push(child);
        }
    }

    /// <summary>The document as it is; the lists are read once, so for a single task.</summary>
    private static Order Current()
    {
        var lists = new Dictionary<INode, Siblings>();
        return new Order(parent => lists.TryGetValue(parent, out var list) ? list : lists[parent] = Siblings.Of(parent), null);
    }

    internal void AttributeChanged(INode? element)
    {
        if (element is IElement changed) _changed.Add(changed);
    }

    private void Remember()
    {
        _styled = [];
        foreach (var element in _owner.Document!.DocumentElement.DescendantsAndSelf<IElement>())
            if (element.FirstElementChild is not null) _styled[element] = Siblings.Of(element);
    }

    /// <summary>Brings the styles up to date with the order of the elements. Runs before each layout
    /// and before a script reads a computed style.</summary>
    internal static void Refresh(LayoutNode root)
    {
        if (root.DocumentState is { SiblingStyles: { } styles, Document.DocumentElement: { } html, Engine: not { LiveParserMode: true } })
            styles.Refresh(html);
    }

    private void Refresh(IElement html)
    {
        var parents = 0;
        var fresh = new Dictionary<INode, Siblings>();
        var pending = new Stack<IElement>();
        pending.Push(html);
        while (pending.TryPop(out var parent))
        {
            var had = _styled.TryGetValue(parent, out var known);
            if (had ? !known!.Holds(parent) : parent.FirstElementChild is not null) known = fresh[parent] = Siblings.Of(parent);
            if (known is null) continue;
            if (known.Elements.Length > 0) parents++;
            for (var i = known.Elements.Length - 1; i >= 0; i--) pending.Push(known.Elements[i]);
        }
        if (fresh.Count == 0)
        {
            _changed.Clear();
            return;
        }

        ReadPseudoRules();
        Siblings? Styled(INode parent) => parent is IElement element ? _styled.GetValueOrDefault(element) : null;
        var then = new Order(Styled, _changed);
        var now = new Order(parent => fresh.GetValueOrDefault(parent) ?? Styled(parent), null);
        var restyled = new List<LayoutNode>();
        // In document order: an element's style builds on its parent's.
        var visits = new Stack<(IElement Element, bool Affected)>();
        visits.Push((html, false));
        while (visits.TryPop(out var visit))
        {
            var (element, affected) = visit;
            if (affected && Restyle(element, then, now) is { } node) restyled.Add(node);
            affected |= fresh.ContainsKey(element);
            var children = (fresh.GetValueOrDefault(element) ?? Styled(element))?.Elements ?? [];
            for (var i = children.Length - 1; i >= 0; i--) visits.Push((children[i], affected));
        }

        foreach (var (parent, siblings) in fresh)
            if (siblings.Elements.Length > 0) _styled[(IElement)parent] = siblings;
            else _styled.Remove((IElement)parent);
        // The parents that left the document.
        if (_styled.Count != parents) Remember();
        _changed.Clear();
        if (restyled.Count > 0) Parser.RefreshGeneratedContentAfterMutation(_owner, restyled);
    }

    /// <summary>Restyles an element if a rule matches it now and did not, or the other way round.
    /// Returns its box if something changed.</summary>
    private LayoutNode? Restyle(IElement element, Order then, Order now)
    {
        // An element without a box, or one that is styled when it gets its place, reads the document then.
        if (_owner.FindBound(element) is not { NeedsStyleResolution: false } node || !ReferenceEquals(node.DomNode, element)) return null;
        var lost = new List<string>();
        var changed = false;
        foreach (var rule in _rules)
        {
            if (!Changed(rule, node.SiblingRules, _rules, out var matches)) continue;
            changed = true;
            if (!matches) lost.AddRange(rule.Source!.Properties.Keys);
        }
        if (changed)
        {
            StyleResolver.ApplyAndPropagate(node, lost.Distinct().ToList());
            Parser.RefreshComputedFont(node);
        }
        return changed | _pseudoRules.Any(rule => Changed(rule, node.SiblingPseudoRules, _pseudoRules, out _)) ? node : null;

        bool Changed(Rule rule, Matched? styledWith, Rule[] rules, out bool matches)
        {
            matches = now.Matches(rule, element);
            if (styledWith is not null && ReferenceEquals(styledWith.Rules, rules))
                return Array.IndexOf(styledWith.Matching, rule) >= 0 != matches || rule.Unreadable && matches;
            var matched = then.Matches(rule, element);
            return matched != matches || !matched && then.Unsure || rule.Unreadable && matches;
        }
    }
}
