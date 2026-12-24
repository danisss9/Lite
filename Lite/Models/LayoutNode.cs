using Lite.Scripting.Runtime;
using AngleSharp.Css.Dom;
using Lite.Animation;
using Lite.Extensions;
using Lite.Layout;
using SkiaSharp;

namespace Lite.Models;

/// <summary>A resolved border for one edge of a collapsed-table cell: the §17.6.2.1 winner
/// among the adjoining cell, row/column groups, and the table.</summary>
public readonly record struct EdgeBorder(float Width, BorderStyle Style, SKColor Color);

/// <summary>One line box's edges, relative to its block container's content box (X to the
/// left edge, Y to the top edge): see <see cref="LayoutNode.FirstLineEdges"/>.</summary>
public readonly record struct LineEdges(float BandLeft, float BandRight, float ContentLeft, float ContentRight,
    float Top, float Height, float Baseline, float BoxTop);

/// <summary>A style rule naming a dynamic pseudo-class (:hover, :active, :focus) that could
/// apply to <paramref name="Element"/>: its selector is kept whole and re-matched against the
/// live interaction state at style resolution (CSS 2.1 §5.11.3), so the state may sit on any
/// compound — <c>textarea:focus + span</c> styles the span while the textarea has focus.
/// <paramref name="Style"/>, <paramref name="Specificity"/>, <paramref name="Order"/> and
/// <paramref name="Origin"/> place it in the §6.4.1 cascade: the parser drops declarations a
/// static rule outranks, and the live merge applies the rest in cascade order, except what the
/// style attribute, which scripts change, outranks at that time.</summary>
internal sealed record DynamicRule(AngleSharp.Dom.IElement Element, string Selector, Dictionary<string, string> Properties,
    AngleSharp.Css.Dom.ICssStyleDeclaration Style, AngleSharp.Css.Priority Specificity, int Order, int Origin);

/// <summary>A CSS property/value pair that is conditional on a media query.</summary>
public record MediaConditionalStyle(string MediaText, string Property, string Value, string Target);

/// <summary>An event listener entry supporting both capture and bubble phases. <c>Once</c> listeners
/// are removed from the node before they are invoked (DOM §2.9), so re-entrant dispatch can't re-run them.</summary>
public record EventListenerEntry(string EventType, JsValue? Handler, Action? LegacyHandler, bool Capture, bool Once = false);

public class LayoutNode
{
    public Guid NodeKey { get; } = Guid.NewGuid();
    // The DOM node that owns this rendering object. Anonymous boxes and generated content
    // deliberately leave this null and must never be returned by DOM queries.
    internal AngleSharp.Dom.INode? DomNode { get; set; }
    internal DocumentState? DocumentState { get; set; }
    internal DocumentState? OwningDocument => Parent?.OwningDocument ?? DocumentState;
    /// <summary>The element's id. Backed by <see cref="Attributes"/> so parser-built and
    /// JS-mutated ids stay in sync (selector matching reads one source of truth).</summary>
    public string? Id => Attributes.GetValueOrDefault("id");
    public string TagName { get; }
    /// <summary>The tag name exactly as the document language wrote it, when that case is
    /// meaningful (XML documents); null for HTML documents, where case is insignificant.</summary>
    public string? SourceTagName { get; set; }
    /// <summary>Collapsed-table conflict winners per edge ("top"/"right"/"bottom"/"left"),
    /// resolved by TableEngine per CSS 2.1 §17.6.2.1; the painter honours them over the
    /// node's own border properties. Null outside collapsed tables.</summary>
    public Dictionary<string, EdgeBorder>? CollapsedEdgeBorders { get; internal set; }

    /// <summary>In a collapsed table, the vertical borders that come down to this cell's top left
    /// and top right corners from the row above.</summary>
    internal (EdgeBorder? Left, EdgeBorder? Right) CollapsedEdgesAbove { get; set; }

