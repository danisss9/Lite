using AngleSharp.Css.Dom;
using AngleSharp.Dom;
using Lite.Extensions;
using Lite.Models;
using Lite.Scripting.Dom;

namespace Lite.Layout;

/// <summary>
/// Applies the author stylesheet cascade to <see cref="LayoutNode"/>s that were created
/// programmatically (document.createElement) and therefore never went through the
/// AngleSharp-backed cascade in <see cref="Parser"/>.
///
/// The cascade is specificity- and !important-correct (CSS 2.1 §6.4): declarations are
/// ordered by importance, then specificity, then source order. Inline styles already on the
/// node (e.g. element.style.x set before insertion) win over normal author rules but lose to
/// !important author rules. Inherited properties fall back to the parent's resolved value.
/// </summary>
internal static class StyleResolver
{
    private static readonly string[] InheritedProperties = PropertyTable.InheritedProperties.ToArray();

    /// <summary>
    /// Resolves styles for every node in <paramref name="root"/>'s subtree that still
    /// needs resolution, then clears the flag. Call this when a programmatically-created
    /// subtree is inserted into the live document.
    /// </summary>
    internal static void ApplyTree(LayoutNode root)
    {
        // A detached subtree has nothing to inherit from: resolving it now would stamp the
        // initial values and clear the flag, so the resolution after the real insertion
        // skipped it (appendChild into a not-yet-inserted span re-projects that span — its
        // later insertBefore left the cell without its inherited color). Defer until connected.
        var top = root;
        while (top.Parent is { } up) top = up;
        if (top.TagName is not ("HTML" or "#document")) return;
        using var rest = Interaction.PseudoClassState.Rest();
        var stack = new Stack<(LayoutNode Node, bool Moved)>();
        stack.Push((root, false));
        while (stack.Count > 0)
        {
            var (node, moved) = stack.Pop();
            moved |= node.Moved;
            node.ClearMoved();
            if (node.Parent?.OwningDocument is { } document) node.DocumentState = document;
            if (node.NeedsStyleResolution)
            {
                Apply(node, null, created: true);
                node.NeedsStyleResolution = false;
            }
            else if (moved) RestyleMoved(node);
            else if (node.TagName == "#text") InheritIntoText(node);
            foreach (var child in node.Children)
                stack.Push((child, moved));
        }
    }

    /// <summary>Styles a node of a moved subtree again, after its ancestors: what it had from the old
    /// place's rules and parent goes, its own attributes' values stay.</summary>
    private static void RestyleMoved(LayoutNode node)
    {
        foreach (var prop in node.InheritedChannelProps) node.StyleOverrides.Remove(prop);
        node.InheritedChannelProps.Clear();
        if (node.TagName == "#text")
        {
            foreach (var prop in InheritedProperties) node.StyleOverrides.Remove(prop);
            InheritIntoText(node);
        }
        else if (!node.TagName.StartsWith('#'))
        {
            Apply(node);
            Parser.RefreshComputedFont(node);
        }
    }

    /// <summary>Re-runs AngleSharp's computed cascade for a connected element. The node's
    /// declaration was computed once — at parse, or at createElement while detached and
    /// classless — and the getters that read it directly (border widths, shorthand-expanded
    /// longhands) kept that stale answer after a class change or an insertion: script-built
    /// boxes drew no border or background (floats-wrap-bfc-with-margin-001 passed only because
    /// its reference was equally unstyled), and a restyled body kept its old background
    /// (background-root-101). Anonymous children sharing the old declaration follow it.</summary>
    private static void RefreshComputedStyle(LayoutNode node)
    {
        if (node.DomNode is not AngleSharp.Dom.IElement element) return;
        var documentElement = element.Owner?.DocumentElement;
        if (documentElement is null || !(ReferenceEquals(documentElement, element) || documentElement.Contains(element))) return;
        AngleSharp.Css.Dom.ICssStyleDeclaration fresh;
        try { fresh = Parser.ComputeCurrentStyleFor(element); }
        catch (InvalidOperationException) { return; }
        var old = node.Style;
        node.Style = fresh;
        foreach (var child in node.Children)
            if (ReferenceEquals(child.Style, old)) child.Style = fresh;
    }

    /// <summary>A parsed #text node shares its element's computed style object, but the
    /// override channel lives on the LayoutNode: a rule that reached the element only through
    /// that channel (a :lang/:link/dynamic rule, a presentational hint, the em/ex inherit
    /// stamp) was invisible to its text — an XML-served `:lang(fr) { color: green }` colored
    /// the element green and painted its text black (lang-selector-004). Text inherits the
    /// element's COMPUTED value (§6.2.1), so copy the inherited properties of the override
    /// channel onto the text node.</summary>
    internal static void InheritOverrideChannel(LayoutNode element, LayoutNode text)
    {
        foreach (var prop in InheritedProperties)
            if (element.StyleOverrides.TryGetValue(prop, out var value))
                text.StyleOverrides[prop] = ComputedForInheritance(element, prop, value);
    }

