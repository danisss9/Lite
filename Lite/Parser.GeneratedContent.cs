using AngleSharp.Io;
using AngleSharp;
using AngleSharp.Css;
using AngleSharp.Dom;
using AngleSharp.Css.Dom;
using AngleSharp.Css.Values;
using AngleSharp.Scripting;
using AngleSharp.Xml;
using Lite.Animation;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using Lite.Network;
using Lite.Scripting;
using Lite.Scripting.Dom;
using System.Text;
using System.Text.RegularExpressions;

namespace Lite;

internal static partial class Parser
{
    /// <summary>Applies counter-reset/counter-increment for <paramref name="node"/> in document order
    /// and snapshots the current counter state onto it. Returns the counter names this node pushed
    /// via counter-reset (to be popped after its subtree). Call BEFORE traversing children.</summary>
    private static void ApplyCounters(LayoutNode node, IElement element, out List<string> pushed)
    {
        pushed = new List<string>();
        // An implicit reset made by this element scopes over its following siblings, so it
        // belongs to the enclosing element's list (document root when there is none).
        var enclosing = Current.CounterScopes.Count > 0 ? Current.CounterScopes.Peek() : null;
        // §12.4: an element that is not displayed cannot increment or reset a counter. The
        // authored keyword decides: table-column(-group) maps to no box internally, yet such
        // elements are displayed and their counters apply (counter-increment-applies-to-005).
        var display = HostDisplay(node);
        if (!display.Trim().Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            // The rule channel only carries matched style rules; an inline declaration outranks
            // every non-important rule (§6.4.3) and lives in the style attribute
            // (content-counter-007's span style="counter-reset: c 48").
            var inline = element.GetAttribute("style") is { Length: > 0 } css ? ParseDeclarations(css).Item1 : null;
            string? Counter(string prop)
            {
                var value = inline?.GetValueOrDefault(prop) ?? node.StyleOverrides.GetValueOrDefault(prop);
                // §6.2.1: 'inherit' takes the parent's computed value. counter-reset/-increment
                // are not inherited, so the keyword is resolved here rather than by the cascade
                // (counter-increment-054's `#test { counter-increment: inherit }` takes the
                // wrapper's `ident 5`). 'initial'/'unset' are the initial value, 'none'.
                if (value?.Trim() is "inherit" or "initial" or "unset")
                {
                    if (value.Trim().Equals("inherit", StringComparison.OrdinalIgnoreCase))
                    {
                        // The layout node is not attached to its parent yet at this point in the
                        // traversal, so read the parent ELEMENT's computed declaration then.
                        value = node.Parent is { } parent
                            ? parent.StyleOverrides.GetValueOrDefault(prop) ??
                              parent.Style.GetPropertyValueSafe(prop)
                            : element.ParentElement is { } parentElement
                                ? ComputeCurrentStyleFor(parentElement).GetPropertyValueSafe(prop)
                                : null;
                    }
                    else value = null;
                }
                return value;
            }
            var reset = Counter("counter-reset");
            ApplyCounterProperties(reset, Counter("counter-increment"), enclosing);

            // §12.4: "the 'list-item' counter is automatically created and incremented for every
            // list item". It is reset by the item's list — 0, or start-1 from HTML's 'start'
            // hint — unless the author's own counter-reset names it (list-style-type-017's
            // `ol { counter-reset: list-item -3 }` must win).
            if (display.Trim().Equals("list-item", StringComparison.OrdinalIgnoreCase))
            {
                // HTML §4.4.6: a 'reversed' ordered list counts DOWN (its implicit increment is
                // -1) and an 'li value' attribute sets that item's ordinal, continuing from there
                // (reversed-2.html and its value-bearing reference).
                var parent = element.ParentElement;
                var reversed = parent is not null && TagOf(parent) == "OL" && parent.HasAttribute("reversed");
                ApplyCounterProperties(null, reversed ? "list-item -1" : "list-item", enclosing);
                if (int.TryParse(element.GetAttribute("value"), out var itemValue) &&
                    _counters.TryGetValue("list-item", out var listItem) && listItem.Count > 0)
                    listItem[^1] = itemValue;
            }
            else if (TagOf(element) is "OL" or "UL" or "DIR" or "MENU")
            {
                // HTML's 'start' hint sets the list's first ordinal (start-1 before the item's
                // increment) and is applied after the author's own reset — list-style-type-017
                // writes both `counter-reset: list-item -3` and `start="-3"` and expects -3.
                // Without 'start', the author's reset (if it names list-item) stands, else the
                // list restarts the counter at 0 for its items (§12.4's implicit reset).
                // A reversed list seeds the counter one ABOVE its first ordinal, because every
                // item decrements it; with no 'start' that ordinal is the item count.
                var reversed = TagOf(element) == "OL" && element.HasAttribute("reversed");
                if (TagOf(element) == "OL" && int.TryParse(element.GetAttribute("start"), out var parsedStart))
                    ApplyCounterProperties($"list-item {(reversed ? parsedStart + 1 : parsedStart - 1)}", null, enclosing);
                else if (reversed)
                {
                    if (reset is null || !reset.Contains("list-item", StringComparison.OrdinalIgnoreCase))
                        ApplyCounterProperties($"list-item {element.Children.Count(c => TagOf(c) == "LI") + 1}", null, enclosing);
                }
                else if (reset is null || !reset.Contains("list-item", StringComparison.OrdinalIgnoreCase))
                    ApplyCounterProperties("list-item 0", null, enclosing);
            }
        }
        var (values, stacks) = SnapshotCounters();
        node.CounterValues = values;
        node.CounterStacks = stacks;
    }

    /// <summary>Applies a pseudo-element's counter-reset/counter-increment (§12.4: they apply
    /// to pseudo-elements too) and snapshots the counters its content reads. Instances it
    /// creates — explicit or implicit — join <paramref name="scope"/>.</summary>
    private static (Dictionary<string, int>? Values, Dictionary<string, List<int>>? Stacks) PseudoCounters(
        LayoutNode node, Dictionary<string, string>? pseudoStyles, List<string> scope)
    {
        // §12.1/§12.4: an element with 'display: none' generates no boxes at all, so its
        // ::before/::after do not exist and cannot increment or reset a counter either
        // (counter-increment-display-004: the hidden div's `div:before` skipped a number).
        if (pseudoStyles is null || !pseudoStyles.ContainsKey("content") || HostIsNotDisplayed(node) ||
            ResolvePseudoDisplay(node, pseudoStyles).Equals("none", StringComparison.OrdinalIgnoreCase))
            return (node.CounterValues, node.CounterStacks);
        ApplyCounterProperties(pseudoStyles.GetValueOrDefault("counter-reset"),
            pseudoStyles.GetValueOrDefault("counter-increment"), scope);
        return SnapshotCounters();
    }

    /// <summary>The element's own authored 'display' keyword (the override channel first).</summary>
    private static string HostDisplay(LayoutNode node) =>
        node.TryResolveStyle("display", out var ov) ? ov : node.Style.GetPropertyValueSafe("display");