    /// <summary>For a cell in a collapsed table: the outer edges (touching the table's border
    /// box boundary) whose §17.6.2.1 winning border paints in the TABLE's outer band rather
    /// than at the cell's own box edge (border-conflict-element-018/024).</summary>
    public HashSet<string>? CollapsedOuterEdges { get; internal set; }
    /// <summary>Set once BoxEngine has split this node's own text into a leading #text child
    /// (anonymous-table generation §17.2.1); Text is readonly, so the flag keeps the
    /// normalization pass idempotent.</summary>
    internal bool OwnTextMigratedToChild { get; set; }

    /// <summary>A table cell whose every column is removed from the rendering by a collapsed
    /// column/column-group (§17.5.1): the painter skips it entirely. Set by TableEngine's
    /// grid build each pass, so a dynamic visibility change re-evaluates.</summary>
    public bool CollapsedByColumn { get; internal set; }

    /// <summary>A table cell SPANNING a collapsed column: the collapsed x-intervals
    /// (relative to the cell's border-box left) its contents must NOT paint in — the
    /// intersecting slice is clipped (§17.5.1's dynamic-effects rule). The painter clips
    /// the border box against these with Difference. Null when no column collapsed.</summary>
    public IReadOnlyList<(float Start, float End)>? CollapsedColumnClip { get; internal set; }

    /// <summary>A table cell SPANNING a 'visibility: collapse' row: the VISIBLE rows'
    /// y-intervals (relative to the cell's border-box top) its contents must stay in — the
    /// intersecting slice is clipped away (§17.5.1; row-visibility-003). Null when no row
    /// collapsed.</summary>
    public IReadOnlyList<(float Start, float End)>? CollapsedRowClip { get; internal set; }
    public string Text { get; private set; }

    /// <summary>Rewrites the node's own folded text after a DOM mutation (mutation
    /// re-projection), mirroring what a fresh parse of the same markup would produce. This —
    /// not <see cref="TextOverride"/> — is what the anonymous-table fixup migrates and the
    /// painter draws for an element whose content is its own text.</summary>
    internal void SetOwnText(string text) => Text = text;