    /// <summary>§6.2.1: a child inherits the parent's COMPUTED value. For the inherited
    /// properties whose computed value is an absolute length, a relative length or percentage
    /// computes on the DECLARING element ('line-height: 1em' at 10px is 10px for every
    /// descendant, whatever their own font size, line-height-125). Copying the raw '1em' down
    /// the override channel re-resolved it against each descendant's font: a 50px child got
    /// 50px lines. Unitless numbers and keywords inherit as they are.</summary>
    internal static string ComputedForInheritance(LayoutNode node, string prop, string value)
    {
        var v = value.Trim();
        if (v.Length == 0 || !(v.EndsWith("em", StringComparison.OrdinalIgnoreCase) ||
                               v.EndsWith("ex", StringComparison.OrdinalIgnoreCase) || v.EndsWith('%')))
            return value;
        float? px = prop switch
        {
            "line-height" => node.GetLineHeight(node.GetFontSize()),
            "font-size" => node.GetFontSize(),
            "letter-spacing" or "word-spacing" =>
                CssUnits.TryParse(v, node.GetFontSize(), node.GetFontSize(), 0f, 0f, out var len) ? len : null,
            _ => null,
        };
        return px is { } p ? p.ToString(System.Globalization.CultureInfo.InvariantCulture) + "px" : value;
    }

    /// <summary>§6.2.1 for a child ELEMENT: its computed style is built by AngleSharp from the
    /// parent's computed style, so a value the parent carries only in the override channel
    /// (:lang/:link/dynamic rules, hints) never reaches it — lang-pseudoclass-002's `em` inside
    /// a `p:lang(es) { color: white }` stayed black. Carry the parent's effective value across
    /// unless the child's own cascade declares the property (§6.4.1). Runs after the parent's
    /// presentational hints, so a `&lt;font color&gt;` under a `:lang` rule keeps its attribute.</summary>
    /// <summary>§6.2.1 top-down inheritance of inherited properties from <paramref name="parent"/>'s
    /// override channel into <paramref name="child"/> during parse traversal, BEFORE the child
    /// constructs its ::before/::after generated boxes (which read computed 'quotes' and other
    /// inherited values before the parent's post-order <see cref="InheritOverrideChannelIntoSubtree"/>
    /// runs; content-159's <c>div:lang(en) { quotes: … }</c>).</summary>
    internal static void InheritFromParentOverrides(LayoutNode? parent, LayoutNode child, IElement element)
    {
        if (parent is null || parent.StyleOverrides.Count == 0) return;
        ICssStyleDeclaration? own = null;
        var computed = false;
        foreach (var prop in InheritedProperties)
        {
            if (child.StyleOverrides.ContainsKey(prop)) continue;
            if (!parent.StyleOverrides.TryGetValue(prop, out var effective)) continue;
            if (!computed)
            {
                computed = true;
                own = Parser.ComputeExplicitStyleFor(element);
            }
            var declared = own?.GetPropertyValueSafe(prop)?.Trim();
            if (!string.IsNullOrEmpty(declared) && !declared.Equals("inherit", StringComparison.OrdinalIgnoreCase))
                continue;
            child.StyleOverrides[prop] = ComputedForInheritance(parent, prop, effective);
            child.InheritedChannelProps.Add(prop);
        }
    }