    private static bool HostIsNotDisplayed(LayoutNode node) =>
        HostDisplay(node).Trim().Equals("none", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// CSS 2.1 §12.2: attr(X) "returns as a string the value of attribute X for the subject of the
    /// selector". The value is read from the document as it stands now, not when the box was
    /// generated, so a generated box whose 'content' uses attr() follows an attribute change; its
    /// parse-time text otherwise stays frozen (before-after-dynamic-attr-001 sets the body's
    /// my-attr after load and expects "before"). Only attr() text is re-evaluated: counters and
    /// quotes are snapshots of other state, and a content value without attr() cannot have
    /// changed with an attribute.
    /// </summary>
    internal static void RefreshGeneratedAttributeContent(LayoutNode node, string? attributeName = null)
    {
        // §5.8/§12.1: a class/id or selector-read attribute change can change which ::before /
        // ::after rules match, and a 'style' change can change the element's counter
        // properties (counter-increment-002's `style="counter-increment: c"`).
        // Either can also change what a box copies from the element: an 'inherit' in the
        // ::before/::after rules (§6.2.1; before-after-dynamic-restyle-001's
        // `body:before { border: inherit }`) or the characters of its quotes (§12.3.2).
        if (attributeName is not null && AttributeCanChangeGeneratedContent(node, attributeName))
            RefreshGeneratedContentAfterMutation(node.OwningDocument, [node]);
        var previous = Current;
        if (node.DocumentState?.ParserContext is { } context) Current = context;
        try
        {
            Recompute(node, "#pseudo-before", node.BeforeStyles);
            Recompute(node, "#pseudo-after", node.AfterStyles);
        }
        finally
        {
            Current = previous;
        }

        // The pseudo box is a direct child of the element; a table/layout normalizer may have
        // wrapped it in an anonymous box, so look through those (never into another element).
        static void Recompute(LayoutNode host, string pseudoTag, Dictionary<string, string>? styles)
        {
            if (styles is null || !styles.TryGetValue("content", out var content) ||
                !content.Contains("attr(", StringComparison.OrdinalIgnoreCase))
                return;
            if (FindGeneratedChild(host, pseudoTag) is not { } pseudo) return;
            var text = ParseContentValue(content, host, new QuoteState(QuotePairs(host, styles), 0));
            if (text is null) return;
            pseudo.TextOverride = text;
            NormalizeGeneratedWhitespace(pseudo);
        }
    }

    /// <summary>
    /// CSS 2.1 §12.1/§12.4: generated boxes and counters are functions of the CURRENT document
    /// tree. A script mutation changed which elements exist and which rules match them, but the
    /// parse-time generated boxes stayed frozen: an inserted <c>span.increment</c> got no
    /// ::before at all, and the counters of every later box kept their parse-time values
    /// (counter-increment-000..002, counter-reset-000..002 render "1-new-2-3-" for
    /// "1-2-new-3-4-"). After a mutation:
    /// <list type="bullet">
    /// <item>each <paramref name="restyled"/> element (newly inserted, or one whose matching
    /// attribute changed, or — after a sheet arrived — any element) has its ::before/::after
    /// styles re-matched and, when they changed, its generated boxes rebuilt. A box that copies
    /// from its element (<see cref="CopiesFromElement"/>) is rebuilt as well, since the
    /// element's computed values may have changed;</item>
    /// <item>when the document's generated content reads counters, the counter walk of the
    /// parse (<see cref="Traverse"/>'s order: the element's counter properties, ::before's, the
    /// children, ::after's) is replayed over the whole document, and every generated box whose
    /// 'content' uses counter()/counters() takes its new text.</item>
    /// </list>
    /// </summary>
    internal static void RefreshGeneratedContentAfterMutation(DocumentState? owner, IEnumerable<LayoutNode> restyled,
        bool replayWalk = false)
    {
        if (owner?.ParserContext is not { } context || context.PseudoElementRules.Count == 0) return;
        if (owner.Document?.DocumentElement is not { } root) return;
        var previous = Current;
        Current = context;
        var savedCounters = _counters.ToDictionary(kv => kv.Key, kv => new List<int>(kv.Value));
        var savedScopes = Current.CounterScopes.ToArray();
        var savedQuoteDepth = Current.QuoteDepth;
        try
        {
            var dirty = new HashSet<LayoutNode>();
            var restyledLetter = new List<LayoutNode>();
            foreach (var node in restyled)
                if (node.DomNode is IElement element && IsConnected(element))
                {
                    var changes = RematchPseudoStyles(element, node);
                    if ((changes & PseudoChanges.Generated) != 0 || CopiesFromElement(node))
                        dirty.Add(node);
                    if ((changes & PseudoChanges.FirstLetter) != 0) restyledLetter.Add(node);
                }
            // §5.12.2: every element is re-matched before any split is rebuilt — a block's first
            // letter can sit in a descendant (§5.12.1), whose declarations may have changed too.
            RebuildFirstLetterSplits(restyledLetter);

            // A rebuilt box that names a quote needs the walk too: it reads the quote depth of
            // its place in the document, and at depth 0 a close-quote emits nothing (§12.3.2).
            if (replayWalk || UsesCounterContent() || dirty.Any(ReadsQuotes))
            {
                _counters.Clear();
                Current.CounterScopes.Clear();
                Current.QuoteDepth = 0;
                var snapshots = new List<(LayoutNode Node, GeneratedSnapshot Snapshot)>();
                RecountSubtree(owner, root, snapshots);
                foreach (var (node, snapshot) in snapshots)
                {
                    if (dirty.Remove(node)) RebuildGeneratedChildren(node, snapshot);
                    else
                    {
                        UpdateCounterText(node, "#pseudo-before", node.BeforeStyles, snapshot.Before, snapshot.BeforeDepth);
                        UpdateCounterText(node, "#pseudo-after", node.AfterStyles, snapshot.After, snapshot.AfterDepth);
                    }
                }
            }
            // Nothing to walk for: the restyled boxes read the counters they already hold.
            foreach (var node in dirty)
                RebuildGeneratedChildren(node, new GeneratedSnapshot(
                    (node.CounterValues, node.CounterStacks), (node.CounterValues, node.CounterStacks), 0, 0));
        }
        finally
        {
            _counters.Clear();
            foreach (var kv in savedCounters) _counters[kv.Key] = kv.Value;
            Current.CounterScopes.Clear();
            for (var i = savedScopes.Length - 1; i >= 0; i--) Current.CounterScopes.Push(savedScopes[i]);
            Current.QuoteDepth = savedQuoteDepth;
            Current = previous;
        }
    }

    /// <summary>
    /// §6.4: the cascade takes every style sheet of the document, whenever it arrived. A
    /// &lt;style&gt; element whose content changed after the parse (a script filling an empty one
    /// — first-letter-dynamic-001's <c>*:after { border: 3px solid green }</c>) brings rules the
    /// parse never lifted out as ::before/::after rules, so the generated boxes kept their
    /// parse-time styles. The sheets' pseudo-element rules are lifted again (rules lifted
    /// before are kept, in document order), every element re-matches its ::before/::after
    /// rules, and the ones that changed are rebuilt. The whole counter and quote walk is
    /// replayed, so a rebuilt box reads the quote depth and counters of its place in the
    /// document rather than none (a close-quote rebuilt at depth 0 emits nothing).
    /// </summary>
    internal static void RefreshPseudoElementRulesAfterSheetChange(DocumentState owner)
    {
        if (owner.ParserContext is not { } context || owner.Document is not { } document ||
            document.DocumentElement is null)
            return;
        var previous = Current;
        Current = context;
        try { NeutralizePseudoElementRules(document); }
        finally { Current = previous; }
        var elements = new List<LayoutNode>();
        foreach (var element in document.DocumentElement.DescendantsAndSelf<IElement>())
            if (owner.FindBound(element) is { } node && ReferenceEquals(node.DomNode, element))
                elements.Add(node);
        RefreshGeneratedContentAfterMutation(owner, elements, replayWalk: true);
    }

    /// <summary>The script-created elements of a re-projected subtree whose cascade has not run
    /// yet (and so whose pseudo-element rules were never matched).</summary>
    private static List<LayoutNode> CollectUnresolvedElements(LayoutNode root)
    {
        var found = new List<LayoutNode>();
        var pending = new Stack<(LayoutNode Node, bool Moved)>();
        pending.Push((root, false));
        while (pending.TryPop(out var next))
        {
            var (node, moved) = (next.Node, next.Moved || next.Node.Moved);
            if ((node.NeedsStyleResolution || moved) && node.DomNode is IElement) found.Add(node);
            foreach (var child in node.Children) pending.Push((child, moved));
        }
        return found;
    }

    /// <summary>
    /// §5.11.3: "User agents must reflow the document when a dynamic pseudo-class applies". A rule
    /// such as <c>div:hover:before</c> matched only the state of the parse, in which nothing is
    /// hovered, so it never applied (content-178, first-letter-selector-029,
    /// first-line-selector-017). Before a layout, the elements such a rule can style match their
    /// pseudo-element rules again if the interaction state has changed since they last did.
    /// </summary>
    internal static void RefreshDynamicPseudoElements(LayoutNode root)
    {
        if (root.OwningDocument is not { ParserContext: { DynamicPseudoHosts.Count: > 0 } context } owner ||
            context.DynamicPseudoEpoch == Interaction.PseudoClassState.Epoch)
            return;
        context.DynamicPseudoEpoch = Interaction.PseudoClassState.Epoch;
        // A node a re-projection replaced is no longer the one its element is bound to.
        context.DynamicPseudoHosts.RemoveWhere(node =>
            node.DomNode is not IElement element || !ReferenceEquals(owner.FindBound(element), node));
        RefreshGeneratedContentAfterMutation(owner, context.DynamicPseudoHosts.ToList());
    }

    private static bool AttributeCanChangeGeneratedContent(LayoutNode node, string name)
    {
        if (name is "class" or "id" or "style") return true;
        if (node.OwningDocument?.ParserContext is not { } context) return false;
        foreach (var (selector, _) in context.PseudoElementRules)
            if (selector.Contains("[" + name, StringComparison.OrdinalIgnoreCase) ||
                selector.Contains("|" + name, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private readonly record struct GeneratedSnapshot(
        (Dictionary<string, int>? Values, Dictionary<string, List<int>>? Stacks) Before,
        (Dictionary<string, int>? Values, Dictionary<string, List<int>>? Stacks) After,
        int BeforeDepth, int AfterDepth);

    private static bool IsConnected(IElement element) =>
        element.Owner?.DocumentElement is { } documentElement &&
        (ReferenceEquals(documentElement, element) || documentElement.Contains(element));

    /// <summary>True when any ::before/::after rule's 'content' reads a counter.</summary>
    private static bool UsesCounterContent()
    {
        foreach (var (_, style) in _pseudoElementRules)
        {
            string content;
            try { content = style.GetPropertyValue("content") ?? ""; }
            catch { continue; }
            if (content.Contains("counter", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>Whether the element's ::before/::after declarations copy a value from it
    /// ('inherit', §6.2.1), so a change to the element's own style changes the boxes.</summary>
    private static bool InheritsIntoGeneratedBox(LayoutNode node) =>
        new[] { node.BeforeStyles, node.AfterStyles }.Any(styles => styles is not null &&
            styles.Any(kv => kv.Key != "content" && kv.Value.Trim().Equals("inherit", StringComparison.OrdinalIgnoreCase)));

    /// <summary>Whether the element's ::before/::after content names a quote (§12.3.2): its text
    /// takes the characters of the element's computed 'quotes'.</summary>
    private static bool ReadsQuotes(LayoutNode node) =>
        new[] { node.BeforeStyles, node.AfterStyles }.Any(styles => styles is not null &&
            styles.TryGetValue("content", out var content) && ContentTokens(content!).Any(token => QuoteKeyword(token) is not null));

    /// <summary>Whether a ::before/::after box is a function of its element's computed values
    /// beyond the pseudo-element declarations: the boxes are built once, so when the element is
    /// restyled (a class, id or 'style' change, or a sheet that arrived) such a box is built
    /// again. A class that sets `quotes: '<' '>'` reached the element and not its open-quote
    /// box (first-letter-dynamic-002's `#q2 { quotes: … }`).</summary>
    private static bool CopiesFromElement(LayoutNode node) =>
        InheritsIntoGeneratedBox(node) || ReadsQuotes(node);

    /// <summary>What re-matching an element's pseudo-element rules changed: its ::before/::after
    /// declarations, so its generated boxes are rebuilt, or its ::first-letter declarations, so a
    /// split made from the earlier ones no longer describes the block's first letter.</summary>
    [Flags]
    private enum PseudoChanges { None = 0, Generated = 1, FirstLetter = 2 }

    /// <summary>Re-matches the element's pseudo-element rules (§12.1, §5.12.1, §5.12.2) and
    /// reports which sets of declarations changed. The ::first-letter/::first-line declarations
    /// are taken as they match now, like the ::before/::after ones: an element that was styled at
    /// the parse kept its parse-time ::first-letter declarations whatever happened to them later,
    /// so after `div.id = "y"` the element still carried `div#x:first-letter`'s declarations and
    /// re-split its new text into a blue floated letter (first-letter-dynamic-003a/003b), and a
    /// sheet that arrived after the parse gave an element its declarations but no split
    /// (first-letter-dynamic-001).</summary>
    private static PseudoChanges RematchPseudoStyles(IElement element, LayoutNode node)
    {
        var (before, after) = (node.BeforeStyles, node.AfterStyles);
        var firstLetter = node.FirstLetterStyles;
        node.BeforeStyles = node.AfterStyles = null;
        node.FirstLetterStyles = node.FirstLineStyles = null;
        ApplyPseudoElementRules(element, node);
        node.OwningDocument?.SiblingStyles?.RecordPseudoStyle(node);
        var changes = PseudoChanges.None;
        if (!SameStyles(before, node.BeforeStyles) || !SameStyles(after, node.AfterStyles))
            changes |= PseudoChanges.Generated;
        if (!SameStyles(firstLetter, node.FirstLetterStyles))
            changes |= PseudoChanges.FirstLetter;
        return changes;

        static bool SameStyles(Dictionary<string, string>? a, Dictionary<string, string>? b) =>
            (a is null || a.Count == 0) && (b is null || b.Count == 0) ||
            a is not null && b is not null && a.Count == b.Count &&
            a.All(kv => b.TryGetValue(kv.Key, out var v) && v == kv.Value);
    }

    /// <summary>Rebuilds the ::first-letter splits of the blocks in <paramref name="changed"/>,
    /// whose ::first-letter declarations changed (§5.12.2). An element with an ancestor in the
    /// list is covered by that ancestor's rebuild. Every split under the block goes back into its
    /// hosts and is made again, and so is the split of an ancestor whose letter lived down there
    /// (§5.12.1: a block's first formatted line can be its first block child's).</summary>
    private static void RebuildFirstLetterSplits(List<LayoutNode> changed)
    {
        if (changed.Count == 0) return;
        var outermost = new HashSet<LayoutNode>(changed);
        foreach (var node in changed)
            for (var up = node.Parent; up is not null; up = up.Parent)
                if (outermost.Contains(up)) { outermost.Remove(node); break; }

        foreach (var node in outermost)
        {
            UndoFirstLetterSplits(node);
            RecreateFirstLetterSplits(node);
            for (var block = node.Parent; block is not null && !HasFirstLetterSplit(block); block = block.Parent)
                CreateFirstLetterChild(block);
        }
    }

    /// <summary>Creates the ::first-letter split of every block under <paramref name="node"/>,
    /// innermost blocks first — the order of the parse (<see cref="Traverse"/>): a block child
    /// that has its own ::first-letter keeps it, and its parent's first letter is not sought
    /// there.</summary>
    private static void RecreateFirstLetterSplits(LayoutNode node)
    {
        foreach (var child in node.Children)
            RecreateFirstLetterSplits(child);
        CreateFirstLetterChild(node);
    }

    /// <summary>Replays the parse's counter walk (<see cref="Traverse"/>) over a connected
    /// subtree in document order, recording what each element's ::before/::after read.</summary>
    private static void RecountSubtree(DocumentState owner, IElement element,
        List<(LayoutNode Node, GeneratedSnapshot Snapshot)> snapshots)
    {
        if (owner.FindBound(element) is not { } node || !ReferenceEquals(node.DomNode, element) ||
            (node.Parent is null && element.ParentElement is not null))
            return;
        ApplyCounters(node, element, out var pushed);
        Current.CounterScopes.Push(pushed);
        var before = PseudoCounters(node, node.BeforeStyles, pushed);
        var beforeDepth = AdvanceQuoteDepth(node, node.BeforeStyles);
        // A replaced element's children are never traversed (their fallback is inert).
        if (TagOf(element) is not ("IFRAME" or "AUDIO" or "VIDEO"))
            foreach (var child in element.Children)
                RecountSubtree(owner, child, snapshots);
        var afterPushed = new List<string>();
        var after = PseudoCounters(node, node.AfterStyles, afterPushed);
        var afterDepth = AdvanceQuoteDepth(node, node.AfterStyles);
        PopCounters(afterPushed);
        Current.CounterScopes.Pop();
        PopCounters(pushed);
        snapshots.Add((node, new GeneratedSnapshot(before, after, beforeDepth, afterDepth)));
    }

    /// <summary>Drops the element's ::before/::after boxes and generates them again from its
    /// current pseudo styles and counter snapshot. A ::first-letter split inside one of the old
    /// boxes would go with it (§5.12.2: the first letter can be the first character of a
    /// ::before's content), so the splits under the element are put back first and made again.</summary>
    private static void RebuildGeneratedChildren(LayoutNode node, GeneratedSnapshot snapshot)
    {
        var split = HasFirstLetterSplit(node);
        if (split) UndoFirstLetterSplits(node);
        foreach (var tag in new[] { "#pseudo-before", "#pseudo-after" })
            if (FindGeneratedChild(node, tag) is { Parent: { } parent } stale)
                parent.Children.Remove(stale);
        CreatePseudoElementChildren(node, "", snapshot.Before, snapshot.After, snapshot.BeforeDepth, snapshot.AfterDepth);
        if (split) RebuildFirstLetterSplits([node]);
    }

    /// <summary>Re-evaluates a text-only generated box whose 'content' reads a counter.</summary>
    private static void UpdateCounterText(LayoutNode host, string pseudoTag, Dictionary<string, string>? styles,
        (Dictionary<string, int>? Values, Dictionary<string, List<int>>? Stacks) counters, int quoteDepth)
    {
        if (styles is null || !styles.TryGetValue("content", out var content) ||
            !content.Contains("counter", StringComparison.OrdinalIgnoreCase))
            return;
        if (FindGeneratedChild(host, pseudoTag) is not { Children.Count: 0 } pseudo) return;
        var saved = (host.CounterValues, host.CounterStacks);
        (host.CounterValues, host.CounterStacks) = counters;
        List<ContentRun>? runs;
        try { runs = ParseContentRuns(content, host, new QuoteState(QuotePairs(host, styles), quoteDepth)); }
        finally { (host.CounterValues, host.CounterStacks) = saved; }
        if (runs is null || runs.Any(r => r.IsImage)) return;
        var text = TextOf(runs);
        if (text == pseudo.DisplayText) return;
        pseudo.TextOverride = text;
        NormalizeGeneratedWhitespace(pseudo);
    }

    /// <summary>The element's generated child, looking through the anonymous boxes the layout
    /// normalizers wrap around children (never into another element's subtree).</summary>
    private static LayoutNode? FindGeneratedChild(LayoutNode node, string pseudoTag)
    {
        foreach (var child in node.Children)
        {
            if (child.TagName == pseudoTag) return child;
            if (child.DomNode is null && child.TagName.StartsWith("#anon", StringComparison.Ordinal) &&
                FindGeneratedChild(child, pseudoTag) is { } nested)
                return nested;
        }
        return null;
    }

    /// <summary>§12.4.1: a counter-reset's scope is the element, its descendants AND its following
    /// siblings with theirs, so the instance joins <paramref name="scope"/> — the enclosing
    /// element's list, popped when the PARENT ends (never popped when null: the root). A reset of
    /// a name this scope level already holds (a previous sibling's, or this element's own)
    /// replaces that instance instead of nesting under it; popping it at the resetting element's
    /// own end made the next sibling count on from the outer counter (content-counter-007: 49,
    /// then 13 instead of 50). An increment of a counter in no scope is an implicit reset to 0
    /// on the same box, scoped the same way.</summary>
    private static void ApplyCounterProperties(string? reset, string? increment, List<string>? scope)
    {
        // §12.4: "If the same counter is specified more than once in the value of the
        // 'counter-reset' and 'counter-increment' properties, each reset/increment of the counter
        // is processed in the order specified" — a repeated name resets the instance this
        // declaration already created; it does not nest a new one under it (counters-root-000's
        // `html { counter-reset: c 0 c 4 c 0 }` is one instance whose value ends at 0).
        HashSet<string>? resetHere = null;
        if (reset is not null && !reset.Equals("none", StringComparison.OrdinalIgnoreCase))
            foreach (var part in ParseCounterSpec(reset, 0))
            {
                if (!_counters.TryGetValue(part.Name, out var stack))
                    _counters[part.Name] = stack = new List<int>();
                if (stack.Count > 0 && (resetHere?.Contains(part.Name) == true ||
                                        (scope is not null && scope.Contains(part.Name))))
                    stack[^1] = part.Value;         // a later sibling's reset replaces the instance
                else
                {
                    stack.Add(part.Value);          // push a new nested instance
                    scope?.Add(part.Name);
                }
                (resetHere ??= new HashSet<string>(StringComparer.Ordinal)).Add(part.Name);
            }

        if (increment is not null && !increment.Equals("none", StringComparison.OrdinalIgnoreCase))
            foreach (var part in ParseCounterSpec(increment, 1))
            {
                if (!_counters.TryGetValue(part.Name, out var stack))
                    _counters[part.Name] = stack = new List<int>();
                if (stack.Count == 0)
                {
                    stack.Add(0);
                    scope?.Add(part.Name);
                }
                stack[^1] += part.Value;
            }
    }

    private static (Dictionary<string, int>? Values, Dictionary<string, List<int>>? Stacks) SnapshotCounters()
    {
        Dictionary<string, int>? values = null;
        Dictionary<string, List<int>>? stacks = null;
        foreach (var (name, stack) in _counters)
        {
            if (stack.Count == 0) continue;
            (values ??= new())[name] = stack[^1];
            (stacks ??= new())[name] = new List<int>(stack);
        }
        return (values, stacks);
    }

    /// <summary>Pops the counter instances pushed by a node's counter-reset when its subtree ends.</summary>
    private static void PopCounters(List<string> pushed)
    {
        foreach (var name in pushed)
            if (_counters.TryGetValue(name, out var stack) && stack.Count > 0)
                stack.RemoveAt(stack.Count - 1);
    }

    /// <summary>
    /// If the node has ::before or ::after styles with a content property,
    /// creates synthetic inline children at the start/end of the children list.
    /// </summary>
    /// <param name="directTextRaw">The element's own text before it was trimmed, so a boundary
    /// space that sits between the text and an adjacent pseudo-element can be restored — that
    /// space is mid-line, not end-of-line, so §16.6.1 keeps it.</param>
    /// <param name="beforeCounters">Counter snapshot ::before's content reads (after its own
    /// counter properties, before the children).</param>
    /// <param name="afterCounters">Counter snapshot ::after's content reads (after the children
    /// and its own counter properties).</param>
    private static void CreatePseudoElementChildren(LayoutNode node, string directTextRaw,
        (Dictionary<string, int>? Values, Dictionary<string, List<int>>? Stacks) beforeCounters,
        (Dictionary<string, int>? Values, Dictionary<string, List<int>>? Stacks) afterCounters,
        int beforeQuoteDepth = 0, int afterQuoteDepth = 0)
    {
        List<ContentRun>? ContentRunsWith((Dictionary<string, int>? Values, Dictionary<string, List<int>>? Stacks) counters, string content,
            Dictionary<string, string> pseudoStyles, int quoteDepth)
        {
            var (values, stacks) = (node.CounterValues, node.CounterStacks);
            (node.CounterValues, node.CounterStacks) = counters;
            try { return ParseContentRuns(content, node, new QuoteState(QuotePairs(node, pseudoStyles), quoteDepth)); }
            finally { (node.CounterValues, node.CounterStacks) = (values, stacks); }
        }

        // The has-content pre-check runs at each pseudo's OWN quote depth with the element's
        // own quote pairs — a depth-0 evaluation drops a :after made purely of close-quote
        // keywords (they emit nothing un-nested), though at its real depth (after :before's
        // opens) the same content renders the closing text (the quotes family's "PASS" =
        // "PA" | "SS" from open-quote/close-quote pairs).
        bool hasBefore = node.BeforeStyles != null && node.BeforeStyles.TryGetValue("content", out var beforeContent)
                         && ParseContentValue(beforeContent!, node,
                             new QuoteState(QuotePairs(node, node.BeforeStyles!), beforeQuoteDepth)) != null;
        bool hasAfter = node.AfterStyles != null && node.AfterStyles.TryGetValue("content", out var afterContent)
                        && ParseContentValue(afterContent!, node,
                            new QuoteState(QuotePairs(node, node.AfterStyles!), afterQuoteDepth)) != null;

        if (!hasBefore && !hasAfter) return;

        // If the parent node has its own text, move it into a #text child so that
        // pseudo-elements and the original text flow together as inline children.
        if (!string.IsNullOrEmpty(node.DisplayText))
        {
            // Put back the single collapsed space on whichever side a pseudo-element continues the
            // line, e.g. "<div>Filler text </div>" + a ::after must render "Filler text Filler text".
            var keepLead = hasBefore && directTextRaw.Length > 0 && char.IsWhiteSpace(directTextRaw[0]);
            var keepTrail = hasAfter && directTextRaw.Length > 0 && char.IsWhiteSpace(directTextRaw[^1]);
            var ownText = (keepLead ? " " : "") + node.DisplayText + (keepTrail ? " " : "");
            var textChild = new LayoutNode(null, "#text", ownText, node.Style);
            textChild.ResetNonInheritedStyles();
            textChild.StyleOverrides["display"] = "inline";
            textChild.Parent = node;
            node.Children.Add(textChild);
            node.TextOverride = "";
        }
        else if (hasBefore && hasAfter && string.IsNullOrWhiteSpace(directTextRaw) && directTextRaw.Length > 0)
        {
            // §16.6.1: a whitespace-only text node between the two generated boxes is mid-line,
            // so it keeps one collapsed space (the body's "\n" in before-after-dynamic-attr-001
            // renders "before after!"). At the start or end of a line the spaces are removed,
            // which is why only the ::before+::after form keeps it.
            var space = new LayoutNode(null, "#text", " ", node.Style);
            space.ResetNonInheritedStyles();
            space.StyleOverrides["display"] = "inline";
            space.Parent = node;
            node.Children.Add(space);       // ::before lands at 0 below, ::after is appended
        }

        if (hasBefore)
        {
            var beforeRuns = ContentRunsWith(beforeCounters, node.BeforeStyles!["content"], node.BeforeStyles!, beforeQuoteDepth);
            var pseudoNode = new LayoutNode(null, "#pseudo-before", OwnTextOf(beforeRuns), node.Style);
            ResetGeneratedBoxGeometry(pseudoNode);
            // 'content: url(...)': the box is the image (§12.2) — empty text, fetched bitmap.
            // The url() runs (a lone url() included) are built by PopulatePseudoContent below.
            pseudoNode.StyleOverrides["display"] = ResolvePseudoDisplay(node, node.BeforeStyles!);
            foreach (var (p, v) in node.BeforeStyles!)
            {
                // 'display' is skipped: it was already resolved above (css-wide keywords), and
                // copying the raw value here would overwrite that with e.g. the literal "inherit".
                if (p != "content" && p != "display")
                    pseudoNode.StyleOverrides[p] = ResolvePseudoValue(node, p, v);
            }
            // CSS 2.1 §10.8.1: 'vertical-align' does not inherit and its initial value is
            // 'baseline'. The generated box borrows the originating element's style object, so an
            // element whose own value is 'middle' — every table cell through the UA sheet — leaked
            // it into its ::before and the first line grew by the disagreement with the strut
            // (content-037's green "PASS PASS" sat 2px below the same text in the reference cell).
            pseudoNode.StyleOverrides.TryAdd("vertical-align", "baseline");
            InheritHintProperties(node, pseudoNode);
            PopulatePseudoContent(pseudoNode, beforeRuns);
            NormalizeGeneratedWhitespace(pseudoNode);
            MarkCounterBullet(pseudoNode, node.BeforeStyles!["content"]);
            pseudoNode.Parent = node;
            // §12.5.1: the list marker precedes ::before. A rebuilt box finds the marker already
            // in place, so it lands after it rather than in front of it.
            var at = node.Children.Count > 0 && node.Children[0].TagName == "#pseudo-marker" ? 1 : 0;
            node.Children.Insert(at, pseudoNode);
        }

        if (hasAfter)
        {
            var afterRuns = ContentRunsWith(afterCounters, node.AfterStyles!["content"], node.AfterStyles!, afterQuoteDepth);
            var pseudoNode = new LayoutNode(null, "#pseudo-after", OwnTextOf(afterRuns), node.Style);
            ResetGeneratedBoxGeometry(pseudoNode);
            // The url() runs (a lone url() included) are built by PopulatePseudoContent below.
            pseudoNode.StyleOverrides["display"] = ResolvePseudoDisplay(node, node.AfterStyles!);
            foreach (var (p, v) in node.AfterStyles!)
            {
                // 'display' is skipped: it was already resolved above (css-wide keywords), and
                // copying the raw value here would overwrite that with e.g. the literal "inherit".
                if (p != "content" && p != "display")
                    pseudoNode.StyleOverrides[p] = ResolvePseudoValue(node, p, v);
            }
            // §10.8.1: 'vertical-align' does not inherit; the generated box starts at 'baseline',
            // not at the originating element's value (see the ::before case above).
            pseudoNode.StyleOverrides.TryAdd("vertical-align", "baseline");
            InheritHintProperties(node, pseudoNode);
            PopulatePseudoContent(pseudoNode, afterRuns);
            NormalizeGeneratedWhitespace(pseudoNode);
            MarkCounterBullet(pseudoNode, node.AfterStyles!["content"]);
            pseudoNode.Parent = node;
            node.Children.Add(pseudoNode);
        }
    }

    /// <summary>
    /// CSS 2.1 §12.5.1: the list-item marker is an inline box — "the first inline box in the
    /// principal block box" for 'list-style-position: inside', and a box outside the principal
    /// block box for 'outside'. Generating it as a real child (rather than painting it over the
    /// content box at a reserved indent) is what gives an empty item the marker's line box, puts
    /// an inside marker on a line of its own above a block child (list-style-position-005/023),
    /// and lets the item's text wrap after it so continuation lines start at the content edge —
    /// the hanging indent of list-style-position-020/022.
    /// <para>An 'outside' marker is painted by the list-item painter, so its box is zero-width
    /// and only added when the item has no other in-flow content: the item still gets the marker's
    /// line (an empty <c>&lt;li&gt;</c> is one line tall), which places the marker of an empty item
    /// where the reference puts it (list-style-applies-to-009/012).</para>
    /// </summary>
    private static void CreateListMarkerChild(LayoutNode node, IElement? element)
    {
        // §12.5 / §12.1: a ::before or ::after box with 'display: list-item' is a list item too,
        // and gets its own marker box. Without one the painter drew its inside marker at an
        // indent layout never reserved: a floated generated item shrank to its text alone, and
        // the item's own marker and text overlapped it (list-style-position-014/016).
        foreach (var pseudo in node.Children.ToList())
            if (pseudo.TagName is "#pseudo-before" or "#pseudo-after" &&
                pseudo.GetDisplay() == DisplayType.ListItem)
                CreateListMarkerChild(pseudo, null);

        if (node.GetDisplay() != DisplayType.ListItem) return;

        // Idempotent across re-projections: replace any marker from an earlier pass.
        node.Children.RemoveAll(c => c.TagName == "#pseudo-marker");
        node.OutsideMarkerImage = null;

        var position = node.GetListStylePosition();
        var type = node.GetListStyleType();
        var imageUrl = node.GetListStyleImage();
        var image = imageUrl is null or "none" ? null
            : ResourceLoader.FetchImage(imageUrl, _documentBaseUrl ?? _baseUrl, Session);
        // A loadable 'list-style-image' replaces the type's marker; 'none' without an image has
        // no marker box at all (§12.6.2).
        if (image is null && type == Lite.Extensions.ListStyleType.None) return;

        var marker = new LayoutNode(null, "#pseudo-marker", "", node.Style);
        marker.ResetNonInheritedStyles();
        // §6.2.1: the marker and the item's moved text inherit from the item. Sharing its style
        // object carries the cascade, not the override channel, where a generated list item's
        // own declarations live: ::before { color: yellow } painted its text blue, its host's
        // colour (list-style-position-012/014/016).
        Layout.StyleResolver.InheritOverrideChannel(node, marker);
        marker.StyleOverrides["display"] = "inline";
        // §10.8.1: the generated box is its own inline box and 'vertical-align' does not inherit.
        marker.StyleOverrides["vertical-align"] = "baseline";
        // §12.5.1: the marker is a box of its own, and 'background' does not inherit (§14.2), so
        // it is transparent. The shared style object answered the item's background, and the
        // marker slot painted it over the inside disc the list-item painter had just drawn
        // (list-style-position-011/012: a silver box over the blue bullet).
        marker.StyleOverrides["background-color"] = "transparent";
        marker.StyleOverrides["background-image"] = "none";

        if (position == ListStylePosition.Inside)
        {
            if (image is not null)
            {
                marker.Image = image;
                marker.StyleOverrides["margin-right"] = "4px";
            }
            else
            {
                // §12.4: the ordinal is the implicit 'list-item' counter (falling back to the
                // sibling position for a node with no snapshot).
                var index = 1;
                if (node.CounterValues?.TryGetValue("list-item", out var count) == true) index = count;
                else
                    for (var sibling = element?.PreviousElementSibling; sibling is not null;
                         sibling = sibling.PreviousElementSibling)
                        if (TagOf(sibling) == "LI") index++;
                var keyword = CssCounterStyles.Keyword(type);
                if (CssCounterStyles.InsideMarkerText(index, keyword) is not { } text) return;
                marker.TextOverride = text;
                // The bullet styles are drawn as shapes by the list-item painter (§12.6.2's
                // disc/circle/square are figures, not glyphs). Its shape is larger and rounder
                // than the font's bullet character, so the glyph keeps the line's width while
                // staying invisible under the drawn figure.
                if (!CssCounterStyles.HasTextMarker(keyword))
                    marker.StyleOverrides["color"] = "transparent";
            }

            // The item's own (folded) text becomes a #text child after the marker — the same
            // representation ::before uses — so the marker and content share the first line.
            MoveOwnTextIntoChild(node);
        }
        else
        {
            // An image marker stands on the baseline of the item's first line, which grows to hold
            // it (LayoutNode.OutsideMarkerImage), so the item's text goes through the inline layout.
            node.OutsideMarkerImage = image;
            if (image is not null) MoveOwnTextIntoChild(node);
            // The item's own float/position never makes it empty: only out-of-flow DESCENDANTS
            // contribute nothing to its lines (a floated list item with text, list-style-image-005).
            if (!string.IsNullOrEmpty(node.DisplayText) || node.Children.Any(HasInFlowContent)) return;
            // The marker paints outside the box, so its line slot is zero-width; a zero-width
            // space is content that creates the line (§9.4.2: a line exists only if something
            // on it renders) without advancing the pen or painting ink.
            marker.TextOverride = "\uFEFF";
        }

        marker.Parent = node;
        node.Children.Insert(0, marker);

    }

    /// <summary>Turns the text folded into a childless element into a text child, so that it is
    /// laid out line box by line box like mixed content.</summary>
    internal static void MoveOwnTextIntoChild(LayoutNode node)
    {
        if (string.IsNullOrEmpty(node.DisplayText)) return;
        var textChild = new LayoutNode(null, "#text", node.DisplayText, node.Style);
        textChild.ResetNonInheritedStyles();
        Layout.StyleResolver.InheritOverrideChannel(node, textChild);
        textChild.StyleOverrides["display"] = "inline";
        textChild.Parent = node;
        node.Children.Add(textChild);
        node.TextOverride = "";
    }

    /// <summary>True when the node or a descendant contributes an in-flow box (text, a normal
    /// element, ::before/::after content). Floats, absolutely positioned boxes and display:none
    /// subtrees do not: an item holding only those is still "empty" for its marker line.</summary>
    private static bool HasInFlowContent(LayoutNode node)
    {
        if (node.GetDisplay() == DisplayType.None) return false;
        if (node.GetFloat() != FloatType.None) return false;
        if (node.GetPosition() is PositionType.Absolute or PositionType.Fixed) return false;
        if (!string.IsNullOrEmpty(node.DisplayText)) return true;
        // An in-flow block-level box is content of the item even when it holds no text: the
        // marker sits beside its top (§12.5.1 places an outside marker relative to the
        // principal box, not on a line of its own), so the item gets no extra marker line
        // that would push the block down (padding-left-applies-to-010's reference).
        if (node.TagName is { Length: > 0 } tag && tag[0] != '#' &&
            node.GetDisplay() is DisplayType.Block or DisplayType.ListItem or DisplayType.Table
                or DisplayType.Flex)
            return true;
        return node.Children.Any(HasInFlowContent);
    }

    /// <summary>
    /// CSS 2.1 §5.12.1: splits off the first letter of a block's first line into a real inline
    /// box carrying the <c>::first-letter</c> declarations, so it takes part in layout — it
    /// contributes its own font metrics and 'line-height' to the line box, its width to line
    /// breaking, and it paints backgrounds, borders and every other property through the ordinary
    /// inline path. Styling it at paint time instead (re-drawing the first characters in another
    /// font) left the line box sized for the parent's font, so a larger first letter overlapped
    /// the line above and the whole block sat at the wrong height.
    /// <para>The "first letter" is the first letter plus any Ps/Pe/Pi/Pf/Po punctuation that
    /// precedes or follows it. Text that is only punctuation yields no first-letter box.</para>
    /// </summary>
    private static void CreateFirstLetterChild(LayoutNode node)
    {
        if (node.FirstLetterStyles is not { Count: > 0 } styles) return;
        // Only a block container gets a ::first-letter; an inline one inherits its block's.
        if (node.StyleOverrides.TryGetValue("display", out var d) && d is "none" or "inline") return;

        // The first letter comes from the first in-flow text in the block: the node's own text, or
        // the first descendant that has some (a leading ::before box, or an inline child).
        // §5.12.2: punctuation that precedes the letter belongs to ::first-letter even when it
        // sits in an earlier box — a ::before open-quote or an enclosing inline's own text
        // (first-letter-quote-002/005) — so a run of punctuation-only hosts carries on to the
        // next one, and every piece is split into a first-letter box of its own.
        var punctuationHosts = new List<LayoutNode>();
        LayoutNode? letterHost = null;
        var letterLength = 0;
        foreach (var host in FirstLineTextHosts(node, new FirstLineWalk()))
        {
            var len = FirstLetterLength(host.DisplayText);
            if (len > 0) { letterHost = host; letterLength = len; break; }
            if (!IsFirstLetterPunctuationOnly(host.DisplayText)) break;
            punctuationHosts.Add(host);
        }
        if (letterHost is null) return;

        foreach (var host in punctuationHosts)
            SplitFirstLetter(node, host, host.DisplayText.Length, styles);
        SplitFirstLetter(node, letterHost, letterLength, styles);
    }

    /// <summary>Splits the first <paramref name="len"/> characters of <paramref name="host"/>'s
    /// text into a ::first-letter box followed by the rest of its text.</summary>
    private static void SplitFirstLetter(LayoutNode node, LayoutNode host, int len, Dictionary<string, string> styles)
    {
        var text = host.DisplayText;
        var letter = new LayoutNode(null, "#pseudo-first-letter", text[..len], host.Style);
        // §5.12.2: the letter is a box of its own whose margin, padding and background are its
        // own declarations or their initial values; it borrows the block's style object, so
        // reset the block's box geometry before applying the rule's declarations.
        ResetGeneratedBoxGeometry(letter);
        letter.StyleOverrides["display"] = "inline";
        CopyInheritedStyles(host, letter);
        foreach (var (p, v) in styles)
            if (p != "content" && p != "display")
                letter.StyleOverrides[p] = ResolvePseudoValue(node, p, v);
        // §10.8.1: the ::first-letter box is its own inline box, so its undeclared
        // 'vertical-align' is the initial 'baseline', not the host element's value.
        letter.StyleOverrides.TryAdd("vertical-align", "baseline");
        InheritHintProperties(node, letter);

        var rest = new LayoutNode(null, "#text", text[len..], host.Style);
        rest.ResetNonInheritedStyles();
        rest.StyleOverrides["display"] = "inline";
        CopyInheritedStyles(host, rest);
        // The tail is an inline child once the letter is split off, so it starts from the
        // initial baseline rather than reading the host's non-inherited 'vertical-align'
        // (a table cell's UA 'middle' pushed the rest of the text 2px down:
        // first-letter-selector-007).
        rest.StyleOverrides["vertical-align"] = "baseline";

        // The host keeps its box (and its own styles) but hands its text to the two new children,
        // which flow inside it as ordinary inline content.
        host.TextOverride = "";
        letter.Parent = host;
        rest.Parent = host;
        // A host that is all leading punctuation hands its whole text to the letter box.
        if (rest.DisplayText.Length > 0) host.Children.Insert(0, rest);
        host.Children.Insert(0, letter);
    }

    /// <summary>Copies the host's inherited values into a synthesized box. The split boxes are new
    /// inline boxes between the host and its text, and a #text child only shares its parent's
    /// Style object, not the parent's override channel — so a ::before's own `color: green` was
    /// lost by the letter and its tail (before-first-letter-selector-001 painted both black).</summary>
    private static void CopyInheritedStyles(LayoutNode host, LayoutNode target)
    {
        var source = host.TagName == "#text" && host.Parent is { } parent ? parent : host;
        foreach (var prop in PropertyTable.InheritedProperties)
            if (source.TryResolveRestingStyle(prop, out var value))
                target.StyleOverrides.TryAdd(prop, value);
    }

    /// <summary>CSS 2.1 §5.12.2: the ::first-letter box follows the block's first-line text, which a
    /// DOM mutation can change; re-projection preserves the block's box, so the split is never
    /// rebuilt (first-letter-quote-004 appends the text after layout, nested-003/004/005 set it).
    /// Rebuilds the split only when the stored one no longer matches the document.</summary>
    internal static void RefreshFirstLetter(LayoutNode block)
    {
        if (block.FirstLetterStyles is not { Count: > 0 }) return;
        if (!HasFirstLetterSplit(block))
            CreateFirstLetterChild(block);
        else if (UndoStaleFirstLetterSplit(block))
        {
            // A letter spread over several boxes (leading punctuation in an earlier one) is
            // rebuilt whole: the pieces still in place go back to their hosts first.
            UndoFirstLetterSplits(block);
            CreateFirstLetterChild(block);
        }
    }

    /// <summary>Re-runs ::first-letter generation for <paramref name="node"/> and the blocks that
    /// contain it, after its text changed.</summary>
    internal static void RefreshFirstLetterForAncestors(LayoutNode node)
    {
        for (var block = node; block is not null; block = block.Parent)
            RefreshFirstLetter(block);
    }

    private static bool HasFirstLetterSplit(LayoutNode node)
    {
        foreach (var child in node.Children)
            if (child.TagName == "#pseudo-first-letter" || HasFirstLetterSplit(child)) return true;
        return false;
    }

    /// <summary>True when the split under <paramref name="node"/> was stale and removed. The split
    /// inserted one #pseudo-first-letter and a synthetic #text tail at its host's child list; its
    /// text was taken out of the host, so a host whose document text no longer matches that pair
    /// has been mutated. The host's text is left in the override channel for the re-split, and an
    /// unchanged split stays (a later sibling's mutation does not disturb it). A generated box's
    /// own text is not a function of the DOM and is left alone.</summary>
    private static bool UndoStaleFirstLetterSplit(LayoutNode node)
    {
        foreach (var child in node.Children)
            if (UndoStaleFirstLetterSplit(child)) return true;

        var idx = node.Children.FindIndex(c => c.TagName == "#pseudo-first-letter");
        if (idx < 0 || node.DomNode is not (IText or IElement)) return false;
        var letter = node.Children[idx];
        var tail = idx + 1 < node.Children.Count && node.Children[idx + 1].TagName == "#text" &&
                   node.Children[idx + 1].DomNode is null
            ? node.Children[idx + 1] : null;
        var splitText = letter.DisplayText + (tail?.DisplayText ?? "");
        var current = CollapseWhitespace(node.DomNode.TextContent ?? "");
        if (current == splitText) return false;

        node.Children.Remove(letter);
        if (tail is not null) node.Children.Remove(tail);
        node.TextOverride = current;
        return true;
    }

    /// <summary>Puts the text of every ::first-letter split under <paramref name="node"/> back
    /// into its host: the document's text for a DOM host, the pieces' own text for a generated
    /// one. The splits are then made again by <see cref="RecreateFirstLetterSplits"/>.</summary>
    private static void UndoFirstLetterSplits(LayoutNode node)
    {
        foreach (var child in node.Children)
            UndoFirstLetterSplits(child);

        var idx = node.Children.FindIndex(c => c.TagName == "#pseudo-first-letter");
        if (idx < 0) return;
        var letter = node.Children[idx];
        var tail = idx + 1 < node.Children.Count && node.Children[idx + 1].TagName == "#text" &&
                   node.Children[idx + 1].DomNode is null
            ? node.Children[idx + 1] : null;
        node.TextOverride = node.DomNode is IText or IElement
            ? CollapseWhitespace(node.DomNode.TextContent ?? "")
            : letter.DisplayText + (tail?.DisplayText ?? "");
        node.Children.Remove(letter);
        if (tail is not null) node.Children.Remove(tail);
    }

    /// <summary>Walk state shared by the nested <see cref="FirstLineTextHosts"/> iterators.</summary>
    private sealed class FirstLineWalk { public bool Stopped; }

    /// <summary>The nodes, in document order, whose own text starts <paramref name="node"/>'s
    /// first line: the node itself, or its inline descendants with text. The walk ends at
    /// anything that is not inline-level — a block child starts its own first line and gets its
    /// own ::first-letter — and at content that precedes any letter (a replaced box, a break).
    /// The first host is the one the letter normally comes from; the later ones are only read
    /// when the earlier ones are all punctuation.</summary>
    private static IEnumerable<LayoutNode> FirstLineTextHosts(LayoutNode node, FirstLineWalk walk)
    {
        if (!string.IsNullOrEmpty(node.DisplayText))
        {
            yield return node;
            // A host whose own text comes with boxes of its own: where its text sits among them
            // is not known here, so the walk goes no further.
            if (node.Children.Count > 0) walk.Stopped = true;
            yield break;
        }
        foreach (var child in node.Children)
        {
            if (walk.Stopped) yield break;
            // The list marker is not part of the item's first letter (§12.5.1 places it before
            // the content): `li::first-letter` styles the content, not the bullet.
            if (child.TagName == "#pseudo-marker") continue;
            // Floats and absolutely positioned boxes are not on the first line; an atomic inline
            // (inline-block/-table) or a block ends the search — ::first-letter never reaches into
            // them (§5.12.2; first-letter-selector-017's red inline-block p).
            if (child.TagName != "#text" && (child.GetFloat() != FloatType.None ||
                child.GetPosition() is PositionType.Absolute or PositionType.Fixed))
                continue;
            // Replaced content and a forced break are CONTENT on the line: the first letter
            // matches only when nothing precedes it (§5.12.2 — an <img> or <br> before the text
            // stops the match entirely; first-letter-selector-002/005/016's red first letter).
            if (child.TagName == "BR" || BoxEngine.IsReplacedImage(child)) { walk.Stopped = true; yield break; }
            // §5.12.1: the first formatted line of a block container is the first line of its
            // first in-flow block-level child when nothing precedes it, so the letter comes from
            // there (first-letter-selector-028's `div#test:first-letter` over an inner div).
            // A child that already carries its own ::first-letter keeps it.
            if (child.TagName != "#text" && child.GetDisplay() is DisplayType.Block)
            {
                if (!HasFirstLetterSplit(child))
                    foreach (var inner in FirstLineTextHosts(child, walk))
                        yield return inner;
                walk.Stopped = true;
                yield break;
            }
            if (child.TagName != "#text" && child.GetDisplay() != DisplayType.Inline)
            {
                walk.Stopped = true;
                yield break;
            }
            if (!string.IsNullOrWhiteSpace(child.DisplayText))
            {
                yield return child;
                if (child.Children.Count > 0) { walk.Stopped = true; yield break; }
                continue;
            }
            if (child.Children.Count > 0)
                foreach (var inner in FirstLineTextHosts(child, walk))
                    yield return inner;
        }
    }

    /// <summary>True when <paramref name="text"/> is nothing but Ps/Pe/Pi/Pf/Po punctuation, the
    /// characters that may precede the first letter (§5.12.2).</summary>
    private static bool IsFirstLetterPunctuationOnly(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        for (var i = 0; i < text.Length; i++)
        {
            var cp = char.IsSurrogatePair(text[i], i + 1 < text.Length ? text[i + 1] : ' ')
                ? char.ConvertToUtf32(text, i) : text[i];
            if (cp > 0xFFFF) i++;
            if (!IsFirstLetterPunctuation(cp)) return false;
        }
        return true;
    }

    private static bool IsFirstLetterPunctuation(int codePoint) =>
        System.Globalization.CharUnicodeInfo.GetUnicodeCategory(codePoint) is
            System.Globalization.UnicodeCategory.OpenPunctuation or
            System.Globalization.UnicodeCategory.ClosePunctuation or
            System.Globalization.UnicodeCategory.InitialQuotePunctuation or
            System.Globalization.UnicodeCategory.FinalQuotePunctuation or
            System.Globalization.UnicodeCategory.OtherPunctuation;

    /// <summary>Length of the ::first-letter run at the start of <paramref name="text"/>: any
    /// leading Ps/Pe/Pi/Pf/Po punctuation, the letter itself, and any punctuation directly after
    /// it (CSS 2.1 §5.12.1). Zero when there is no letter at all. The walk is per CODE POINT:
    /// astral punctuation (first-letter-punctuation-334's U+10100 word separators) is a
    /// surrogate pair, and a code-unit walk split half a pair, corrupting the text.</summary>
    internal static int FirstLetterLength(string text)
    {
        static int LengthOf(char high, char next) => char.IsHighSurrogate(high) && char.IsLowSurrogate(next) ? 2 : 1;
        static int CodePointAt(string s, int i) => char.IsSurrogatePair(s[i], i + 1 < s.Length ? s[i + 1] : ' ')
            ? char.ConvertToUtf32(s, i) : s[i];

        var i = 0;
        while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
        while (i < text.Length && IsFirstLetterPunctuation(CodePointAt(text, i)))
            i += LengthOf(text[i], i + 1 < text.Length ? text[i + 1] : ' ');
        if (i >= text.Length) return 0;   // punctuation only: no first letter to style
        i += LengthOf(text[i], i + 1 < text.Length ? text[i + 1] : ' ');   // the letter itself
        while (i < text.Length && IsFirstLetterPunctuation(CodePointAt(text, i)))
            i += LengthOf(text[i], i + 1 < text.Length ? text[i + 1] : ' ');
        return i;
    }

    /// <summary>
    /// The 'display' a ::before/::after box should use. Defaults to 'inline' (the initial value for
    /// generated content). 'inherit' has to be resolved here against the originating element: these
    /// pseudo styles are written straight into StyleOverrides, so the cascade's css-wide-keyword
    /// resolution never sees them and the literal string "inherit" would reach GetDisplay, which
    /// does not recognise it and would silently fall back to 'inline'.
    /// </summary>
    private static string ResolvePseudoDisplay(LayoutNode host, Dictionary<string, string> pseudoStyles)
    {
        var display = pseudoStyles.GetValueOrDefault("display", "inline").Trim();
        if (!display.Equals("inherit", StringComparison.OrdinalIgnoreCase)) return display;

        var hostDisplay = host.TryResolveStyle(AngleSharp.Css.PropertyNames.Display, out var ov)
            ? ov : host.Style.GetPropertyValueSafe(AngleSharp.Css.PropertyNames.Display);
        hostDisplay = hostDisplay?.Trim();
        // Guard against the host itself computing to 'inherit' (or to nothing) — fall back to the
        // initial value rather than looping.
        return string.IsNullOrEmpty(hostDisplay)
               || hostDisplay.Equals("inherit", StringComparison.OrdinalIgnoreCase)
            ? "inline"
            : hostDisplay;
    }

    /// <summary>The inherited properties an HTML presentational hint may set. A hint lives in
    /// the host's StyleOverrides and the generated box shares only the Style object, so an
    /// inherited hint (body text="green" → color) has to be handed to the pseudo explicitly
    /// (§6.2.1; content-145's ::before was black on a green body).</summary>
    private static readonly HashSet<string> InheritedHintProps = new(StringComparer.OrdinalIgnoreCase)
    {
        "color", "font-family", "font-size", "font-style", "font-weight", "font-variant",
        "line-height", "letter-spacing", "word-spacing", "text-align", "text-indent",
        "text-transform", "white-space", "direction", "visibility", "cursor", "quotes",
        "list-style-type", "list-style-position", "list-style-image",
    };

    private static void InheritHintProperties(LayoutNode host, LayoutNode generated)
    {
        foreach (var property in host.HintAppliedProps)
            if (InheritedHintProps.Contains(property) &&
                host.StyleOverrides.TryGetValue(property, out var value))
                generated.StyleOverrides.TryAdd(property, value);
    }

    /// <summary>CSS 2.1 §12.2 attr(X): the named attribute's value. An exact match is preferred;
    /// HTML's attribute names are ASCII case-insensitive, so `attr(Title)` finds `title`
    /// (content-attr-case-001). XML attribute names are case-sensitive, so an XML document
    /// (XHTML served as XML) matches exactly only: `attr(Title)` does not find `title`
    /// (content-attr-case-002).</summary>
    private static string AttributeValue(LayoutNode node, string name)
    {
        if (node.Attributes.TryGetValue(name, out var exact)) return exact;
        if (IsXmlDocument) return "";
        foreach (var (key, value) in node.Attributes)
            if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase)) return value;
        return "";
    }

    /// <summary>CSS 2.1 §6.2.1: 'inherit' on a generated box takes the originating element's
    /// computed value. Pseudo declarations are copied straight into StyleOverrides, so leaving
    /// the literal token there reached the property readers as an unknown value — `white-space:
    /// inherit` on `:before` collapsed a 'pre' item's "\A" to a space instead of a forced break
    /// (content-172), and `float: inherit` on `:first-letter` never floated.</summary>
    private static string ResolvePseudoValue(LayoutNode host, string property, string value)
    {
        if (!value.Trim().Equals("inherit", StringComparison.OrdinalIgnoreCase)) return value;
        var inherited = host.TryResolveStyle(property, out var ov)
            ? ov : host.Style.GetPropertyValueSafe(property);
        inherited = inherited?.Trim();
        return string.IsNullOrEmpty(inherited) ||
               inherited.Equals("inherit", StringComparison.OrdinalIgnoreCase)
            ? value
            : inherited;
    }

    /// <summary>The image URL when a content value is a single url(...) token (§12.2), else
    /// null. The pseudo-element box carries the fetched bitmap instead of text.</summary>
    private static string? TryParseContentUrl(string value)
    {
        value = value.Trim();
        if (value.Length < 5 || !value.StartsWith("url(", StringComparison.OrdinalIgnoreCase) || !value.EndsWith(")"))
            return null;
        var inner = value[4..^1].Trim();
        if ((inner.StartsWith('"') && inner.EndsWith('"') && inner.Length >= 2) ||
            (inner.StartsWith('\'') && inner.EndsWith('\'') && inner.Length >= 2))
            inner = inner[1..^1];
        return inner.Length > 0 ? inner : null;
    }

    /// <summary>§12.2: whether a 'content' value generates no box. A css-wide keyword is one of
    /// them: 'initial' is 'normal', and 'inherit' takes the element's own computed value, which is
    /// always 'normal' ("On elements, 'content' always computes to 'normal'") — content-160
    /// painted the word "inherit".</summary>
    private static bool GeneratesNothing(string value) =>
        value.ToLowerInvariant() is "none" or "normal" or "" or "inherit" or "initial" or "unset";

    /// <summary>Parses a CSS content property value, stripping quotes and handling basic values.
    /// Supports concatenated tokens like: "Chapter " counter(section) ". "</summary>
    private static string? ParseContentValue(string value, LayoutNode? node = null, QuoteState? quotes = null)
    {
        quotes ??= new QuoteState(DefaultQuotes, 0);
        value = value.Trim();
        if (GeneratesNothing(value)) return null;

        // 'content: url(...)': the generated box is the image, not text (TryParseContentUrl
        // hands the URL to the pseudo-element creation, which fetches it into node.Image).
        if (TryParseContentUrl(value) is not null) return "";

        // Check if this is a simple single-token value
        // More than one token ('close-quote "x"', '"a" "b"') is a concatenation: tokenize it.
        if (!value.Contains("counter(") && !value.Contains("counters(") && !value.Contains("attr(") &&
            IsSingleContentToken(value))
        {
            // Simple single value. The length check matters: a lone quote character both starts
            // and ends with a quote, and stripping one off each end of it asks for a -1 slice.
            if (value.Length >= 2 &&
                ((value.StartsWith('"') && value.EndsWith('"')) ||
                 (value.StartsWith('\'') && value.EndsWith('\''))))
            {
                var inner = value[1..^1];
                return DecodeCssEscapes(inner);
            }
            if (QuoteKeyword(value) is { } keyword) return quotes.Apply(keyword);
            return value;
        }

        // Simple attr(name) \u2014 the named attribute's value (CSS 2.1 \u00A712.2).
        if (value.StartsWith("attr(", StringComparison.OrdinalIgnoreCase) && value.EndsWith(")") &&
            !value[5..].Contains("attr(") && !value.Contains(' '))
        {
            var attrName = value[5..^1].Trim();
            return node is null ? "" : AttributeValue(node, attrName);
        }

        // Tokenize concatenated content value: "text" counter(name) "more"
        var sb = new System.Text.StringBuilder();
        int i = 0;
        while (i < value.Length)
        {
            if (char.IsWhiteSpace(value[i])) { i++; continue; }

            // Quoted string
            if (value[i] == '"' || value[i] == '\'')
            {
                var quote = value[i];
                int end = value.IndexOf(quote, i + 1);
                if (end < 0) break;
                sb.Append(DecodeCssEscapes(value[(i + 1)..end]));
                i = end + 1;
                continue;
            }

            // counter(name) or counter(name, style)
            if (value[i..].StartsWith("counter("))
            {
                var paren = value.IndexOf(')', i);
                if (paren < 0) break;
                var args = SplitCounterArgs(value[(i + 8)..paren]);
                // §12.2: counter(name) or counter(name, style); "The name must not be 'none',
                // 'inherit' or 'initial'. Such a name causes the declaration to be ignored."
                // §12.4.2: the style is a <'list-style-type'>, so an unknown keyword is invalid
                // and the whole declaration is dropped (content-counters-018's unknowntype).
                if (args.Count is < 1 or > 2 || args[0] is "none" or "inherit" or "initial")
                    return null;
                var counterStyle = args.Count > 1 ? args[1] : "decimal";
                if (!Layout.CssCounterStyles.Known.Contains(counterStyle)) return null;
                var counterVal = 0;
                node?.CounterValues?.TryGetValue(args[0], out counterVal);
                sb.Append(FormatCounter(counterVal, counterStyle));
                i = paren + 1;
                continue;
            }

            // counters(name, separator) or counters(name, separator, style) — joins the whole
            // nested scope stack with the separator (CSS 2.1 §12.4.1, e.g. nested-list "1.2.1").
            if (value[i..].StartsWith("counters("))
            {
                var paren = value.IndexOf(')', i);
                if (paren < 0) break;
                var args = SplitCounterArgs(value[(i + 9)..paren]);
                // §12.2: counters(name, string) or counters(name, string, style) — the string is
                // mandatory, the style is a <'list-style-type'>. An unknown style keyword makes
                // the declaration invalid and ignored (content-counters-018). AngleSharp drops
                // the surrounding quotes of the separator and of a lone empty one, so one
                // argument is read as the empty separator (`counters(c, "")`).
                if (args.Count is < 1 or > 3 || args[0] is "none" or "inherit" or "initial")
                    return null;
                var counterName = args[0];
                var sep = args.Count > 1 ? args[1] : "";
                var style = args.Count > 2 ? args[2] : "decimal";
                if (!Layout.CssCounterStyles.Known.Contains(style)) return null;
                if (node?.CounterStacks != null && node.CounterStacks.TryGetValue(counterName, out var stack))
                    sb.Append(string.Join(sep, stack.Select(v => FormatCounter(v, style))));
                else
                {
                    var counterVal = 0;
                    node?.CounterValues?.TryGetValue(counterName, out counterVal);
                    sb.Append(FormatCounter(counterVal, style));
                }
                i = paren + 1;
                continue;
            }

            // attr(name) \u2014 the named attribute's value
            if (value[i..].StartsWith("attr(", StringComparison.OrdinalIgnoreCase))
            {
                var paren = value.IndexOf(')', i);
                if (paren < 0) break;
                var attrName = value[(i + 5)..paren].Trim();
                if (node is not null) sb.Append(AttributeValue(node, attrName));
                i = paren + 1;
                continue;
            }

            // open-quote / close-quote / no-open-quote / no-close-quote (§12.3.2)
            var quoteWord = QuoteKeywords.FirstOrDefault(k => string.CompareOrdinal(value, i, k, 0, k.Length) == 0 &&
                (i + k.Length == value.Length || char.IsWhiteSpace(value[i + k.Length])));
            if (quoteWord is not null) { sb.Append(quotes.Apply(quoteWord)); i += quoteWord.Length; continue; }

            // Skip unknown token until whitespace
            while (i < value.Length && !char.IsWhiteSpace(value[i])) i++;
        }

        return sb.Length > 0 ? sb.ToString() : null;
    }

    /// <summary>One item of a 'content' value after tokenization: a text run (the concatenated
    /// result of strings, counters, attr() and quotes) or a <c>url()</c> token, which §12.2
    /// makes a replaced inline box in its own right.</summary>
    private readonly record struct ContentRun(bool IsImage, string Text);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<LayoutNode, string> s_counterBullets = new();

    /// <summary>§12.4/§12.6.2 (ruling 18, batch 7): a generated box whose whole content is one
    /// <c>counter(name, square)</c> shows the counter as the list marker's square figure, not
    /// the font's smaller U+25AA glyph: the box keeps the glyph's width in its line and the
    /// painter draws the figure over it, so <c>counter(c, square)</c> and
    /// <c>list-style-type: square</c> look the same (content-counter-004). Only 'square': the
    /// 'disc' and 'circle' counters' references are the literal U+2022/U+25E6 glyphs
    /// (content-counter-002/003, content-006/007). A literal bullet in a string stays a glyph.</summary>
    private static void MarkCounterBullet(LayoutNode pseudoNode, string content)
    {
        s_counterBullets.Remove(pseudoNode);
        var m = System.Text.RegularExpressions.Regex.Match(content.Trim(),
            @"^counter\(\s*[^,()\s]+\s*,\s*(square)\s*\)$");
        if (m.Success && pseudoNode.Image is null && pseudoNode.Children.Count == 0)
            s_counterBullets.Add(pseudoNode, m.Groups[1].Value);
    }

    /// <summary>The bullet figure ('disc', 'circle' or 'square') a generated box paints in place
    /// of its counter glyph, or null (see <see cref="MarkCounterBullet"/>).</summary>
    internal static string? CounterBulletOf(LayoutNode node) =>
        s_counterBullets.TryGetValue(node, out var style) ? style : null;

    /// <summary>The text a run list renders (image runs contribute nothing).</summary>
    private static string TextOf(List<ContentRun>? runs) =>
        runs is null ? "" : string.Concat(runs.Where(r => !r.IsImage).Select(r => r.Text));

    /// <summary>The pseudo box's own text: empty when the list has a url() run, because the
    /// mixed form puts every run in a child box (text kept on the box too would duplicate it).</summary>
    private static string OwnTextOf(List<ContentRun>? runs) =>
        runs is null || runs.Any(r => r.IsImage) ? "" : TextOf(runs);

    /// <summary>§12.1: "In a :before or :after pseudo-element declaration, non-inherited
    /// properties take their initial values." The generated box borrows the originating
    /// element's style object, so without this reset the host's margin, padding, borders,
    /// background and box size read back as the pseudo's own — a block ::before drew the host
    /// div's green border inside it (before-after-display-types-001) and a 5px host margin
    /// became 44px of replaced image. The pseudo's own declarations are copied afterwards and
    /// overwrite these.</summary>
    private static void ResetGeneratedBoxGeometry(LayoutNode pseudoNode)
    {
        pseudoNode.ResetNonInheritedStyles();
        // §8.5 / §12.1: the generated box borrows its host's style object, but its borders are its
        // own declarations or the initial values ('none', 'medium', the box's own 'color'),
        // never the host's. Suppressing them outright (the old SharedBorderSuppressed flag)
        // also dropped the box's OWN declared border: 'div:before { border-style: solid }'
        // painted no border (before/after-inheritable-002). The resets are unmarked overrides,
        // which the border-width reader honours.
        foreach (var side in new[] { "top", "right", "bottom", "left" })
        {
            pseudoNode.StyleOverrides[$"border-{side}-style"] = "none";
            pseudoNode.StyleOverrides[$"border-{side}-width"] = "medium";
            pseudoNode.StyleOverrides[$"border-{side}-color"] = "currentColor";
        }
        pseudoNode.StyleOverrides["margin"] = "0";
        pseudoNode.StyleOverrides["padding"] = "0";
        // The readers prefer the side longhands, so the shorthand alone leaves the host's
        // margin-top/padding-left in place (the block ::before sat 5px low).
        foreach (var side in new[] { "top", "right", "bottom", "left" })
        {
            pseudoNode.StyleOverrides[$"margin-{side}"] = "0";
            pseudoNode.StyleOverrides[$"padding-{side}"] = "0";
        }
        pseudoNode.StyleOverrides["background-color"] = "transparent";
        pseudoNode.StyleOverrides["background-image"] = "none";
    }

    /// <summary>Tokenizes a §12.2 'content' value into its text and url() runs. "content:
    /// [ &lt;string&gt; | &lt;uri&gt; | &lt;counter&gt; | attr(X) | open-quote | close-quote |
    /// no-open-quote | no-close-quote ]+": a url() between two strings is an inline replaced box
    /// between them, not something to drop (before-after-display-types-001's square).</summary>
    private static List<ContentRun>? ParseContentRuns(string value, LayoutNode? node, QuoteState? quotes)
    {
        quotes ??= new QuoteState(DefaultQuotes, 0);
        value = value.Trim();
        if (GeneratesNothing(value)) return null;
        if (TryParseContentUrl(value) is { } singleUrl) return [new ContentRun(true, singleUrl)];

        // A value that is one token (or one function) already has a single text rendering, and
        // that path is what the rest of the engine (quote depth, attr(), counters) uses.
        if (IsSingleContentToken(value))
        {
            var single = ParseContentValue(value, node, quotes);
            return single is null ? null : [new ContentRun(false, single)];
        }

        var runs = new List<ContentRun>();
        foreach (var token in SplitContentTokens(value))
        {
            if (token.StartsWith("url(", StringComparison.OrdinalIgnoreCase) &&
                TryParseContentUrl(token) is { } url)
                runs.Add(new ContentRun(true, url));
            else if (ParseContentValue(token, node, quotes) is { } text)
                runs.Add(new ContentRun(false, text));
        }
        return runs.Count > 0 ? runs : null;
    }

    /// <summary>Splits a content value on top-level whitespace, keeping quoted strings and
    /// parenthesized functions (counter(), counters(), attr(), url()) in one piece.</summary>
    private static List<string> SplitContentTokens(string value)
    {
        var tokens = new List<string>();
        var depth = 0;
        var start = -1;
        var quote = '\0';
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (quote != '\0')
            {
                if (c == '\\') { i++; continue; }
                if (c == quote) quote = '\0';
                continue;
            }
            if (c is '"' or '\'') { quote = c; if (start < 0) start = i; continue; }
            if (c == '(') { depth++; if (start < 0) start = i; continue; }
            if (c == ')') { depth = Math.Max(0, depth - 1); continue; }
            if (char.IsWhiteSpace(c) && depth == 0)
            {
                if (start >= 0) { tokens.Add(value[start..i]); start = -1; }
                continue;
            }
            if (start < 0) start = i;
        }
        if (start >= 0) tokens.Add(value[start..]);
        return tokens;
    }

    /// <summary>Fills a generated box with its content runs. A lone url() makes the pseudo box
    /// itself replaced (its bitmap is fetched into <see cref="LayoutNode.Image"/>); a mixed
    /// list becomes an inline container of #text and #pseudo-image children, each in the order
    /// the content value gives (§12.2).</summary>
    private static void PopulatePseudoContent(LayoutNode pseudoNode, List<ContentRun>? runs)
    {
        if (runs is null) return;
        var images = 0;
        var text = new System.Text.StringBuilder();
        foreach (var run in runs)
        {
            if (run.IsImage) images++;
            else text.Append(run.Text);
        }

        if (images == 0)
        {
            // The text was put on the box itself at construction (the layout normalizers read
            // LayoutNode.Text for a table/row's own content, e.g. MigrateOwnTextToChild).
            return;
        }
        if (images == 1 && text.Length == 0)
        {
            foreach (var run in runs)
                if (run.IsImage)
                {
                    pseudoNode.Image = ResourceLoader.FetchImage(run.Text, _documentBaseUrl ?? _baseUrl, Session);
                    break;
                }
            return;
        }

        // Mixed text and image tokens: the pseudo box is an inline container.
        foreach (var run in runs)
        {
            if (run.IsImage)
            {
                var imageNode = new LayoutNode(null, "#pseudo-image", "", pseudoNode.Style);
                imageNode.ResetNonInheritedStyles();
                imageNode.StyleOverrides["display"] = "inline";
                imageNode.StyleOverrides["vertical-align"] = "baseline";
                // The box borrows the host's style object, so the host's margin/border/padding
                // would box the generated bitmap (§12.2's replaced <uri> has none of them):
                // a host 'margin: 5px' turned a 32px image into a 44px inline item and pushed
                // the line's baseline down (before-after-display-types-001). Border width is
                // read from the shared style object without honouring overrides (§8.5.3 keeps
                // that for Acid2), so the suppression flag is the channel that reaches it.
                foreach (var side in new[] { "top", "right", "bottom", "left" })
                {
                    imageNode.StyleOverrides[$"margin-{side}"] = "0";
                    imageNode.StyleOverrides[$"padding-{side}"] = "0";
                }
                imageNode.StyleOverrides["margin"] = "0";
                imageNode.StyleOverrides["padding"] = "0";
                imageNode.SharedBorderSuppressed = true;
                imageNode.Image = ResourceLoader.FetchImage(run.Text, _documentBaseUrl ?? _baseUrl, Session);
                imageNode.Parent = pseudoNode;
                pseudoNode.Children.Add(imageNode);
            }
            else if (run.Text.Length > 0)
            {
                var textNode = new LayoutNode(null, "#text", run.Text, pseudoNode.Style);
                textNode.ResetNonInheritedStyles();
                textNode.StyleOverrides["display"] = "inline";
                textNode.StyleOverrides["vertical-align"] = "baseline";
                CopyInheritedStyles(pseudoNode, textNode);
                NormalizeGeneratedWhitespace(textNode);
                textNode.Parent = pseudoNode;
                pseudoNode.Children.Add(textNode);
            }
        }
    }

    /// <summary>Splits counter()/counters() arguments. AngleSharp normalizes
    /// <c>counters(item, ".")</c> to <c>counters(item .)</c> (comma dropped, separator unquoted),
    /// so we split on commas OR whitespace while keeping quoted tokens intact and dropping quotes.</summary>
    private static List<string> SplitCounterArgs(string inner)
    {
        var args = new List<string>();
        var sb = new System.Text.StringBuilder();
        char quote = '\0';
        foreach (var c in inner)
        {
            if (quote != '\0')
            {
                if (c == quote) quote = '\0';
                else sb.Append(c);
            }
            else if (c is '"' or '\'') quote = c;
            else if (c == ',' || char.IsWhiteSpace(c))
            {
                if (sb.Length > 0) { args.Add(sb.ToString()); sb.Clear(); }
            }
            else sb.Append(c);
        }
        if (sb.Length > 0) args.Add(sb.ToString());
        return args;
    }

    private static string FormatCounter(int value, string style) => Layout.CssCounterStyles.Content(value, style);

    /// <summary>Parses "counter-reset: name value name2 value2" or "counter-increment: name value" specs.</summary>
    /// <param name="defaultValue">The value an omitted integer means: 0 for counter-reset,
    /// 1 for counter-increment (an explicit "x 0" increments by zero).</param>
    private static List<(string Name, int Value)> ParseCounterSpec(string spec, int defaultValue)
    {
        var result = new List<(string, int)>();
        var tokens = spec.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int i = 0;
        while (i < tokens.Length)
        {
            if (tokens[i] == "none") break;
            var name = tokens[i];
            int val = defaultValue;
            if (i + 1 < tokens.Length && int.TryParse(tokens[i + 1], out var parsed))
            {
                val = parsed;
                i += 2;
            }
            else
            {
                i++;
            }
            result.Add((name, val));
        }
        return result;
    }

    /// <summary>Decodes CSS unicode escape sequences like \201C into actual characters.</summary>
    private static readonly string[] QuoteKeywords = ["no-open-quote", "no-close-quote", "open-quote", "close-quote"];
    private static readonly List<(string Open, string Close)> DefaultQuotes = [("\u201C", "\u201D"), ("\u2018", "\u2019")];

    private static string? QuoteKeyword(string token) => Array.IndexOf(QuoteKeywords, token) >= 0 ? token : null;

    /// <summary>§12.3.2: open-quote emits the 'quotes' pair for the current depth (the last pair
    /// beyond the list) and nests one level; close-quote un-nests and emits the matching close —
    /// nothing at depth 0; the no- forms change the depth without emitting.</summary>
    private sealed class QuoteState(List<(string Open, string Close)> pairs, int depth)
    {
        public int Depth { get; private set; } = depth;

        public string Apply(string keyword)
        {
            switch (keyword)
            {
                case "open-quote":
                    var open = pairs.Count == 0 ? "" : pairs[Math.Min(Depth, pairs.Count - 1)].Open;
                    Depth++;
                    return open;
                case "no-open-quote":
                    Depth++;
                    return "";
                case "close-quote":
                    if (Depth == 0) return "";
                    Depth--;
                    return pairs.Count == 0 ? "" : pairs[Math.Min(Depth, pairs.Count - 1)].Close;
                default: // no-close-quote
                    if (Depth > 0) Depth--;
                    return "";
            }
        }
    }

    /// <summary>Advances the document's quote depth by a pseudo-element's content (when it is
    /// generated) and returns the depth the content starts at.</summary>
    private static int AdvanceQuoteDepth(LayoutNode node, Dictionary<string, string>? pseudoStyles)
    {
        var start = Current.QuoteDepth;
        if (pseudoStyles is null || !pseudoStyles.TryGetValue("content", out var content) ||
            ResolvePseudoDisplay(node, pseudoStyles).Equals("none", StringComparison.OrdinalIgnoreCase))
            return start;
        var state = new QuoteState(DefaultQuotes, start);
        foreach (var token in ContentTokens(content))
            if (QuoteKeyword(token) is { } keyword) state.Apply(keyword);
        Current.QuoteDepth = state.Depth;
        return start;
    }

    /// <summary>True when a 'content' value is one string or one bare word (no whitespace
    /// outside a string, at most one string).</summary>
    private static bool IsSingleContentToken(string value)
    {
        if (value.Length > 0 && value[0] is '"' or '\'')
        {
            var j = 1;
            while (j < value.Length && value[j] != value[0]) j += value[j] == '\\' ? 2 : 1;
            return j >= value.Length - 1;
        }
        return !value.Any(char.IsWhiteSpace);
    }

    /// <summary>The bare (unquoted, non-function) words of a 'content' value, in order.</summary>
    private static IEnumerable<string> ContentTokens(string value)
    {
        var i = 0;
        while (i < value.Length)
        {
            var c = value[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c is '"' or '\'')
            {
                var j = i + 1;
                while (j < value.Length && value[j] != c) j += value[j] == '\\' ? 2 : 1;
                i = j + 1;
                continue;
            }
            var start = i;
            while (i < value.Length && !char.IsWhiteSpace(value[i]) && value[i] != '(') i++;
            if (i < value.Length && value[i] == '(')
            {
                var close = value.IndexOf(')', i);
                i = close < 0 ? value.Length : close + 1;
                continue;
            }
            yield return value[start..i];
        }
    }

    /// <summary>The 'quotes' pairs in effect for a pseudo-element: its own declaration, else the
    /// value its element computes (inherited). 'none' is no pairs; unset uses the UA's curly quotes.</summary>
    private static List<(string Open, string Close)> QuotePairs(LayoutNode node, Dictionary<string, string> pseudoStyles)
    {
        var raw = pseudoStyles.TryGetValue("quotes", out var own) ? own
            : node.TryResolveStyle("quotes", out var ov) ? ov : node.Style.GetPropertyValueSafe("quotes");
        raw = raw?.Trim() ?? "";
        if (raw.Equals("none", StringComparison.OrdinalIgnoreCase)) return [];
        var strings = new List<string>();
        for (var i = 0; i < raw.Length; i++)
        {
            var q = raw[i];
            if (q is not ('"' or '\'')) continue;
            var j = i + 1;
            var sb = new System.Text.StringBuilder();
            while (j < raw.Length && raw[j] != q)
            {
                if (raw[j] == '\\' && j + 1 < raw.Length) { sb.Append(raw, j, 2); j += 2; continue; }
                sb.Append(raw[j++]);
            }
            strings.Add(DecodeCssEscapes(sb.ToString()));
            i = j;
        }
        if (strings.Count < 2) return DefaultQuotes;
        var pairs = new List<(string, string)>();
        for (var k = 0; k + 1 < strings.Count; k += 2) pairs.Add((strings[k], strings[k + 1]));
        return pairs;
    }

    private static string DecodeCssEscapes(string s)
    {
        if (!s.Contains('\\')) return s;
        var sb = new System.Text.StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '\\' && i + 1 < s.Length)
            {
                // Collect up to 6 hex digits
                int start = i + 1;
                int end = start;
                while (end < s.Length && end - start < 6 && Uri.IsHexDigit(s[end])) end++;
                if (end > start)
                {
                    var codePoint = Convert.ToInt32(s[start..end], 16);
                    sb.Append(char.ConvertFromUtf32(codePoint));
                    i = end - 1;
                    // Skip optional single trailing space after hex escape
                    if (i + 1 < s.Length && s[i + 1] == ' ') i++;
                }
                else
                {
                    // Not a hex escape — literal escaped char
                    sb.Append(s[i + 1]);
                    i++;
                }
            }
            else
            {
                sb.Append(s[i]);
            }
        }
        return sb.ToString();
    }
}