    /// <summary>K1: reuses a LayoutNode that a live parse-phase script already accessed
    /// (via DocumentState.ForDomNode) when Traverse builds the real render tree. Resets
    /// tree/style/attribute projection fields while preserving object identity, event
    /// listeners, media backend, JS-assigned inline styles, and frame state.</summary>
    internal LayoutNode RebindForTraverse(string? id, string text, ICssStyleDeclaration style, string? href)
    {
        List<KeyValuePair<string, string>>? savedJsInline = null;
        if (JsInlineStyleProps.Count > 0)
        {
            savedJsInline = [];
            foreach (var key in JsInlineStyleProps)
                if (StyleOverrides.TryGetValue(key, out var val))
                    savedJsInline.Add(new KeyValuePair<string, string>(key, val));
        }
        DomNode = null;
        Parent = null;
        Children.Clear();
        StyleOverrides.Clear();
        if (savedJsInline is not null)
            foreach (var kv in savedJsInline)
                StyleOverrides[kv.Key] = kv.Value;
        CascadeAppliedProps.Clear();
        HintAppliedProps.Clear();
        InheritedChannelProps.Clear();
        Attributes.Clear();
        if (!string.IsNullOrEmpty(id)) Attributes["id"] = id;
        if (href is not null) Attributes["href"] = href;
        Text = text;
        TextOverride = null;
        Style = style;
        FirstLetterStyles = null;
        OwnTextMigratedToChild = false;
        TrimmedLeadingSpace = false;
        TrimmedTrailingSpace = false;
        return this;
    }
    public ICssStyleDeclaration Style { get; internal set; }
    /// <summary>The element's href. Backed by <see cref="Attributes"/> (see <see cref="Id"/>).</summary>
    public string? Href => Attributes.GetValueOrDefault("href");
    public LayoutNode? Parent { get; set; }
    public List<LayoutNode> Children { get; } = [];
    public BoxDimensions Box { get; set; }
    public SKBitmap? Image { get; set; }
    /// <summary>For an &lt;iframe&gt;: the nested browsing context (child Page) it hosts. The
    /// iframe is laid out as a replaced box and the child Page is painted clipped into it.</summary>
    internal Page? ChildPage { get; set; }
    /// <summary>K1: the child frame's parse-phase engine while its live scripts are running
    /// inside ParseChildPage (before ChildPage is assigned). Cleared once ChildPage is set.</summary>
    internal Scripting.JsEngine? LiveChildEngine { get; set; }
    /// <summary>The frame element's document facade, cached so document identity survives the
    /// open()/write()/close() stream (HTML §8.5.1: the same Document object persists; its
    /// backing rebinds to the parsed stream). A frame NAVIGATION installs the new document's
    /// facade, replacing the previous identity.</summary>
    internal Scripting.Dom.JsDocument? CachedFrameDocument { get; set; }
    internal long FrameNavigationVersion { get; set; }
    /// <summary>For an &lt;audio&gt;/&lt;video&gt;: the media backend driving its timeline. Created
    /// lazily when the element's media API is first used (or on autoplay).</summary>
    internal Media.IMediaBackend? Media { get; set; }
    public int IntrinsicWidth { get; set; }
    public int IntrinsicHeight { get; set; }
    /// <summary>An &lt;img&gt;'s or &lt;object&gt;'s SVG document, when its resource is a vector image
    /// (<see cref="Image"/> is then null): a replaced element whose intrinsic width, height and
    /// ratio may each be missing (CSS 2.1 §10.3.2), rasterized at its used size when painted.</summary>
    internal Media.SvgImage? Vector { get; set; }
    public string? Alt { get; set; }
    public DomAttributeDictionary Attributes { get; }
    public Dictionary<string, string> StyleOverrides { get; } = [];
    /// <summary>Keys in <see cref="StyleOverrides"/> that were written by the stylesheet
    /// cascade (StyleResolver) rather than inline styles. Cleared and re-stamped on each
    /// re-resolution so class/id changes can retract stale rule-applied values.</summary>
    public HashSet<string> CascadeAppliedProps { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Properties stamped by the HTML presentational-hint pass: retracted before a
    /// hint attribute change re-runs the pass, so bgcolor yellow → green replaces the value.</summary>
    internal HashSet<string> HintAppliedProps { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>StyleOverrides keys explicitly written via JS <c>element.style.*</c>: preserved
    /// across K1 mid-parse/post-parse <see cref="RebindForTraverse"/> passes.</summary>
    public HashSet<string> JsInlineStyleProps { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Keys in <see cref="StyleOverrides"/> whose value was stamped by PARENT
    /// inheritance (StyleResolver.InheritFromParentOverrides / InheritOverrideChannelIntoSubtree)
    /// rather than by the element's own cascade, inline style, script mutation or presentational
    /// hint. When the parent's channel value changes after the child was stamped (a post-order
    /// presentational hint on the parent), the propagation refreshes these stamps; any own writer
    /// — cascade, hint, script — wins and is never overwritten (rulings-batch-13.md §2: the li
    /// kept the UA 'disc' stamp instead of inheriting the ul's hinted 'circle').</summary>
    internal HashSet<string> InheritedChannelProps { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The dynamic pseudo-class rules that can apply to this element, in cascade
    /// order (a later rule's declaration wins); shared by the inline pieces split from it.</summary>
    internal List<DynamicRule>? DynamicRules { get; set; }
    private int _dynamicEpoch = -1;
    private Dictionary<string, string>? _dynamicStyles;

    /// <summary>The declarations of the dynamic rules matching the current interaction state,
    /// recomputed once per <see cref="Interaction.PseudoClassState.Epoch"/>.</summary>
    internal Dictionary<string, string>? DynamicStyles()
    {
        if (!Interaction.PseudoClassState.AnyDynamicRules || Interaction.PseudoClassState.AtRest) return null;
        var epoch = Interaction.PseudoClassState.Epoch;
        if (_dynamicEpoch == epoch) return _dynamicStyles;
        // Marked first: resolving an inherited value reads this node's other properties.
        (_dynamicEpoch, _dynamicStyles) = (epoch, null);
        Dictionary<string, string>? merged = null;
        // §6.2: a value a dynamic rule gives an ancestor is inherited like any other, by the text
        // and the descendants that specify none of their own. A block an inline was broken around
        // (§9.2.1.1) inherits from that inline, not from the box it now sits in.
        if ((SplitFrom ?? Parent)?.DynamicStyles() is { } inherited)
        {
            var from = (SplitFrom ?? Parent)!;
            foreach (var (prop, value) in inherited)
                if (Layout.PropertyTable.IsInherited(prop) && !Layout.StyleResolver.DeclaresOwnValue(this, prop))
                    (merged ??= new(StringComparer.OrdinalIgnoreCase))[prop] =
                        Layout.StyleResolver.ComputedForInheritance(from, prop, value);
        }
        foreach (var rule in DynamicRules ?? [])
        {
            bool matches;
            try { matches = rule.Element.Matches(rule.Selector); }
            catch { matches = false; }
            if (!matches) continue;
            merged ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (prop, value) in Parser.NotInStyleAttribute(rule)) merged[prop] = value;
        }
        _dynamicStyles = merged;
        _dynamicEpoch = epoch;
        return merged;
    }
    /// <summary>on* IDL attribute handlers set as script properties (element.onload = fn).
    /// Values are the stored handler; the registered listener lives in <see cref="EventListeners"/>.</summary>
    public Dictionary<string, JsValue?>? OnProperties { get; set; }
    /// <summary>Styles applied from currently-matching @media rules. Rebuilt on each viewport resize.</summary>
    public Dictionary<string, string> MediaOverrides { get; } = [];
    public Dictionary<string, string> MediaHoverStyles { get; } = [];
    public Dictionary<string, string> MediaFocusStyles { get; } = [];
    public Dictionary<string, string> MediaActiveStyles { get; } = [];
    /// <summary>All media-conditional styles found during parse (used to re-evaluate on resize).</summary>
    public List<MediaConditionalStyle> MediaConditionalStyles { get; } = [];
    public bool IsHovered { get; set; }
    public bool IsFocused { get; set; }
    public bool IsActive { get; set; }
    /// <summary>CSS custom properties (--*) declared on this element, for var() resolution.</summary>
    public Dictionary<string, string> CustomProperties { get; } = [];
    /// <summary>Current interpolated animation/transition values. Highest priority in style resolution.</summary>
    public Dictionary<string, string> AnimationOverrides { get; } = [];
    /// <summary>Parsed `transition` declarations for this element.</summary>
    public List<TransitionSpec> TransitionSpecs { get; } = [];
    /// <summary>Parsed `animation` declarations for this element.</summary>
    public List<AnimationSpec> AnimationSpecs { get; } = [];
    /// <summary>Styles for ::before pseudo-element. Null if no ::before rule matched.</summary>
    public Dictionary<string, string>? BeforeStyles { get; set; }
    /// <summary>Styles for ::after pseudo-element. Null if no ::after rule matched.</summary>
    public Dictionary<string, string>? AfterStyles { get; set; }
    /// <summary>Styles for ::first-letter pseudo-element.</summary>
    public Dictionary<string, string>? FirstLetterStyles { get; set; }
    /// <summary>Styles for ::first-line pseudo-element.</summary>
    public Dictionary<string, string>? FirstLineStyles { get; set; }
    /// <summary>Snapshot of CSS counter values (top of each scope stack) at this node's position
    /// in the tree (for counter() resolution).</summary>
    public Dictionary<string, int>? CounterValues { get; set; }
    /// <summary>Snapshot of the full nested counter scope stacks at this node (for counters(name, sep)).
    /// Each list is outermost-first; the last element is the innermost/current value.</summary>
    public Dictionary<string, List<int>>? CounterStacks { get; set; }
    /// <summary>Per-element scroll state for overflow:scroll/auto elements.</summary>
    public ElementScrollState? ScrollState { get; set; }
    /// <summary>The widest line of a block's own text (a block with text but no child boxes),
    /// set at layout: an unbreakable word wider than the box overflows it (§11.1.1), and no
    /// child box records that width.</summary>
    public float OwnTextWidth { get; set; }

    /// <summary>For a child collapsed by a closed &lt;details&gt;: the display value before it was
    /// hidden (null = not hidden by details; "" = no explicit display to restore).</summary>
    public string? DetailsSavedDisplay { get; set; }
    internal long DetailsToggleVersion { get; set; }

    /// <summary>For a &lt;template&gt; element: the inert <c>#document-fragment</c> holding its parsed
    /// content (exposed to JS as <c>template.content</c>). The content is NOT part of the rendered tree
    /// — the template element itself has no rendered children.</summary>
    public LayoutNode? TemplateContent { get; set; }

    /// <summary>
    /// True for nodes created via document.createElement that have not yet had the
    /// stylesheet cascade applied. <see cref="Lite.Layout.StyleResolver"/> resolves and
    /// clears this when the node is inserted into the live tree. Nodes produced by HTML
    /// parsing (page load or innerHTML) are already fully cascaded and leave this false.
    /// </summary>
    public bool NeedsStyleResolution { get; set; }

    /// <summary>True for an element or text that already has its style and that a script has put in
    /// another place: the rules that match its subtree and the values it inherits may be others
    /// there. <see cref="Lite.Layout.StyleResolver.ApplyTree"/> styles the subtree again once it is in the
    /// document, and clears this.</summary>
    internal bool Moved { get; private set; }

    /// <summary>The rules on the order of siblings that this style was computed with, when it was
    /// computed since the last <see cref="Layout.SiblingStyles"/> pass; the second for its generated boxes.</summary>
    internal Layout.SiblingStyles.Matched? SiblingRules { get; set; }
    internal Layout.SiblingStyles.Matched? SiblingPseudoRules { get; set; }

    internal void MarkMoved() => Moved = !NeedsStyleResolution;

    internal void ClearMoved() => Moved = false;

    /// <summary>
    /// Resolves a CSS property considering pseudo-class state and media overrides.
    /// Priority: :active (media > base) > :focus (media > base) > :hover (media > base) > media overrides > style overrides.
    /// </summary>
    public bool TryResolveStyle(string prop, out string val)
    {
        if (Interaction.PseudoClassState.AtRest) return TryResolveRestingStyle(prop, out val);
        val = null!;
        // Animation/transition overrides have highest priority (live interpolated values)
        if (AnimationOverrides.TryGetValue(prop, out var va)) { val = ResolveVarRefs(va); return true; }
        if (IsActive && MediaActiveStyles.TryGetValue(prop, out var v1m)) { val = ResolveVarRefs(v1m); return true; }
        if (IsFocused && MediaFocusStyles.TryGetValue(prop, out var v2m)) { val = ResolveVarRefs(v2m); return true; }
        if (IsHovered && MediaHoverStyles.TryGetValue(prop, out var v3m)) { val = ResolveVarRefs(v3m); return true; }
        if (DynamicStyles() is { } dynamic && dynamic.TryGetValue(prop, out var vd)) { val = ResolveVarRefs(vd); return true; }
        if (MediaOverrides.TryGetValue(prop, out var v4m)) { val = ResolveVarRefs(v4m); return true; }
        if (StyleOverrides.TryGetValue(prop, out var v4)) { val = ResolveVarRefs(v4); return true; }
        return false;
    }

    /// <summary>The value <see cref="TryResolveStyle"/> gives while nothing is hovered, pressed or
    /// focused: what may be copied onto another box. A :hover value written into a child stays
    /// after the pointer has left (dom-hover-002), and the child inherits the live one anyway
    /// (<see cref="DynamicStyles"/>).</summary>
    internal bool TryResolveRestingStyle(string prop, out string val)
    {
        if (AnimationOverrides.TryGetValue(prop, out var animated)) { val = ResolveVarRefs(animated); return true; }
        if (MediaOverrides.TryGetValue(prop, out var media)) { val = ResolveVarRefs(media); return true; }
        if (StyleOverrides.TryGetValue(prop, out var own)) { val = ResolveVarRefs(own); return true; }
        val = null!;
        return false;
    }

    /// <summary>
    /// Resolves all <c>var(--name)</c> and <c>var(--name, fallback)</c> references in a value
    /// by walking up the ancestor chain. Returns the original string if no var() is present.
    /// </summary>
    private string ResolveVarRefs(string value)
    {
        if (string.IsNullOrEmpty(value) || !value.Contains("var(", StringComparison.OrdinalIgnoreCase))
            return value;

        var sb = new System.Text.StringBuilder();
        int i = 0;

        while (i < value.Length)
        {
            int varIdx = value.IndexOf("var(", i, StringComparison.OrdinalIgnoreCase);
            if (varIdx < 0) { sb.Append(value, i, value.Length - i); break; }

            sb.Append(value, i, varIdx - i);

            int start = varIdx + 4;
            int depth = 1, j = start;
            while (j < value.Length && depth > 0)
            {
                if (value[j] == '(') depth++;
                else if (value[j] == ')') depth--;
                if (depth > 0) j++;
                else break;
            }

            var inner = value[start..j];

            // Split at first top-level comma → name, fallback
            int commaIdx = -1, d = 0;
            for (int k = 0; k < inner.Length; k++)
            {
                if (inner[k] == '(') d++;
                else if (inner[k] == ')') d--;
                else if (inner[k] == ',' && d == 0) { commaIdx = k; break; }
            }

            var name = (commaIdx >= 0 ? inner[..commaIdx] : inner).Trim();
            var fallback = commaIdx >= 0 ? inner[(commaIdx + 1)..].Trim() : null;

            string? resolved = null;
            for (var cur = this; cur != null; cur = cur.Parent)
            {
                if (cur.CustomProperties.TryGetValue(name, out var v)) { resolved = v.Trim(); break; }
            }

            sb.Append(resolved != null ? ResolveVarRefs(resolved) : fallback != null ? ResolveVarRefs(fallback) : "");
            i = j + 1;
        }

        return sb.ToString();
    }

    /// <summary>Forgets the :hover, :focus and :active rules of @media blocks.</summary>
    internal void ClearMediaStateStyles()
    {
        MediaConditionalStyles.RemoveAll(style => style.Target != "override");
        MediaHoverStyles.Clear();
        MediaFocusStyles.Clear();
        MediaActiveStyles.Clear();
    }

    /// <summary>
    /// Re-evaluates all stored media-conditional styles against the given viewport dimensions
    /// and rebuilds the Media* dictionaries. Call this on every viewport resize.
    /// </summary>
    public void ReapplyMediaStyles(int viewportWidth, int viewportHeight)
    {
        // Rules a script makes match later are tested against the same viewport.
        if (Parent is null) Parser.OnViewportResized(OwningDocument, viewportWidth, viewportHeight);
        MediaOverrides.Clear();
        MediaHoverStyles.Clear();
        MediaFocusStyles.Clear();
        MediaActiveStyles.Clear();

        foreach (var ms in MediaConditionalStyles)
        {
            if (!MediaQueryEvaluator.Matches(ms.MediaText, viewportWidth, viewportHeight)) continue;

            var dict = ms.Target switch
            {
                "hover" => MediaHoverStyles,
                "focus" => MediaFocusStyles,
                "active" => MediaActiveStyles,
                _ => MediaOverrides,
            };
            dict[ms.Property] = ms.Value;
        }

        foreach (var child in Children)
            child.ReapplyMediaStyles(viewportWidth, viewportHeight);
    }

    public string? TextOverride { get; set; }
    /// <summary>The kind of 'white-space' this text was last processed under, where a dynamic rule
    /// can change it (<see cref="Parser.RefreshDynamicWhiteSpace"/>).</summary>
    internal string? TextWhiteSpace { get; set; }
    /// <summary>The parser trimmed collapsible white space off the start / end of this leaf's
    /// own text (§16.6.1 assumes a line edge); the parent restores one space where an inline
    /// neighbour continues the line instead.</summary>
    public bool TrimmedLeadingSpace { get; set; }
    public bool TrimmedTrailingSpace { get; set; }
    public string DisplayText => TextOverride ?? Text;
    /// <summary>Set when block-in-inline suppression (BoxEngine.SuppressSharedStyleBorder)
    /// removed a border this box would otherwise inherit from a SHARED style object.
    /// GetBorderWidth honours this flag because it deliberately does not honour StyleOverrides
    /// globally (Acid2 depends on shared-style border reads).</summary>
    public bool SharedBorderSuppressed { get; set; }
    /// <summary>The inline box this node was broken out of (§9.2.1.1 block-in-inline): set on the
    /// inline's pieces and on the blocks hoisted out of it. The original inline leaves the tree,
    /// so the painter follows this to keep a broken link's hit region (href, node key).</summary>
    public LayoutNode? SplitFrom { get; set; }
    /// <summary>Set on a static block hoisted out of a relatively positioned inline (§9.2.1.1):
    /// its 'position: relative' is the inline's, carried over so it paints in the inline's
    /// layer. It has no offsets of its own (its shift is the inline chain's) and it is not the
    /// containing block of its absolutely positioned descendants — the inline is (§10.1).</summary>
    public bool PositionFromSplitInline { get; set; }

    /// <summary>The vertical shift already applied to this box by the self-collapse placement
    /// (BoxEngine's collapsed-margin-chain anchoring) in the CURRENT layout pass. LayoutBlock
    /// resets it when it writes a fresh Box, so repeated layout passes re-anchor correctly.</summary>
    public float CollapseShiftApplied { get; set; }
    public List<EventListenerEntry> EventListeners { get; } = [];
    /// <summary>
    /// Neutralises the NON-INHERITED properties a synthesized box (an anonymous table box, a
    /// generated-content box, a #text child split off an element) would otherwise pick up from
    /// the style object it borrows from its originating element. Such a box shares that object,
    /// so a parent's 'position: absolute' or 'float' would read back as its own and take it out
    /// of flow — an anonymous table inside an abs-pos box was skipped by its own parent's layout
    /// for exactly that reason. Inherited properties (colour, font, text-align, …) are left alone:
    /// a synthesized box is supposed to inherit those.
    /// <para>Only the properties that decide where a box goes and how big it is are reset.
    /// 'background' deliberately is not: an inline box's background is painted by the #text child
    /// that carries its content, so clearing it there would lose the background entirely.</para>
    /// </summary>
    public void ResetNonInheritedStyles()
    {
        foreach (var prop in NonInheritedResets)
            StyleOverrides[prop.Key] = prop.Value;
    }

    private static readonly (string Key, string Value)[] NonInheritedResets =
    [
        ("position", "static"), ("top", "auto"), ("right", "auto"), ("bottom", "auto"), ("left", "auto"),
        ("float", "none"), ("clear", "none"), ("z-index", "auto"), ("overflow", "visible"),
        ("width", "auto"), ("height", "auto"),
        ("min-width", "0"), ("min-height", "0"), ("max-width", "none"), ("max-height", "none"),
    ];

    /// <summary>
    /// The line-box fragments this inline node was broken into, when it produced more than one:
    /// each carries the rect it occupies and the slice of text drawn there. An inline box that
    /// spans several lines has one box per line, so its background and borders paint on each —
    /// with a single Box only the last fragment was painted.
    /// </summary>
    /// <remarks>WordGap is what a justified line added to each of the fragment's spaces (§16.2).</remarks>
    public List<(SKRect Rect, string Text, float WordGap)>? InlineFragments { get; set; }
    /// <summary>Per-line border-box fragments of a boxless inline wrapper (§8.4/§8.6): line
    /// layout assembles them from the wrapper's edge items and content rects — with the side
    /// masks §8.6 prescribes for a box split over lines — and the painter draws their borders.</summary>
    public List<BoxDimensions>? InlineFragmentBoxes { get; set; }

    /// <summary>
    /// Per-line-box band for this text node when floats (CSS 2.1 §9.5) or the first line's
    /// 'text-indent' (§16.1) make the available width vary down the paragraph: each successive
    /// line's left edge, RELATIVE to the content box's left edge, and its width. Layout wraps
    /// against these, and the painter draws each line at content left + X, so both agree even
    /// when the box was measured at a provisional position (an inline-block). Null when every
    /// line has the full width.
    /// </summary>
    public List<(float X, float Width)>? LineBands { get; set; }

    /// <summary>
    /// The edges of this block container's FIRST line box, recorded by inline layout when the
    /// line commits (CSS 2.1 §9.4.2, §9.5, §16.1, §16.2). X values are relative to the content
    /// box's left edge and Y values to its top, so they survive a later vertical translation:
    /// <c>BandLeft</c>/<c>BandRight</c> are the line box's own edges, which the floats of the
    /// formatting context narrow (§9.5) before 'text-indent' and 'text-align' apply;
    /// <c>ContentLeft</c>/<c>ContentRight</c> are the extent of the line's inline content after
    /// the indent and the alignment shift (centred, right or rtl lines); <c>Top</c>,
    /// <c>Height</c> and <c>Baseline</c> place the line box. An 'outside' list marker (§12.5.1)
    /// reads it to sit beside the line box that a float shortened or whose content is not at the
    /// start edge. Null when the container has no inline first line of its own (its first line
    /// is inside a block child, or it has none).
    /// </summary>
    public LineEdges? FirstLineEdges { get; set; }
    /// <summary>§5.12.1: the stand-in that carries this inline text's style on its block's
    /// ::first-line, and how many of its <see cref="InlineFragments"/> are on that line.</summary>
    internal LayoutNode? FirstLineLook { get; set; }
    internal int FirstLineFragments { get; set; }
    /// <summary>Line layout decided what of this node is on a ::first-line, so the painter does not
    /// have to work it out from the tree.</summary>
    internal bool FirstLineKnown { get; set; }
    /// <summary>The node whose style fragment <paramref name="index"/> is drawn in.</summary>
    internal LayoutNode LookOfFragment(int index) => index < FirstLineFragments && FirstLineLook is { } look ? look : this;
    /// <summary>The image of a list item's 'outside' marker (§12.5.1). It stands on the baseline
    /// of the item's first line box, so that line is tall enough to hold it.</summary>
    internal SkiaSharp.SKBitmap? OutsideMarkerImage { get; set; }

    /// <summary>
    /// The element's 'font-size' as a computed length in px (CSS 2.1 §15.7), resolved once by the
    /// Parser against the parent's computed size. Descendants inherit this number, so a relative
    /// unit is never applied twice. Null on nodes the Parser did not build (JS-created elements),
    /// which fall back to resolving the style value.
    /// </summary>
    public float? ComputedFontSize { get; set; }

    /// <summary>CSS 2.1 §15.6 computed 'font-weight' (a number 1-1000), resolved by the Parser:
    /// 'bolder'/'lighter' are relative to the PARENT's computed weight and descendants inherit
    /// the number. Null on nodes the Parser did not build.</summary>
    public int? ComputedFontWeight { get; set; }

    /// <summary>
    /// CSS 2.1 §10.3.7 / §10.6.4 static position: the left/top MARGIN edge of the hypothetical
    /// box this element would have generated if its 'position' were 'static', in absolute layout
    /// coordinates. Recorded by the normal-flow pass (BoxEngine) and by FlexEngine as each
    /// out-of-flow child is passed over, and used by BoxEngine.ResolveAbsoluteBox when the
    /// corresponding offsets are 'auto'.
    /// </summary>
    public float? StaticX { get; set; }
    public float? StaticY { get; set; }

    public LayoutNode(string? id, string tagName, string text, ICssStyleDeclaration style, string? href = null)
    {
        Attributes = new DomAttributeDictionary(this);
        if (!string.IsNullOrEmpty(id)) Attributes["id"] = id;
        TagName = tagName;
        Text = text;
        Style = style;
        if (href is not null) Attributes["href"] = href;
    }

    public void AddChild(LayoutNode child)
    {
        child.Parent = this;
        Children.Add(child);
    }
}