    internal static void InheritOverrideChannelIntoSubtree(LayoutNode node)
    {
        if (node.StyleOverrides.Count == 0) return;
        var inherited = InheritedProperties.Where(prop => node.StyleOverrides.ContainsKey(prop)).ToArray();
        var nonInherited = node.StyleOverrides.Keys
            .Where(prop => !PropertyTable.IsInherited(prop) && !prop.StartsWith("__", StringComparison.Ordinal))
            .ToArray();
        if (inherited.Length == 0 && nonInherited.Length == 0) return;
        foreach (var child in node.Children)
        {
            var stamped = false;
            ICssStyleDeclaration? own = null;
            var computed = false;
            ICssStyleDeclaration? OwnStyle()
            {
                if (!computed)
                {
                    computed = true;
                    if (child.DomNode is IElement element) own = Parser.ComputeExplicitStyleFor(element);
                }
                return own;
            }
            foreach (var prop in inherited)
            {
                if (child.StyleOverrides.ContainsKey(prop))
                {
                    // Refresh only values the child received by inheritance and no own writer
                    // has since overwritten: the child's own cascade declaration, presentational
                    // hint or script inline style always wins over the parent's updated value
                    // (§6.2.1; rulings-batch-13.md §2 — the li kept the pre-hint UA 'disc' stamp
                    // instead of inheriting the ul's hinted 'circle').
                    if (!child.InheritedChannelProps.Contains(prop)) continue;
                    if (child.CascadeAppliedProps.Contains(prop)) continue;
                    if (child.HintAppliedProps.Contains(prop)) continue;
                    if (child.JsInlineStyleProps.Contains(prop)) continue;
                }
                if (!node.StyleOverrides.TryGetValue(prop, out var effective)) continue;
                var declared = OwnStyle()?.GetPropertyValueSafe(prop)?.Trim();
                if (!string.IsNullOrEmpty(declared) && !declared.Equals("inherit", StringComparison.OrdinalIgnoreCase))
                    continue;
                child.StyleOverrides[prop] = ComputedForInheritance(node, prop, effective);
                child.InheritedChannelProps.Add(prop);
                stamped = true;
            }
            // §6.2.1: a non-inherited property in the parent's override channel (such as a
            // 'valign' presentational hint on tbody/tr) must also reach children whose own
            // cascade explicitly declares 'inherit' (the UA 'tr, td, th { vertical-align: inherit }'
            // rows, CSS 2.1 Appendix D / HTML §15.3.8).
            if (nonInherited.Length > 0 && child.DomNode is IElement)
            {
                foreach (var prop in nonInherited)
                {
                    if (child.StyleOverrides.ContainsKey(prop)) continue;
                    if (!node.StyleOverrides.TryGetValue(prop, out var effective)) continue;
                    var declared = OwnStyle()?.GetPropertyValueSafe(prop)?.Trim();
                    if (!string.Equals(declared, "inherit", StringComparison.OrdinalIgnoreCase))
                        continue;
                    child.StyleOverrides[prop] = ComputedForInheritance(node, prop, effective);
                    stamped = true;
                }
            }
            if (stamped) InheritOverrideChannelIntoSubtree(child);
        }
    }

    /// <summary>§6.2.1 after a SCRIPT changes an inherited property on <paramref name="node"/>
    /// (<c>element.style.letterSpacing = '7em'</c>): every descendant that does not specify the
    /// property itself takes the element's new computed value. The value lands in the node's
    /// override channel only; its descendants read their own AngleSharp declarations, which
    /// inherited the parse-time value, so `#alter`'s 7em never reached the text of its inner
    /// span (letter-spacing-102). Walks down until a descendant declares the property (its own
    /// value, and what it hands on, are unchanged). A stamped value is marked cascade-applied,
    /// so a later re-resolution retracts it like any other inherited stamp.
    /// A NON-inherited property reaches only the children that declare 'inherit' for it (and
    /// on down while each says 'inherit'): `#red { top: inherit }` kept the 'top' its parent had
    /// at the first layout after `parent.style.top = '50px'` (dynamic-top-change-005).</summary>
    internal static void PropagateScriptedInherited(LayoutNode node, IReadOnlyCollection<string> props)
    {
        if (props.Count == 0) return;
        foreach (var child in node.Children.ToList())
            PropagateInheritedInto(node, child, props);
    }

    /// <summary>Restyles an element after its <c>style</c> attribute changed from
    /// <paramref name="oldText"/>, by <c>element.style</c> or as an attribute. A new or changed
    /// declaration goes to the override channel, where the getters look first. That is all a plain
    /// write needs. A removed declaration uncovers whatever is next in the cascade (a rule, a
    /// presentational hint, the parent's value), and an !important rule beats a new one (§6.4.2), so
    /// those run the cascade again with the attribute as it is now.</summary>
    internal static void InlineStyleChanged(LayoutNode node, string? oldText)
    {
        if (node.TagName.StartsWith('#')) return;
        var before = InlineDeclarations.Parse(oldText).Declared();
        var now = InlineDeclarations.Of(node).Declared();
        var removed = before.Keys.Union(node.JsInlineStyleProps, StringComparer.OrdinalIgnoreCase)
            .Where(prop => !now.ContainsKey(prop)).ToList();
        var changed = now.Values.Where(d => !before.TryGetValue(d.Property, out var old) || old != d).ToList();
        if (removed.Count == 0 && changed.Count == 0) return;
        // The attribute takes part in the cascade of the :hover, :active and :focus rules.
        Interaction.PseudoClassState.Invalidate();
        using var rest = Interaction.PseudoClassState.Rest();

        // The computed style of an HTML or SVG element includes the attribute. It keeps every layer
        // of a 'background', which the override channel cannot.
        var computed = node.DomNode is AngleSharp.Html.Dom.IHtmlElement or AngleSharp.Svg.Dom.ISvgElement;
        var backgroundFromStyle = computed && changed.Any(d => d.Property == "background" &&
            !d.Value.Contains("var(", StringComparison.OrdinalIgnoreCase)) &&
            ((IElement)node.DomNode!).GetStyle()?.GetPropertyValueSafe("background-image") is { Length: > 0 };
        var recascade = removed.Count > 0 || backgroundFromStyle ||
            changed.Any(d => d.Important || d.Value.Length == 0 || InlineDeclarations.IsCssWideKeyword(d.Value) ||
                             before.TryGetValue(d.Property, out var old) && old.Important) ||
            ImportantRuleSets(node, changed);
        var names = removed.Concat(changed.Select(d => d.Property)).ToList();
        var inherited = recascade ? InheritedProperties.Select(prop => EffectiveValue(node, prop)).ToArray() : [];

        foreach (var prop in names)
        {
            node.StyleOverrides.Remove(prop);
            node.JsInlineStyleProps.Remove(prop);
            node.CascadeAppliedProps.Remove(prop);
            node.HintAppliedProps.Remove(prop);
            node.InheritedChannelProps.Remove(prop);
        }
        foreach (var (prop, value, _) in changed)
        {
            if (value.Length == 0 ||
                backgroundFromStyle && prop.StartsWith("background", StringComparison.Ordinal)) continue;
            node.StyleOverrides[prop] = value;
            node.JsInlineStyleProps.Add(prop);
        }

        if (recascade)
        {
            // Resolved when it is inserted (ApplyTree).
            if (!IsRendered(node)) node.NeedsStyleResolution = true;
            else
            {
                if (removed.Count > 0) Parser.RestorePresentationalHints(node, removed);
                Apply(node, computed ? null : removed, sameRules: true);
                if (names.Any(prop => prop.StartsWith("font", StringComparison.Ordinal) || prop == "line-height"))
                    Parser.RefreshComputedFont(node);
                names.RemoveAll(PropertyTable.IsInherited);
                names.AddRange(InheritedProperties.Where((prop, i) => EffectiveValue(node, prop) != inherited[i]));
            }
        }
        // §6.2.1: descendants that do not specify an inherited property take the new value.
        PropagateScriptedInherited(node, names);
    }

    private static bool IsRendered(LayoutNode node)
    {
        while (node.Parent is { } up) node = up;
        return node.TagName is "HTML" or "#document";
    }

    /// <summary>Whether an !important rule that matches the element sets one of the properties.</summary>
    private static bool ImportantRuleSets(LayoutNode node, List<InlineDeclarations.Declaration> declarations)
    {
        HashSet<string>? leaves = null;
        foreach (var rule in node.OwningDocument?.ImportantStyleRules ?? Parser.CssRules)
        {
            leaves ??= new(declarations.SelectMany(d => InlineDeclarations.Leaves(d.Property)), StringComparer.OrdinalIgnoreCase);
            if (!rule.ImportantProps.Any(prop => InlineDeclarations.Leaves(prop).Any(leaves.Contains))) continue;
            try { if (SelectorEngine.Matches(node, rule.Selector)) return true; }
            catch { /* a selector the engine cannot read matches nothing */ }
        }
        return false;
    }

    /// <summary>Re-cascades an element after a script changed an attribute, and hands each inherited
    /// value that came out different down to the descendants that specify none themselves (§6.2.1):
    /// a row given 'visibility: collapse' by its new class kept painting its cells
    /// (visibility-collapse-001).</summary>
    internal static void ApplyAndPropagate(LayoutNode node, List<string>? alsoRetract)
    {
        using var rest = Interaction.PseudoClassState.Rest();
        var before = InheritedProperties.Select(prop => EffectiveValue(node, prop)).ToArray();
        Apply(node, alsoRetract);
        PropagateScriptedInherited(node,
            InheritedProperties.Where((prop, i) => EffectiveValue(node, prop) != before[i]).ToList());
    }

    private static void PropagateInheritedInto(LayoutNode parent, LayoutNode child, IReadOnlyCollection<string> props)
    {
        // One cascade pass answers for every property.
        var own = new Lazy<ICssStyleDeclaration?>(() =>
            child.DomNode is IElement element ? Parser.ComputeExplicitStyleFor(element) : null);
        var carried = props.Where(prop => PropagateInheritedValue(parent, child, prop, own)).ToList();
        if (carried.Count == 0) return;
        foreach (var grandchild in child.Children.ToList())
            PropagateInheritedInto(child, grandchild, carried);
    }

    /// <summary>Hands one property down to a child. False when the child does not take it, so its
    /// own descendants do not either.</summary>
    private static bool PropagateInheritedValue(LayoutNode parent, LayoutNode child, string prop,
        Lazy<ICssStyleDeclaration?> explicitStyle)
    {
        if (PropertyTable.IsInherited(prop) ? DeclaresOwnValue(child, prop, explicitStyle) : !DeclaresInherit(child, prop, explicitStyle))
            return false;
        var inherited = parent.StyleOverrides.TryGetValue(prop, out var own) && !string.IsNullOrWhiteSpace(own)
            ? ComputedForInheritance(parent, prop, own)
            : EffectiveValue(parent, prop);
        // A css-wide keyword the script wrote has not been resolved on the parent: leave the
        // subtree as it is rather than copy the raw keyword down.
        if (inherited is not null && InlineDeclarations.IsCssWideKeyword(inherited)) return false;
        var retracted = false;
        if (inherited is null)
        {
            if (retracted = child.CascadeAppliedProps.Remove(prop)) child.StyleOverrides.Remove(prop);
            // The child's computed style may still hold what the parent had when it was parsed.
            if (EffectiveValue(child, prop) is not null) inherited = PropertyTable.InitialValue(prop);
            if (string.IsNullOrEmpty(inherited)) return retracted;
        }
        child.StyleOverrides[prop] = inherited;
        if (!child.TagName.StartsWith('#')) child.CascadeAppliedProps.Add(prop);
        return true;
    }

    /// <summary>Whether an element's own cascade gives <paramref name="prop"/> the value
    /// 'inherit' (§6.2.1): its style attribute, a stylesheet declaration, or an engine rule.</summary>
    private static bool DeclaresInherit(LayoutNode node, string prop, Lazy<ICssStyleDeclaration?> explicitStyle)
    {
        if (node.TagName.StartsWith('#') || node.JsInlineStyleProps.Contains(prop)) return false;
        static bool IsInherit(string? value) => string.Equals(value?.Trim(), "inherit", StringComparison.OrdinalIgnoreCase);
        if (node.Attributes.GetValueOrDefault("style") is { Length: > 0 } inline &&
            Parser.ParseDeclarations(inline).Item1.TryGetValue(prop, out var inlineValue))
            return IsInherit(inlineValue);
        if (explicitStyle.Value?.GetPropertyValueSafe(prop) is { Length: > 0 } declared) return IsInherit(declared);
        return false;
    }

    /// <summary>Whether <paramref name="node"/> specifies <paramref name="prop"/> itself
    /// (§6.4.1) rather than inheriting it: its own script-set inline style, a presentational
    /// hint, its style attribute, a stylesheet declaration AngleSharp's cascade sees, or an
    /// engine-side rule (:lang/:link/dynamic) that wrote through the override channel. A
    /// declared 'inherit' inherits. Text and anonymous boxes never declare anything; a
    /// generated box declares what its pseudo-element rule stored on it.</summary>
    internal static bool DeclaresOwnValue(LayoutNode node, string prop, Lazy<ICssStyleDeclaration?>? explicitStyle = null)
    {
        if (node.TagName == "#text" || node.TagName.StartsWith("#anon", StringComparison.Ordinal)) return false;
        if (node.TagName.StartsWith('#'))
            return node.StyleOverrides.ContainsKey(prop) && !node.CascadeAppliedProps.Contains(prop);
        if (node.JsInlineStyleProps.Contains(prop) || node.HintAppliedProps.Contains(prop)) return true;
        static bool Specified(string? value) =>
            !string.IsNullOrWhiteSpace(value) && !value.Trim().Equals("inherit", StringComparison.OrdinalIgnoreCase);
        if (node.Attributes.GetValueOrDefault("style") is { Length: > 0 } inline &&
            Parser.ParseDeclarations(inline).Item1.TryGetValue(prop, out var inlineValue) && Specified(inlineValue))
            return true;
        if (node.DomNode is IElement element &&
            (explicitStyle is null ? Parser.ComputeExplicitStyleFor(element) : explicitStyle.Value) is { } specified &&
            Specified(specified.GetPropertyValueSafe(prop)))
            return true;
        if (node.StyleOverrides.ContainsKey(prop) && node.CascadeAppliedProps.Contains(prop))
            foreach (var rule in node.OwningDocument?.StyleRules ?? Parser.CssRules)
            {
                if (!rule.Properties.TryGetValue(prop, out var ruleValue) || !Specified(ruleValue)) continue;
                bool matches;
                try { matches = SelectorEngine.Matches(node, rule.Selector); }
                catch { continue; }
                if (matches) return true;
            }
        return false;
    }

    /// <summary>A parsed #text node shares its element's style object; a script-created one
    /// (createTextNode) carries the render root's, so it painted in the root's color — the
    /// inserted "bc" of table-anonymous-objects-009 came out black inside a red cell. Stamp
    /// the parent's inherited values onto it; non-inherited properties stay out, since a
    /// text run must never pick up its parent's float/clear/display.</summary>
    private static void InheritIntoText(LayoutNode text)
    {
        if (text.Parent is not { } parent) return;
        InheritOverrideChannel(parent, text);
        if (ReferenceEquals(text.Style, parent.Style)) return;
        foreach (var prop in InheritedProperties)
            if (EffectiveValue(parent, prop) is { } inherited) text.StyleOverrides[prop] = inherited;
    }

    /// <summary>Re-cascades every element in <paramref name="root"/>'s subtree after a
    /// stylesheet's text is edited at runtime (CSS 2.1 §6.4, first-letter-dynamic-002).</summary>
    internal static void RecascadeSubtree(LayoutNode root)
    {
        using var rest = Interaction.PseudoClassState.Rest();
        var stack = new Stack<LayoutNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (!node.TagName.StartsWith('#')) Apply(node, null, created: false);
            else if (node.TagName == "#text") InheritIntoText(node);
            for (var i = node.Children.Count - 1; i >= 0; i--)
                stack.Push(node.Children[i]);
        }
    }

    /// <summary>Applies matching author rules + inheritance to a single node. Idempotent:
    /// values stamped by a previous resolution are retracted first, so this can re-run
    /// after a class/id change without stale rule values masquerading as inline styles.</summary>
    internal static void Apply(LayoutNode node) => Apply(node, null);

    /// <summary>Applies matching rules to <paramref name="node"/>; properties in
    /// <paramref name="alsoRetract"/> are treated as previously applied even when this node
    /// never went through the override channel, so a rule that stopped matching (a class/id
    /// change) stamps its initial/inherited fallback instead of leaving the parse-time
    /// AngleSharp value exposed.</summary>
    /// <param name="created">True for a script-created node resolved on insertion: its
    /// parse-time declaration was computed while detached, so inherited properties are taken
    /// from the parent's effective values. A parsed node's own declaration already carries
    /// its specified and inherited values (inline style attribute included), so only the
    /// override channel is inherited — stamping the parent's values there would override
    /// what the node declares itself (Acid2's nested font sizes).</param>
    /// <param name="sameRules">True when nothing a selector reads has changed, so the element keeps
    /// its dynamic rules.</param>
    internal static void Apply(LayoutNode node, List<string>? alsoRetract, bool created = false, bool sameRules = false)
    {
        if (node.TagName.StartsWith('#')) return; // text / fragment / document nodes
        // The cascade stores resting values; the dynamic rules are merged in when a style is read.
        using var rest = Interaction.PseudoClassState.Rest();
        if (!sameRules) Parser.RefreshDynamicRules(node);
        node.OwningDocument?.SiblingStyles?.RecordStyle(node);
        RefreshComputedStyle(node);

        var previouslyApplied = new List<string>(node.CascadeAppliedProps);
        if (alsoRetract is not null)
            foreach (var prop in alsoRetract)
                if (!previouslyApplied.Contains(prop))
                    previouslyApplied.Add(prop);
        foreach (var prop in node.CascadeAppliedProps)
            node.StyleOverrides.Remove(prop);
        node.CascadeAppliedProps.Clear();

        // Gather matching rules, then determine each declaration's cascade tier: CSS 2.1 §6.4.1
        // orders (ascending) UA-normal < user-normal < author-normal < author-important <
        // user-important, and only within one tier do specificity and source order decide.
        var matches = new List<Parser.CssRule>();
        foreach (var rule in node.OwningDocument?.StyleRules ?? Parser.CssRules)
        {
            bool ok;
            try { ok = SelectorEngine.Matches(node, rule.Selector); }
            catch { continue; }
            if (ok) matches.Add(rule);
        }

        // Build the winning declaration per property across all five tiers (later tier wins;
        // within a tier the later rule in (specificity, order) wins).
        var winners = new Dictionary<string, (int Tier, int Specificity, int Order, string Value)>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in matches)
            foreach (var (prop, val) in rule.Properties)
            {
                var important = rule.ImportantProps.Contains(prop);
                var tier = rule.Origin switch
                {
                    Parser.RuleOrigin.Ua => 0,
                    Parser.RuleOrigin.User => important ? 4 : 1,
                    _ => important ? 3 : 2,
                };
                if (winners.TryGetValue(prop, out var current) &&
                    (current.Tier > tier || current.Tier == tier &&
                        (current.Specificity > rule.Specificity ||
                         current.Specificity == rule.Specificity && current.Order > rule.Order)))
                    continue;
                winners[prop] = (tier, rule.Specificity, rule.Order, val);
            }

        // A shorthand sets its longhands at its own place in the cascade, so it beats a weaker rule's
        // longhand: '.ahem { font: … }' over the user-agent sheet's 'pre { font-family: … }'
        // (floats-137). The longhand then reads the fresh computed style.
        foreach (var (prop, win) in winners.ToList())
            if (winners.Any(w => prop.StartsWith(w.Key + "-", StringComparison.OrdinalIgnoreCase) &&
                    (w.Value.Tier, w.Value.Specificity, w.Value.Order).CompareTo((win.Tier, win.Specificity, win.Order)) > 0))
                winners.Remove(prop);

        // Tiers 0-2 (UA/user/author normal) lose to an inline style (whether in StyleOverrides
        // or in the element's style="" attribute, whose shorthands cover their longhands); the
        // important tiers (3-4) override even normal inline styles (§6.4.3), and only a user
        // !important declaration (4) beats an !important inline one.
        var inline = InlineDeclarations.Of(node).Declared();
        foreach (var (prop, win) in winners)
        {
            if (win.Tier < 3 && (node.StyleOverrides.ContainsKey(prop) || inline.Covers(prop)) ||
                win.Tier == 3 && inline.Covers(prop, importantOnly: true)) continue;
            // The inline longhands an !important shorthand beats.
            if (win.Tier >= 3)
                foreach (var longhand in InlineDeclarations.LonghandsOf(prop))
                    if (inline.ContainsKey(longhand) && !(win.Tier == 3 && inline.Covers(longhand, importantOnly: true)))
                        node.StyleOverrides.Remove(longhand);
            node.StyleOverrides[prop] = win.Value;
            node.CascadeAppliedProps.Add(prop);
            // The 'background' getters read the longhands (background-position-201 edits the rule's
            // position, and its 'no-repeat' has to stay). A stronger longhand is still a winner here.
            if (prop != "background" || Parser.SplitBackgroundShorthand(win.Value) is not { } longhands) continue;
            foreach (var (longhand, value) in longhands)
            {
                if (value is null || winners.ContainsKey(longhand) || node.StyleOverrides.ContainsKey(longhand) ||
                    inline.Covers(longhand, importantOnly: win.Tier == 3) && win.Tier < 4) continue;
                node.StyleOverrides[longhand] = value;
                node.CascadeAppliedProps.Add(longhand);
            }
        }

        // Resolve the cascade-wide keywords initial / inherit / unset against PropertyTable.
        foreach (var prop in node.StyleOverrides.Keys.ToList())
            ResolveCssWideKeyword(node, prop);

        // Inheritance: for inherited properties still unset, take the parent's resolved value.
        if (node.Parent is { } parent)
        {
            foreach (var prop in InheritedProperties)
            {
                if (node.StyleOverrides.ContainsKey(prop)) continue;
                // The computed style has what the attribute declares.
                if (inline.TryGetValue(prop, out var own) && !InlineDeclarations.IsCssWideKeyword(own.Value)) continue;
                if ((created ? EffectiveValue(parent, prop) : OverrideValue(parent, prop)) is { } inherited)
                {
                    node.StyleOverrides[prop] = inherited;
                    node.CascadeAppliedProps.Add(prop);
                }
            }
        }

        // A rule that STOPPED matching (a class/id change, a sheet edit) leaves property with
        // no winner at all. Without a stamped fallback the read path falls through to the
        // AngleSharp computed declaration — frozen at parse time — and the dropped value keeps
        // applying forever (table-anonymous-objects-053's cell stayed display:table-cell
        // after its id went away). Stamp the initial value, or the parent's for inherited
        // properties, so the override channel carries the real cascade result.
        foreach (var prop in previouslyApplied)
        {
            if (winners.ContainsKey(prop) || node.StyleOverrides.ContainsKey(prop) || inline.Covers(prop)) continue;
            // A winning SHORTHAND covers its longhands ('background: green' declares
            // background-color): stamping their initial value here would defeat the fresh
            // declaration the longhand now falls through to (background-root-101/-102).
            if (winners.Keys.Any(w => prop.StartsWith(w + "-", StringComparison.OrdinalIgnoreCase))) continue;
            var fallback = PropertyTable.IsInherited(prop)
                ? (InheritedOrNull(node, prop) ?? PropertyTable.InitialValue(prop))
                : PropertyTable.InitialValue(prop);
            if (!string.IsNullOrEmpty(fallback))
            {
                node.StyleOverrides[prop] = fallback;
                node.CascadeAppliedProps.Add(prop);
            }
        }
    }

    /// <summary>Resolves an <c>initial</c> / <c>inherit</c> / <c>unset</c> value in
    /// <see cref="LayoutNode.StyleOverrides"/> to a concrete value (CSS 2.1 / Cascade §7.3).</summary>
    internal static void ResolveCssWideKeyword(LayoutNode node, string prop)
    {
        if (!node.StyleOverrides.TryGetValue(prop, out var raw)) return;
        var keyword = raw.Trim().ToLowerInvariant();
        if (keyword is not ("initial" or "inherit" or "unset")) return;

        string? resolved = keyword switch
        {
            "inherit" => InheritedOrNull(node, prop) ?? PropertyTable.InitialValue(prop),
            "initial" => PropertyTable.InitialValue(prop),
            "unset" => PropertyTable.IsInherited(prop)
                ? (InheritedOrNull(node, prop) ?? PropertyTable.InitialValue(prop))
                : PropertyTable.InitialValue(prop),
            _ => null,
        };

        if (resolved is not null) node.StyleOverrides[prop] = resolved;
        else node.StyleOverrides.Remove(prop); // unknown property → drop the unusable keyword
    }

    /// <summary>Resolves every css-wide keyword still raw in the override channel, parents
    /// before children so <c>inherit</c> reads its parent's resolved value. The parse-time
    /// cascade stores rule declarations per element in document order, which can cascade a
    /// child's keyword before its parent's value lands — resolving on the spot stamped the
    /// INITIAL value over the inherited one (empty-cells-003's cell under
    /// <c>tr { empty-cells: hide }</c> stayed painted). Idempotent: once resolved, a value is
    /// no longer a keyword, so re-walks do nothing.</summary>
    internal static void ResolvePendingCssWideKeywords(LayoutNode root)
    {
        var stack = new Stack<LayoutNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            foreach (var prop in node.StyleOverrides.Keys.ToList())
                ResolveCssWideKeyword(node, prop);
            // A keyword arriving through the DECLARED channel never reaches the override-channel
            // resolution above: margins and padding are not in the parser's extracted property
            // list, so a stylesheet 'margin: inherit' stays a raw 'inherit' in the computed
            // declaration, which the length getters read as 0. Stamp it into the override
            // channel — the same channel the box getters prefer — so the §6.2.1 resolution
            // applies uniformly (margin-em-inherit-001: #child { margin: inherit } takes the
            // parent's computed 56px, not 0). Non-keyword declared values are left where they
            // are: the getters already resolve them against this element.
            foreach (var side in new[] { "top", "right", "bottom", "left" })
            {
                StampDeclaredKeyword(node, $"margin-{side}");
                StampDeclaredKeyword(node, $"padding-{side}");
            }
            foreach (var child in node.Children)
                stack.Push(child);
        }
    }

    private static string? OverrideValue(LayoutNode node, string prop) =>
        node.TryResolveStyle(prop, out var value) && !string.IsNullOrEmpty(value) ? value : null;

    private static string? InheritedOrNull(LayoutNode node, string prop) =>
        node.Parent is { } p ? EffectiveValue(p, prop) : null;

    /// <summary>Lifts a css-wide keyword found on the DECLARED channel into the override
    /// channel and resolves it there (see <see cref="ResolvePendingCssWideKeywords"/>).</summary>
    private static void StampDeclaredKeyword(LayoutNode node, string prop)
    {
        if (node.StyleOverrides.ContainsKey(prop)) return;
        var declared = node.Style.GetPropertyValueSafe(prop);
        if (string.IsNullOrEmpty(declared)) return;
        if (declared.Trim().ToLowerInvariant() is not ("inherit" or "initial" or "unset")) return;
        node.StyleOverrides[prop] = declared;
        ResolveCssWideKeyword(node, prop);
    }

    /// <summary>A node's value for <paramref name="prop"/> as the getters read it: the
    /// override channel first, then the parse-time computed declaration. A parent styled by
    /// the parser (<c>style="color: red"</c>) carries its value only in the declaration, so
    /// reading overrides alone left every script-inserted child without its inherited
    /// color (table-anonymous-objects-009's inserted "bc" cell painted black, not red).
    /// Inheritance passes COMPUTED values (§6.2): font-size goes over as the parent's resolved
    /// pixels, and a declared value with a font-relative or percentage unit is not copied
    /// verbatim (a child re-resolving "2em" would double it) — the getters already resolve
    /// those against the declaring element.</summary>
    internal static string? EffectiveValue(LayoutNode node, string prop)
    {
        if (prop == "font-size")
            return node.GetFontSize().ToString(System.Globalization.CultureInfo.InvariantCulture) + "px";
        string? raw;
        if (node.TryResolveRestingStyle(prop, out var value) && !string.IsNullOrEmpty(value)) raw = value;
        else
        {
            raw = node.Style.GetPropertyValueSafe(prop);
            if (string.IsNullOrEmpty(raw)) return null;
        }
        // §6.2.1: inheritance passes the COMPUTED value. An 'em'/'ex' length computes against
        // the declaring element's font-size, so it resolves here before it is copied — a child
        // re-resolving the raw "2em" at its own font-size doubles it (margin-em-inherit-001:
        // #child { margin: inherit } takes the parent's 56px, not 2em at the child's 40px).
        // Percentages stay relative: §8.3 keeps them in the computed value and the child's
        // containing block governs them.
        // The 'ex' unit reads the DECLARING element's own first available font (§4.3.2: the
        // x-height of the font) — unscoped, the conversion fell back to 0.5em and an inherited
        // 'word-spacing: 12ex' in Ahem (x-height 0.8em) shrank from 153.6px to 96px
        // (word-spacing-101).
        var trimmed = raw.Trim();
        using var fontScope = CssUnits.ForFont(node);
        if ((trimmed.EndsWith("em", StringComparison.Ordinal) ||
             trimmed.EndsWith("ex", StringComparison.Ordinal)) &&
            CssUnits.TryParse(trimmed, node.GetFontSize(), 0f, 0f, 0f, out var px))
            return px.ToString(System.Globalization.CultureInfo.InvariantCulture) + "px";
        return raw;
    }

    private static readonly System.Text.RegularExpressions.Regex RelativeLength =
        new(@"\d(?:em|ex|ch|rem)\b|\d%", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
}
