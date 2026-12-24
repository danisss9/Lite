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
    private static readonly Regex StyleBlockRegex =
        new("<style\\b[^>]*>.*?</style>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex ImportantBang = new("!\\s+important", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    /// <summary>The dynamic pseudo-classes Lite intercepts (hover/focus/active/link/visited),
    /// matched case-insensitively per §4.1.3.</summary>
    private static readonly Regex DynamicPseudoRegex =
        new(":(hover|focus|active|link|visited|lang)\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    /// <summary>The pseudo-elements Lite lifts out of the cascade, matched case-insensitively
    /// per §4.1.3.</summary>
    private static readonly Regex PseudoElementRegex =
        new("::?(before|after|first-letter|first-line)\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    /// <summary>The :lang() pseudo-class (any argument), matched case-insensitively — both the
    /// name and the matched document language are ASCII case-insensitive (§5.11.4).</summary>
    /// <summary>:link, which Lite decides itself before a dynamic rule is kept (every link is
    /// unvisited): stripped from the selector the live state re-matches.</summary>
    private static readonly Regex DynamicStripRegex =
        new(":link\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    /// <summary>The :link and :visited names as a pair: both are decided by Lite's own link
    /// state, so a part kept by that state still has to lose the pseudo-class before
    /// <see cref="IElement.Matches(string)"/> sees it (§5.11.3).</summary>
    private static readonly Regex LinkStateStripRegex =
        new(":(link|visited)\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    /// <summary>The pseudo-classes whose match follows the live interaction state.</summary>
    private static readonly Regex DynamicStateRegex =
        new(":(hover|focus|active)\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    internal static bool IsDynamicSelector(string selector) => DynamicStateRegex.IsMatch(selector);
    private static readonly Regex LangPseudoRegex =
        new(":lang\\s*\\(\\s*[^)]*\\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex XmlDeclarationRegex =
        new(@"^(<\?xml\b[^>]*?)encoding\s*=\s*([""'])([^""']*)\2", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Rewrites the encoding pseudo-attribute of the XML declaration to
    /// <paramref name="appliedCharset"/> — the XML parser's re-decode of the
    /// already-transport-decoded string honors the declaration over its UTF-8 bytes, so an
    /// unaligned label double-decodes every non-ASCII attribute.</summary>
    internal static string AlignXmlDeclarationCharset(string html, string appliedCharset)
    {
        return XmlDeclarationRegex.Replace(html, m =>
            $"{m.Groups[1].Value}encoding={m.Groups[2].Value}{appliedCharset}{m.Groups[2].Value}");
    }

    /// <summary>AngleSharp's declaration parser drops "! important" (bang and keyword separated
    /// by whitespace) outright — a valid CSS 2.1 token sequence the official suite uses heavily —
    /// so the whole declaration silently vanishes and every later rule wins. Normalizing the bang
    /// inside style blocks before the CSSOM is built cannot change any stylesheet's meaning: the
    /// two spellings are the same token sequence in CSS.</summary>
    internal static string NormalizeImportantBangs(string html) =>
        StyleBlockRegex.Replace(html, static match =>
            ImportantBang.Replace(match.Value, "!important", int.MaxValue, match.Value.IndexOf('>') + 1));

    /// <summary>Applies the host's user-agent style sheet controls at parse time: disabling
    /// author influence entirely (a normative conformance point) and selecting the preferred
    /// named set among alternate style sheets. Unselected alternate sheets are skipped from
    /// fetching by the link loop; here every author sheet that is not part of the selected
    /// preference is disabled in the CSSOM, which the cascade and rule collection honor.</summary>
    private static void ApplyUserAgentSheetControls(IDocument document)
    {
        var session = Current.Session;
        if (session is null) return;
        var selectedSet = session.SelectedStyleSheetSet;
        foreach (var sheet in document.StyleSheets)
        {
            if (sheet.OwnerNode is not IElement owner) continue;
            if (owner == Current.UaStyleElement || Current.UserStyleElements.Contains(owner)) continue;
            var title = owner.GetAttribute("title");
            if (selectedSet is { Length: > 0 } && !string.IsNullOrEmpty(title) &&
                !title.Equals(selectedSet, StringComparison.OrdinalIgnoreCase))
            {
                SetStyleSheetSuspended(Current, owner, true);
                continue;
            }
            if (!session.AuthorStylesEnabled) SetStyleSheetSuspended(Current, owner, true);
        }
    }

    /// <summary>Keeps only the !important declarations of a style sheet text (the user sheet's
    /// second tier, which must outrank author !important per CSS 2.1 §6.4.1). Selector blocks
    /// whose declarations all disappear are dropped.</summary>
    internal static string ExtractImportantDeclarations(string css)
    {
        var sb = new StringBuilder();
        var i = 0;
        while (i < css.Length)
        {
            var open = IndexOfSignificant(css, i, '{');
            if (open < 0) break;
            var close = MatchingBrace(css, open);
            if (close < 0) break;
            var closeTrimmed = close;
            while (closeTrimmed > open && char.IsWhiteSpace(css[closeTrimmed - 1])) closeTrimmed--;
            if (css.AsSpan(open + 1, closeTrimmed - open - 1).ToString().TrimEnd().EndsWith("!important", StringComparison.OrdinalIgnoreCase))
            {
                sb.Append(css, i, close - i + 1);
                sb.Append('\n');
            }
            i = close + 1;
        }
        return sb.ToString();
    }

    /// <summary>Writes the UA style sheet and the host's user style sheet into the PARSED
    /// document, before any style resolution, so the cascade has its origins. The injection is
    /// DOM-level (the UA sheet is head's first child, the user sheet's normal half follows it,
    /// the user sheet's !important half is appended after every author sheet) and deliberately
    /// not text-level: splicing the sheets into the fetched source re-anchors leading comments
    /// and whitespace into head on the html5lib tree dumps, and synthesizing &lt;head&gt; when
    /// the input lacks one flips the parser from before-head to after-head — landing every
    /// following element in body. Because the call site is the first step of
    /// ParseOpenedDocument, every sheet is still registered before CollectCssRules, so
    /// document order — UA &lt; user &lt; author, with user !important last (§6.4.1 puts user
    /// !important above author !important) — is exactly the cascade order. Marker attributes
    /// are removed after tracking.</summary>
    private static void InjectOriginSheetsDom(IDocument document)
    {
        var host = document.Head ?? document.DocumentElement;
        if (host is null) return;

        var ua = document.CreateElement("style");
        ua.SetAttribute("data-lite-origin", "ua");
        ua.TextContent = UserAgentStylesheet;
        host.InsertBefore(ua, host.FirstChild);

        if (Current.Session?.UserStyleSheet is { Length: > 0 } userCss)
        {
            var normalized = ImportantBang.Replace(userCss, "!important");
            var user = document.CreateElement("style");
            user.SetAttribute("data-lite-origin", "user");
            user.TextContent = normalized;
            host.InsertBefore(user, ua.NextSibling);

            // The user sheet's !important half must come AFTER every author sheet: §6.4.1 puts
            // user !important above author !important, and document order is what the cascade sees.
            var importantHalf = ExtractImportantDeclarations(normalized);
            if (importantHalf.Length > 0)
            {
                var marked = document.CreateElement("style");
                marked.SetAttribute("data-lite-origin", "user");
                marked.TextContent = importantHalf;
                host.AppendChild(marked);
            }
        }

        // HTML 4.01 §14.6: style sheets the HTTP 'Link' header names come before every sheet of
        // the document itself, and so lose to it in the cascade (§6.4.1; cascade-import-002).
        var firstAuthored = host.ChildNodes.FirstOrDefault(n =>
            n is not IElement e || !e.HasAttribute("data-lite-origin"));
        foreach (var sheet in Current.HeaderStyleSheets)
        {
            if (LoadSheetText(document, sheet.Href, null) is not { } css) continue;
            var linked = document.CreateElement("style");
            linked.SetAttribute("data-lite-origin", "header");
            if (sheet.Media is not null) linked.SetAttribute("media", sheet.Media);
            linked.TextContent = css;
            host.InsertBefore(linked, firstAuthored);
        }
    }

    /// <summary>The injected UA sheet's element and the user sheets' elements — document.styleSheets
    /// must not list them (the CSSOM exposes author sheets only), or scripts mutating cssRules[0]
    /// would target the wrong origin.</summary>
    internal static IElement? UaStyleSheetOwner => Current.UaStyleElement;
    internal static IReadOnlyList<IElement> UserStyleSheetOwners => Current.UserStyleElements;

    /// <summary>The style sheet owned by the given &lt;style&gt;/&lt;link&gt; element, or null.</summary>
    internal static IStyleSheet? SheetFor(IElement? owner)
    {
        if (owner is null) return null;
        var document = owner.Owner ?? Document;
        if (document is null) return null;
        foreach (var sheet in document.StyleSheets)
            if (sheet.OwnerNode == owner) return sheet;
        return null;
    }

    /// <summary>A &lt;style&gt; element's disabled state changed (HTMLStyleElement.disabled), or
    /// a host control toggled: rebuild the collected rule view and refresh the owning document's
    /// frozen snapshot, so the dynamic resolver sees the new rule set. The AngleSharp CSSOM
    /// honors Disabled in its own cascade.</summary>
    /// <summary>Suspends (or resumes) a style sheet's participation in the cascade: the
    /// element's text is parked and replaced by an empty sheet, which both the AngleSharp
    /// cascade and its per-element computed cache observe, then the rule view is refreshed.</summary>
    internal static void SetStyleSheetSuspended(ParseState state, IElement styleElement, bool suspended)
    {
        if (suspended)
        {
            if (!state.SuspendedSheets.Add(styleElement)) return;
            state.SuspendedSheetTexts[styleElement] = styleElement.TextContent;
            state.SuspendedRuleSnapshots[styleElement] = SnapshotSheetRules(styleElement);
            styleElement.TextContent = "";
        }
        else
        {
            if (!state.SuspendedSheets.Remove(styleElement)) return;
            if (state.SuspendedSheetTexts.TryGetValue(styleElement, out var text))
                styleElement.TextContent = text;
            state.SuspendedSheetTexts.Remove(styleElement);
            state.SuspendedRuleSnapshots.Remove(styleElement);
        }
        OnStyleSheetToggled(styleElement);
    }

    /// <summary>Captures a suspended sheet's style rules (selector, properties, importance)
    /// so the recascade can retract exactly the declarations it had contributed.</summary>
    private static List<CssRule> SnapshotSheetRules(IElement styleElement)
    {
        var snapshot = new List<CssRule>();
        if (SheetFor(styleElement) is not ICssStyleSheet sheet) return snapshot;
        CollectSnapshot(sheet.Rules, snapshot);
        return snapshot;
    }

    private static void CollectSnapshot(ICssRuleList rules, List<CssRule> snapshot)
    {
        foreach (var rule in rules)
        {
            if (rule is ICssMediaRule media) { CollectSnapshot(media.Rules, snapshot); continue; }
            if (rule is not ICssStyleRule style || string.IsNullOrEmpty(style.SelectorText)) continue;
            var (props, important) = ParseDeclarations(style.Style.CssText);
            if (props.Count == 0) continue;
            foreach (var sel in SplitSelectorList(style.SelectorText))
            {
                var selector = sel.Trim();
                if (selector.Length == 0) continue;
                snapshot.Add(new CssRule(selector, ComputeSpecificity(selector), 0, props, important, RuleOrigin.Author));
            }
        }
    }

    internal static bool IsStyleSheetSuspended(ParseState state, IElement styleElement) =>
        state.SuspendedSheets.Contains(styleElement);

    internal static void OnStyleSheetToggled(IElement styleElement, DocumentState? owner = null)
    {
        // A script edits its own document's sheets whichever document was parsed last, or none is
        // being parsed any more (background-position-201 edits a rule from its load handler).
        if (owner?.ParserContext is { } context && !ReferenceEquals(context, Current))
        {
            var previous = Current;
            Current = context;
            try { OnStyleSheetToggled(styleElement, owner); }
            finally { Current = previous; }
            return;
        }
        var document = styleElement.Owner ?? Document;
        if (document is null) return;
        CollectCssRules(document);
        var target = owner ?? (Current.Document == document ? Current.Session?.AttachedDocumentState : null);
        target?.RefreshStyleRules([.. CssRules]);
    }

    /// <summary>The rules for later cascades follow the size of the window.</summary>
    internal static void OnViewportResized(DocumentState? owner, int width, int height)
    {
        if (owner is not { ParserContext: { } context } || (context.ViewportWidth, context.ViewportHeight) == (width, height)) return;
        (context.ViewportWidth, context.ViewportHeight) = (width, height);
        if (!context.HasMediaRules || owner.Document is not { } document) return;
        var previous = Current;
        Current = context;
        // A sheet added since then still has to be noticed (RestyleIfSheetsChanged).
        var collected = context.CollectedSheets;
        try
        {
            CollectCssRules(document);
            owner.RefreshStyleRules([.. CssRules]);
        }
        finally
        {
            context.CollectedSheets = collected;
            Current = previous;
        }
    }

    private static List<INode?> SheetOwners(IDocument document) =>
        document.StyleSheets?.Select(s => (INode?)s.OwnerNode).ToList() ?? [];

    /// <summary>§6.4: every sheet of the document takes part in the cascade, also one a script added or
    /// took away after the page loaded (cascade-import-dynamic-control). Checked before each layout,
    /// so that a script's many insertions cost one new cascade.</summary>
    internal static void RestyleIfSheetsChanged(LayoutNode root)
    {
        if (root.DocumentState is not { Document: { } document, ParserContext: { CollectedSheets: { } collected } context } owner ||
            owner.Engine is { LiveParserMode: true } || SheetOwners(document).SequenceEqual(collected)) return;
        var previous = Current;
        Current = context;
        try
        {
            CollectCssRules(document);
            owner.RefreshStyleRules([.. CssRules]);
        }
        finally { Current = previous; }
        StyleResolver.RecascadeSubtree(root);
        RefreshPseudoElementRulesAfterSheetChange(owner);
    }

    /// <summary>Core parse pipeline shared by the top-level load and child (iframe) loads. The
    /// caller must have already set the parse statics (base URL, viewport, cleared script lists)
    /// and opened <paramref name="document"/>. Inlines stylesheets, traverses to a LayoutNode tree,
    /// creates the JS engine, runs scripts, and returns the resulting <see cref="Page"/>.</summary>
    /// <summary>Tells AngleSharp's cascade which origin a UA or user style element's sheet has
    /// (§6.4.1): without it the UA sheet's rules competed on specificity with author rules, so
    /// 'body { margin: 8px }' beat an author '* { margin: 1em }' (background-root-009).</summary>
    private static void MarkCascadeOrigin(IElement styleElement)
    {
        if (ReferenceEquals(styleElement, Current.UaStyleElement))
            AngleSharp.Css.Dom.CascadeOrigin.Mark(styleElement, AngleSharp.Css.Dom.CascadeOrigin.UserAgent);
        else if (Current.UserStyleElements.Contains(styleElement))
            AngleSharp.Css.Dom.CascadeOrigin.Mark(styleElement, AngleSharp.Css.Dom.CascadeOrigin.User);
    }

    /// <summary>
    /// Fetches a stylesheet and decodes its bytes per CSS 2.1 §4.4, in the spec's priority order:
    /// a byte-order mark, then an <c>@charset</c> rule at the very start of the sheet, then the
    /// HTTP <c>Content-Type</c> charset, then UTF-8. Decoding everything as UTF-8 (what
    /// GetStringAsync does without a charset) both mangles a sheet in another encoding and leaves
    /// a U+FEFF at the front of one that carries a BOM — which silently breaks its first selector.
    /// </summary>
    private static string FetchCssText(string url, string? linkCharset, string? referrerCharset,
        out string usedCharset)
    {
        // RFC 2397 data: URIs (e.g. @import url(data:text/css,...)) are decoded locally.
        if (DataUri.IsDataUri(url))
        {
            if (DataUri.TryDecodeBytes(url, out var dataBytes, out _))
                return DecodeCss(dataBytes, null, linkCharset, referrerCharset, out usedCharset);
            usedCharset = "utf-8";
            return string.Empty;
        }
        using var response = Session.Client.GetAsync(url).Result;
        response.EnsureSuccessStatusCode();
        // CSS 2.1 §3.1 / RFC 2318 / HTML §4.6.6.16: in standards mode, an external stylesheet
        // served with a non-text/css MIME type (such as text/plain) must be ignored
        // (content-type-000, content-type-001).
        if (!IsAcceptableCssContentType(response.Content.Headers.ContentType?.MediaType))
        {
            usedCharset = "utf-8";
            return string.Empty;
        }
        var bytes = response.Content.ReadAsByteArrayAsync().Result;
        return DecodeCss(bytes, response.Content.Headers.ContentType?.CharSet,
                         linkCharset, referrerCharset, out usedCharset);
    }

    /// <summary>True when an HTTP response's MIME type permits interpreting the body as a CSS
    /// stylesheet (CSS 2.1 §3.1: <c>text/css</c>, or absent when no Content-Type was sent).</summary>
    internal static bool IsAcceptableCssContentType(string? mediaType) =>
        string.IsNullOrWhiteSpace(mediaType) ||
        mediaType.Trim().Equals("text/css", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Recursively inlines leading <c>@import</c> rules per CSS 2.1 §6.3 ("CSS 2.1 user agents
    /// must ignore any @import rule that occurs inside a block or after any non-ignored statement
    /// other than an @charset or an @import rule") and §4.2 (open strings, <c>url(</c> tokens and
    /// statements are closed at EOF). Non-leading <c>@import</c> rules are left untouched so the
    /// CSS parser ignores or absorbs them as part of surrounding malformed syntax (at-import-001,
    /// at-import-011, at-rule-006/007, c11-import-000, import-000, eof-005/006, uri-018,
    /// cascade-import-001).
    /// </summary>
    private static string InlineImports(string css, string baseUrl, string? referrerCharset = null, int depth = 0) =>
        InlineImportsCore(css, baseUrl, (resolved, refCharset) =>
        {
            var imported = FetchCssText(resolved, null, refCharset, out var importedCharset);
            return (imported, importedCharset);
        }, referrerCharset, depth);

    /// <summary>Testable core of <see cref="InlineImports"/> with an injectable sheet fetcher.</summary>
    internal static string InlineImportsCore(
        string css,
        string baseUrl,
        Func<string, string?, (string Css, string Charset)?> fetcher,
        string? referrerCharset = null,
        int depth = 0)
    {
        if (depth > 8 || string.IsNullOrEmpty(css) ||
            !css.Contains("@import", StringComparison.OrdinalIgnoreCase))
            return css;

        var sb = new StringBuilder(css.Length);
        var i = 0;
        var expandedAny = false;

        while (i < css.Length)
        {
            SkipImportTrivial(css, ref i);
            var stmtStart = i;
            if (i >= css.Length) break;

            if (css[i] != '@')
            {
                // A rule set: its prelude runs through any ';' up to the '{' of its block (§4.2,
                // at-import-011's '# :unknownpseudo @import ...; .import {...}' is one statement).
                // CSS 2.1 §6.3 ends the @import prologue only at a NON-IGNORED statement, so a
                // rule set the CSS parser drops (invalid selector: at-import-010, at-rule-009)
                // is kept verbatim and the scan goes on.
                SkipStatementTail(css, ref i, semicolonEndsStatement: false);
                if (!IsIgnoredStatement(css, stmtStart, i))
                {
                    sb.Append(css, stmtStart, css.Length - stmtStart);
                    return expandedAny ? sb.ToString() : css;
                }
                sb.Append(css, stmtStart, i - stmtStart);
                sb.Append('\n');
                continue;
            }

            var kwStart = i + 1;
            var kwEnd = kwStart;
            while (kwEnd < css.Length && (AsciiChar.IsLetterOrDigit(css[kwEnd]) || css[kwEnd] == '-'))
                kwEnd++;
            var kw = css.AsSpan(kwStart, kwEnd - kwStart);

            if (kw.Equals("charset", StringComparison.OrdinalIgnoreCase))
            {
                // Skip leading @charset ...; and keep scanning for @import rules.
                i = kwEnd;
                SkipStatementTail(css, ref i);
                continue;
            }

            if (!kw.Equals("import", StringComparison.OrdinalIgnoreCase))
            {
                // Any other VALID at-rule (@media {...}, @page {...}, @font-face, …) ends the
                // @import prologue. An unknown at-rule or a known one that is invalid ('@media;',
                // '@page;') is ignored per §4.2, so it does not (at-import-009, at-rule-008).
                i = kwEnd;
                SkipStatementTail(css, ref i);
                if (!IsIgnoredStatement(css, stmtStart, i))
                {
                    sb.Append(css, stmtStart, css.Length - stmtStart);
                    return expandedAny ? sb.ToString() : css;
                }
                sb.Append(css, stmtStart, i - stmtStart);
                sb.Append('\n');
                continue;
            }

            i = kwEnd;
            SkipImportWhitespaceAndComments(css, ref i);
            if (!TryReadImportTarget(css, ref i, out var importUrl))
            {
                // Malformed @import target — skip to end of statement/block per §4.2.
                SkipStatementTail(css, ref i);
                expandedAny = true;
                continue;
            }

            // Read optional media query list up to top-level ';', '{' or EOF (§4.2).
            var mediaStart = i;
            var hitBlock = false;
            var depthParen = 0;
            var depthBracket = 0;
            while (i < css.Length)
            {
                var c = css[i];
                if (c == '/' && i + 1 < css.Length && css[i + 1] == '*')
                {
                    SkipCssComment(css, ref i);
                    continue;
                }
                if (c == '"' || c == '\'')
                {
                    TryReadCssString(css, ref i, out _);
                    continue;
                }
                if (c == '(') { depthParen++; i++; continue; }
                if (c == ')' && depthParen > 0) { depthParen--; i++; continue; }
                if (c == '[') { depthBracket++; i++; continue; }
                if (c == ']' && depthBracket > 0) { depthBracket--; i++; continue; }
                if (depthParen == 0 && depthBracket == 0)
                {
                    if (c == ';') break;
                    if (c == '{') { hitBlock = true; break; }
                }
                i++;
            }

            var media = css[mediaStart..i].Trim();
            if (hitBlock)
            {
                // @import with a { ... } block is invalid (§4.2); skip through matching '}'.
                SkipBalancedBlock(css, ref i);
                expandedAny = true;
                continue;
            }
            if (i < css.Length && css[i] == ';') i++;

            expandedAny = true;
            var resolved = Lite.Network.UrlUtils.Resolve(importUrl, baseUrl);
            if (resolved is null) continue;
            try
            {
                var fetched = fetcher(resolved, referrerCharset);
                if (fetched is null) continue;
                var (imported, importedCharset) = fetched.Value;
                imported = RebaseUrls(CloseOpenConstructs(
                    InlineImportsCore(imported, resolved, fetcher, importedCharset, depth + 1)), resolved);
                if (string.IsNullOrEmpty(media))
                {
                    sb.Append(imported);
                    sb.Append('\n');
                }
                else
                {
                    sb.Append("@media ");
                    sb.Append(media);
                    sb.Append(" {\n");
                    sb.Append(imported);
                    sb.Append("\n}\n");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[@import load error] {resolved}: {ex.Message}");
            }
        }

        return expandedAny ? sb.ToString() : css;
    }

    /// <summary>
    /// CSS 2.1 §4.2 "Unexpected end of style sheet": "User agents must close all open constructs
    /// (for example: blocks, parentheses, brackets, rules, strings, and functions) at the end of
    /// the style sheet." An imported sheet is a style sheet of its own (§6.3), so its open
    /// constructs close at ITS end, before the importing sheet's text that follows it in the
    /// inlined source: an open comment, string, unquoted <c>url(</c>, the open pairs, and a
    /// statement whose block never started (a rule set's prelude gets an empty block, an
    /// at-rule's a <c>;</c>). Without this, at-charset-034's imported sheet (UTF-8 bytes behind
    /// a UTF-16BE BOM) decoded to one run of non-ASCII identifier characters with no '{', and
    /// that prelude swallowed the page's own <c>div { color: green }</c> as <c>&lt;run&gt; div</c>.
    /// Returns <paramref name="css"/> unchanged when nothing is open.
    /// </summary>
    internal static string CloseOpenConstructs(string css)
    {
        var closers = new Stack<char>();
        var pending = false;   // a top-level statement has started and not ended
        var atRule = false;    // ...and it is an at-rule, which a top-level ';' ends
        var i = 0;
        string? tail = null;   // the closer of a comment, string or url( open at the end

        while (i < css.Length)
        {
            var c = css[i];
            if (c == '/' && i + 1 < css.Length && css[i + 1] == '*')
            {
                var end = css.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (end < 0) { tail = "*/"; break; }
                i = end + 2;
                continue;
            }
            if (closers.Count == 0 && !pending &&
                (string.CompareOrdinal(css, i, "<!--", 0, 4) == 0 || string.CompareOrdinal(css, i, "-->", 0, 3) == 0))
            {
                i += css[i] == '<' ? 4 : 3;   // CDO/CDC are ignored between statements (§4.1.1)
                continue;
            }
            if (c is ' ' or '\t' or '\r' or '\n' or '\f') { i++; continue; }

            if (closers.Count == 0 && !pending)
            {
                pending = true;
                atRule = c == '@';
            }

            if (c == '"' || c == '\'')
            {
                i++;
                while (i < css.Length && css[i] != c && css[i] is not ('\n' or '\r' or '\f'))
                    i += css[i] == '\\' ? 2 : 1;
                if (i >= css.Length) { tail = c.ToString(); break; }
                if (css[i] == c) i++;   // otherwise a BAD_STRING ends at the newline
                continue;
            }
            if (c == '\\') { i += 2; continue; }
            if ((c == 'u' || c == 'U') && string.Compare(css, i, "url(", 0, 4, StringComparison.OrdinalIgnoreCase) == 0 &&
                (i == 0 || !(char.IsLetterOrDigit(css[i - 1]) || css[i - 1] is '-' or '_' || css[i - 1] > 0x7F)))
            {
                var j = i + 4;
                while (j < css.Length && css[j] is ' ' or '\t' or '\r' or '\n' or '\f') j++;
                if (j < css.Length && css[j] is not ('"' or '\''))
                {
                    while (j < css.Length && css[j] != ')')
                        j += css[j] == '\\' ? 2 : 1;
                    if (j >= css.Length) { tail = ")"; break; }
                    i = j + 1;
                    continue;
                }
            }

            switch (c)
            {
                case '(': closers.Push(')'); break;
                case '[': closers.Push(']'); break;
                case '{': closers.Push('}'); break;
                case ')' or ']' or '}' when closers.Count > 0 && closers.Peek() == c:
                    closers.Pop();
                    if (c == '}' && closers.Count == 0) pending = false;   // the statement's block closed
                    break;
                case ';' when closers.Count == 0 && atRule:
                    pending = false;
                    break;
            }
            i++;
        }

        if (tail is null && closers.Count == 0 && !pending) return css;

        var sb = new StringBuilder(css, css.Length + closers.Count + 4);
        if (tail is not null) sb.Append(tail);
        var blockStarted = false;
        while (closers.Count > 0)
        {
            var closer = closers.Pop();
            sb.Append(closer);
            blockStarted = closer == '}' && closers.Count == 0;
        }
        if (pending && !blockStarted) sb.Append(atRule ? ";" : "{}");
        return sb.ToString();
    }

    private static void SkipImportTrivial(string css, ref int i)
    {
        while (i < css.Length)
        {
            var c = css[i];
            if (c is ' ' or '\t' or '\r' or '\n' or '\f') { i++; continue; }
            if (c == '/' && i + 1 < css.Length && css[i + 1] == '*') { SkipCssComment(css, ref i); continue; }
            if (c == '<' && i + 3 < css.Length && css[i + 1] == '!' && css[i + 2] == '-' && css[i + 3] == '-') { i += 4; continue; }
            if (c == '-' && i + 2 < css.Length && css[i + 1] == '-' && css[i + 2] == '>') { i += 3; continue; }
            break;
        }
    }

    private static void SkipImportWhitespaceAndComments(string css, ref int i)
    {
        while (i < css.Length)
        {
            var c = css[i];
            if (c is ' ' or '\t' or '\r' or '\n' or '\f') { i++; continue; }
            if (c == '/' && i + 1 < css.Length && css[i + 1] == '*') { SkipCssComment(css, ref i); continue; }
            break;
        }
    }

    /// <summary>
    /// CSS 2.1 §4.3.4: "Partial URLs are interpreted relative to the source of the style sheet,
    /// not relative to the document." An external or imported sheet's text is moved into the
    /// document (a &lt;style&gt; element, or inlined at its @import), where the cascade would
    /// resolve its <c>url()</c> values against the document; this rewrites every relative
    /// <c>url(…)</c> token to the absolute URL it has against <paramref name="sheetUrl"/>
    /// first (c64-uri-000: <c>support/css1test64a.css</c>'s <c>url(support/swatch-red.png)</c>
    /// is <c>support/support/swatch-red.png</c>, a green swatch). Comments and strings are
    /// copied verbatim; a fragment-only or malformed <c>url(</c> is left as written.
    /// </summary>
    internal static string RebaseUrls(string css, string sheetUrl)
    {
        if (string.IsNullOrEmpty(css) || string.IsNullOrEmpty(sheetUrl) ||
            css.IndexOf("url(", StringComparison.OrdinalIgnoreCase) < 0)
            return css;
        var sb = new StringBuilder(css.Length + 64);
        var i = 0;
        while (i < css.Length)
        {
            var c = css[i];
            if (c == '/' && i + 1 < css.Length && css[i + 1] == '*')
            {
                var start = i;
                SkipCssComment(css, ref i);
                sb.Append(css, start, i - start);
                continue;
            }
            if (c is '"' or '\'')
            {
                var start = i;
                TryReadCssString(css, ref i, out _);
                if (i <= start) i = start + 1;
                sb.Append(css, start, i - start);
                continue;
            }
            if ((c is 'u' or 'U') && i + 4 <= css.Length &&
                string.Compare(css, i, "url(", 0, 4, StringComparison.OrdinalIgnoreCase) == 0 &&
                (i == 0 || !IsCssNameChar(css[i - 1])) &&
                TryReadUrlToken(css, i + 4, out var value, out var end))
            {
                var resolved = value.Length == 0 || value[0] == '#' || Lite.Network.UrlUtils.IsAbsolute(value)
                    ? null
                    : Lite.Network.UrlUtils.Resolve(value, sheetUrl);
                if (resolved is null) sb.Append(css, i, end - i);
                else
                {
                    sb.Append("url(\"");
                    foreach (var ch in resolved)
                    {
                        if (ch is '"' or '\\') sb.Append('\\').Append(ch);
                        else if (ch is '\n' or '\r' or '\f') sb.Append("\\a ");
                        else sb.Append(ch);
                    }
                    sb.Append("\")");
                }
                i = end;
                continue;
            }
            sb.Append(c);
            i++;
        }
        return sb.ToString();
    }

    private static bool IsCssNameChar(char c) =>
        AsciiChar.IsLetterOrDigit(c) || c is '-' or '_' or '\\' || c > 0x7F;

    /// <summary>Reads the rest of a <c>url(</c> token starting just after the parenthesis:
    /// a quoted string or an unquoted URL, optional whitespace, then <c>)</c> (§4.1.1, §4.3.4).
    /// <paramref name="end"/> is the index just past the closing parenthesis.</summary>
    private static bool TryReadUrlToken(string css, int i, out string value, out int end)
    {
        value = string.Empty;
        end = i;
        static void SkipWs(string s, ref int k)
        {
            while (k < s.Length && s[k] is ' ' or '\t' or '\r' or '\n' or '\f') k++;
        }
        SkipWs(css, ref i);
        if (i < css.Length && css[i] is '"' or '\'')
        {
            if (!TryReadCssString(css, ref i, out value)) return false;
        }
        else
        {
            var sb = new StringBuilder();
            while (i < css.Length && css[i] != ')')
            {
                var c = css[i];
                if (c is ' ' or '\t' or '\r' or '\n' or '\f') break;
                if (c is '"' or '\'' or '(') return false;
                if (c == '\\')
                {
                    if (!TryAppendCssEscape(css, ref i, sb, allowEscapedNewline: false)) return false;
                    continue;
                }
                sb.Append(c);
                i++;
            }
            value = sb.ToString();
        }
        SkipWs(css, ref i);
        if (i >= css.Length || css[i] != ')') return false;
        end = i + 1;
        return true;
    }

    private static void SkipCssComment(string css, ref int i)
    {
        i += 2;
        while (i < css.Length)
        {
            if (css[i] == '*' && i + 1 < css.Length && css[i + 1] == '/') { i += 2; return; }
            i++;
        }
    }

    /// <summary>
    /// True when the CSS parser drops the statement <c>css[start..end]</c> entirely: an unknown
    /// or malformed at-rule, or a rule set whose selector is invalid. Such a statement is
    /// "ignored" in the sense of CSS 2.1 §6.3 and does not end the @import prologue. The
    /// decision is the parser's own (the same AngleSharp.Css fork that later reads the sheet),
    /// so the prologue and the cascade agree on what was ignored.
    /// </summary>
    private static bool IsIgnoredStatement(string css, int start, int end)
    {
        var statement = css[start..end];
        try
        {
            // A rule set with an invalid selector survives in the sheet with a null Selector
            // (the builder keeps it, the cascade never matches it), so it counts as ignored.
            foreach (var rule in new AngleSharp.Css.Parser.CssParser().ParseStyleSheet(statement).Rules)
                if (rule is not ICssStyleRule { Selector: null })
                    return false;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void SkipStatementTail(string css, ref int i, bool semicolonEndsStatement = true)
    {
        var depthParen = 0;
        var depthBracket = 0;
        while (i < css.Length)
        {
            var c = css[i];
            if (c == '/' && i + 1 < css.Length && css[i + 1] == '*') { SkipCssComment(css, ref i); continue; }
            if (c == '"' || c == '\'') { TryReadCssString(css, ref i, out _); continue; }
            if (c == '(') { depthParen++; i++; continue; }
            if (c == ')' && depthParen > 0) { depthParen--; i++; continue; }
            if (c == '[') { depthBracket++; i++; continue; }
            if (c == ']' && depthBracket > 0) { depthBracket--; i++; continue; }
            if (depthParen == 0 && depthBracket == 0)
            {
                if (c == ';' && semicolonEndsStatement) { i++; return; }
                if (c == '{') { SkipBalancedBlock(css, ref i); return; }
            }
            i++;
        }
    }

    private static void SkipBalancedBlock(string css, ref int i)
    {
        if (i >= css.Length || css[i] != '{') return;
        var depth = 0;
        while (i < css.Length)
        {
            var c = css[i];
            if (c == '/' && i + 1 < css.Length && css[i + 1] == '*') { SkipCssComment(css, ref i); continue; }
            if (c == '"' || c == '\'') { TryReadCssString(css, ref i, out _); continue; }
            if (c == '{') { depth++; i++; continue; }
            if (c == '}') { depth--; i++; if (depth == 0) return; continue; }
            i++;
        }
    }

    private static bool TryReadImportTarget(string css, ref int i, out string url)
    {
        url = string.Empty;
        if (i >= css.Length) return false;
        if (css[i] == '"' || css[i] == '\'')
            return TryReadCssString(css, ref i, out url);

        if (css.Length - i >= 4 && css.AsSpan(i, 4).Equals("url(", StringComparison.OrdinalIgnoreCase))
        {
            i += 4;
            SkipImportWhitespaceAndComments(css, ref i);
            if (i >= css.Length) return true; // empty url( closed at EOF
            if (css[i] == '"' || css[i] == '\'')
            {
                if (!TryReadCssString(css, ref i, out url)) return false;
                SkipImportWhitespaceAndComments(css, ref i);
                if (i >= css.Length) return true; // closed at EOF per §4.2
                if (css[i] == ')') { i++; return true; }
                return false;
            }

            // Unquoted CSS URI token (§4.3.4), with backslash escapes (e.g. \( \) in data: URLs).
            var sb = new StringBuilder();
            while (i < css.Length)
            {
                var c = css[i];
                if (c == ')') { i++; url = sb.ToString(); return true; }
                if (c is ' ' or '\t' or '\r' or '\n' or '\f') break;
                if (c == '"' || c == '\'' || c == '(' || c <= 0x1F || c == 0x7F) return false;
                if (c == '\\')
                {
                    if (!TryAppendCssEscape(css, ref i, sb, allowEscapedNewline: false)) return false;
                    continue;
                }
                sb.Append(c);
                i++;
            }
            SkipImportWhitespaceAndComments(css, ref i);
            if (i >= css.Length) { url = sb.ToString(); return true; } // closed at EOF per §4.2
            if (css[i] == ')') { i++; url = sb.ToString(); return true; }
            return false;
        }

        return false;
    }

    private static bool TryReadCssString(string css, ref int i, out string value)
    {
        value = string.Empty;
        if (i >= css.Length) return false;
        var quote = css[i++];
        var sb = new StringBuilder();
        while (i < css.Length)
        {
            var c = css[i];
            if (c == quote) { i++; value = sb.ToString(); return true; }
            if (c is '\n' or '\r' or '\f') return false; // BAD_STRING (§4.2)
            if (c == '\\')
            {
                if (!TryAppendCssEscape(css, ref i, sb, allowEscapedNewline: true)) return false;
                continue;
            }
            sb.Append(c);
            i++;
        }
        // Unclosed string at EOF is closed per CSS 2.1 §4.2.
        value = sb.ToString();
        return true;
    }

    private static bool TryAppendCssEscape(string css, ref int i, StringBuilder sb, bool allowEscapedNewline)
    {
        i++; // skip '\'
        if (i >= css.Length) return true; // trailing backslash at EOF drops backslash
        var c = css[i];
        if (c == '\r')
        {
            if (!allowEscapedNewline) return false;
            i++;
            if (i < css.Length && css[i] == '\n') i++;
            return true;
        }
        if (c is '\n' or '\f')
        {
            if (!allowEscapedNewline) return false;
            i++;
            return true;
        }
        if (Uri.IsHexDigit(c))
        {
            var codePoint = 0;
            var digits = 0;
            while (i < css.Length && digits < 6 && Uri.IsHexDigit(css[i]))
            {
                codePoint = (codePoint << 4) | Uri.FromHex(css[i]);
                i++;
                digits++;
            }
            // CSS 2.1 §4.1.3: a single whitespace character (or CRLF) after a hex escape is consumed.
            if (i < css.Length)
            {
                if (css[i] == '\r') { i++; if (i < css.Length && css[i] == '\n') i++; }
                else if (css[i] is ' ' or '\t' or '\n' or '\f') i++;
            }
            if (codePoint == 0 || codePoint > 0x10FFFF || (codePoint >= 0xD800 && codePoint <= 0xDFFF))
                sb.Append('\uFFFD');
            else
                sb.Append(char.ConvertFromUtf32(codePoint));
            return true;
        }
        sb.Append(c);
        i++;
        return true;
    }

    /// <summary>Decodes stylesheet bytes; see <see cref="FetchCssText"/> for the priority order.
    /// <paramref name="usedCharset"/> receives the encoding actually applied, which becomes the
    /// referrer charset for any sheet this one imports. Exposed for tests.</summary>
    internal static string DecodeCss(byte[] bytes, string? httpCharset, string? linkCharset,
        string? referrerCharset, out string usedCharset)
    {
        usedCharset = "utf-8";

        // 1. BOM sniff (CSS Syntax 3 §3.2 / WHATWG Encoding Decode; batch-7 ruling 26).
        // A UTF-8/UTF-16 BOM overrides the HTTP Content-Type charset (WPT at-charset-001,
        // character-encoding-028, character-encoding-041). UTF-32 BOMs are NOT in the sniffing
        // table — a UTF-32 sheet falls through to the chain below, whose UTF-8 read drops every
        // non-ASCII rule (what the at-charset UTF-32 cases on both suites rely on).
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            // The BOM decides, and an @charset rule the sheet also carries is simply ignored —
            // the detection is done (at-charset-042's "UTF-16BE" declaration loses to the BOM,
            // and its WPT twin pins the applied sheet). The one exception is CSS 2.1 §4.4's
            // "as specified" row: a BOM followed by an @charset naming a NON-Unicode encoding
            // cannot produce a decoded stream that begins with its own @charset rule (the BOM
            // bytes survive as stray characters), so the sheet is ignored (character-encoding-017).
            if (BomConflictsWithNonUnicodeCharset(bytes, 3))
            {
                return string.Empty;
            }

            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        }
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            usedCharset = "utf-16le";
            // The BOM decides (at-charset-043's sheet declares "UTF-8" and at-charset-045's
            // declares "UTF-16BE" — both payloads are UTF-16LE and both must apply).
            if (BomConflictsWithNonUnicodeCharset(bytes, 2))
            {
                return string.Empty;
            }

            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        }
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            usedCharset = "utf-16be";
            if (BomConflictsWithNonUnicodeCharset(bytes, 2))
            {
                return string.Empty;
            }

            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        }

        // 2. The transport charset (HTTP Content-Type charset parameter, CSS Syntax 3 §3.2).
        if (TryGetEncoding(httpCharset) is { } transportEncoding)
        {
            usedCharset = transportEncoding.WebName;
            return transportEncoding.GetString(bytes);
        }

        // A NUL-interleaved @charset pattern (CSS 2.1 §4.4's UTF-16 rows) does NOT match CSS
        // Syntax 3 §3.2's ASCII byte pattern, so no @charset is found: the sheet falls through
        // to the link/referrer/UTF-8 chain below, whose UTF-8 read drops every non-ASCII rule —
        // what the utf-16-named sheets on both suites rely on. (The old branch decoded the
        // pattern's own endianness per the CSS 2.1 table; no case on either suite needs it.)

        // 3. @charset at the very start of the sheet. Its own name has to be readable as ASCII,
        //    which it is in every encoding CSS 2.1 allows here. Per CSS Syntax 3 §3.2 (batch-7
        //    ruling 26), an unknown @charset label is ignored and decoding falls through to the
        //    environment encoding / UTF-8 rather than discarding the sheet (character-encoding-018).
        var probe = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 128));
        if (probe.StartsWith("@charset \"", StringComparison.Ordinal))
        {
            var end = probe.IndexOf("\";", 10, StringComparison.Ordinal);
            if (end > 10 && TryGetEncoding(probe[10..end]) is { } declared)
            {
                usedCharset = declared.WebName;
                return declared.GetString(bytes);
            }
        }

        // 4. Linking metadata, 5. referring sheet/document, 6. UTF-8.
        foreach (var candidate in new[] { linkCharset, referrerCharset })
            if (TryGetEncoding(candidate) is { } enc)
            {
                usedCharset = enc.WebName;
                return enc.GetString(bytes);
            }
        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>CSS 2.1 §4.4: when a BOM is followed by an @charset naming a non-Unicode legacy
    /// encoding, the "as specified" row cannot yield a decoded stream that begins with its own
    /// @charset rule (decoding the BOM bytes in that encoding leaves them as stray characters
    /// in front of it), so the user agent must ignore the style sheet. A Unicode @charset keeps
    /// the modern BOM-wins read (at-charset-042's WPT twin, whose reference needs the applied
    /// sheet).</summary>
    private static bool BomConflictsWithNonUnicodeCharset(byte[] bytes, int bomLength)
    {
        var probe = Encoding.ASCII.GetString(bytes, bomLength, Math.Min(bytes.Length - bomLength, 128));
        if (!probe.StartsWith("@charset \"", StringComparison.Ordinal))
        {
            return false;
        }

        var end = probe.IndexOf("\";", 10, StringComparison.Ordinal);
        if (end <= 10 || TryGetEncoding(probe[10..end]) is not { } declared)
        {
            return false;
        }

        var name = declared.WebName;
        return !name.StartsWith("utf", StringComparison.OrdinalIgnoreCase) &&
               !name.StartsWith("ucs", StringComparison.OrdinalIgnoreCase) &&
               !name.StartsWith("unicode", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Resolves a charset name to an encoding, or null when it is unknown. The legacy
    /// code pages (Shift_JIS, windows-125x, koi8-r, iso-8859-x) are not in .NET's shared framework,
    /// so the CodePages provider is registered once here to make them resolvable.</summary>
    private static Encoding? TryGetEncoding(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        if (!_codePagesRegistered)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            _codePagesRegistered = true;
        }
        // Preserve the supplied label first: .NET recognizes UTF-8 and utf-8, while
        // replacing their hyphen with an underscore causes a first-chance exception on
        // every UTF-8 stylesheet. Some legacy labels need an underscore fallback.
        var label = name.Trim().Trim('"');
        try { return Encoding.GetEncoding(label); }
        catch (ArgumentException) { }
        if (!label.Contains('-')) return null;
        try { return Encoding.GetEncoding(label.Replace('-', '_')); }
        catch (ArgumentException) { return null; }
    }

    private static bool _codePagesRegistered;

    /// <summary>
    /// Rewrites a signed unitless zero (<c>-0</c> / <c>+0</c>) to plain <c>0</c>. Both are valid CSS
    /// numbers and mean exactly zero, but AngleSharp fails to parse them and DROPS the whole
    /// declaration — so <c>border-bottom-width: -0</c> silently becomes "no width specified", which
    /// is indistinguishable from a shorthand that omits the width and would wrongly resolve to the
    /// initial 'medium'. Only a sign directly followed by a lone 0 is touched: the negative
    /// lookahead leaves <c>-0.5</c>, <c>-05</c> and any identifier alone, and <c>-0px</c> is
    /// rewritten to <c>0px</c>, which is the same value.
    /// </summary>
    private static string NormalizeSignedZero(string css) =>
        string.IsNullOrEmpty(css) || (!css.Contains("-0") && !css.Contains("+0"))
            ? css
            : System.Text.RegularExpressions.Regex.Replace(css, @"(?<=[:\s,(])[+-]0(?![\d.])", "0");

    /// <summary>
    /// §4.2 parsing errors: a declaration whose value is illegal for the property is dropped
    /// from the stylesheet text before the CSSOM is built. AngleSharp's declaration map is
    /// last-wins per property with no negative-value checks, so <c>width: 0; width: -1px</c>
    /// would silently shadow the valid declaration with the illegal one (layout then reads
    /// the negative as auto instead of the earlier 0). Only the illegal declaration's own
    /// span is removed; sibling declarations, strings and url() values are left untouched.
    /// </summary>
    private static string DropIllegalDeclarations(string css)
    {
        if (string.IsNullOrEmpty(css) || !css.Contains('-')) return css;
        // Scan a copy with comments and string interiors blanked (same length): comment
        // prose can quote property/value text ('width : 100px ... right : -200px' inside a
        // documentation comment), and a value class that spans it would delete real code.
        var masked = MaskCommentsAndStrings(css);
        var result = css;
        foreach (var prop in NonNegativeProperties)
        {
            var pattern = new System.Text.RegularExpressions.Regex(
                @"(?i)(^|[;{\s])(" + System.Text.RegularExpressions.Regex.Escape(prop) + @")\s*:\s*[^;{}]*");
            for (int search = 0; ;)
            {
                var match = pattern.Match(masked, search);
                if (!match.Success) break;
                var colon = masked.IndexOf(':', match.Groups[2].Index + match.Groups[2].Length);
                if (colon < 0 || colon >= match.Index + match.Length)
                {
                    search = match.Index + match.Groups[1].Length + 1;
                    continue;
                }
                var value = masked.Substring(colon + 1, match.Index + match.Length - (colon + 1));
                if (!ContainsNegativeNumber(value))
                {
                    search = match.Index + match.Length;
                    continue;
                }
                // Remove the whole "prop: value" declaration — including the separator that
                // preceded it so no doubled ';' remains — from both copies (they stay in
                // lockstep), then rescan from the cut point. A '{' before it opens the rule's
                // declaration block and stays: removing it ran the selector on into the next
                // rule's block, so `.five {padding-top: -20px; color: lime}` lost `.five` AND
                // the rule after it (c5506-padn-t-000, §4.2 drops only the declaration).
                var start = match.Groups[1].Length > 0 && match.Groups[1].Value != "{"
                    ? match.Groups[1].Index : match.Groups[2].Index;
                var end = match.Index + match.Length;
                result = result.Remove(start, end - start);
                masked = masked.Remove(start, end - start);
                search = start;
            }
        }
        return result;
    }

    /// <summary>Blanks comment interiors and quoted-string interiors one-for-one (quotes
    /// themselves kept, backslash escapes consumed), so pattern scans over the result see
    /// only real code while every index still addresses the original string.</summary>
    private static string MaskCommentsAndStrings(string css)
    {
        var chars = css.ToCharArray();
        const int Normal = 0, InComment = 1, InDouble = 2, InSingle = 3;
        var state = Normal;
        for (var i = 0; i < chars.Length; i++)
        {
            var c = chars[i];
            switch (state)
            {
                case Normal:
                    if (c == '/' && i + 1 < chars.Length && chars[i + 1] == '*')
                    {
                        chars[i] = ' '; chars[i + 1] = ' '; state = InComment; i++;
                    }
                    else if (c == '"') state = InDouble;
                    else if (c == '\'') state = InSingle;
                    break;
                case InComment:
                    if (c == '*' && i + 1 < chars.Length && chars[i + 1] == '/')
                    {
                        chars[i] = ' '; chars[i + 1] = ' '; state = Normal; i++;
                    }
                    else chars[i] = ' ';
                    break;
                case InDouble:
                case InSingle:
                    var quote = state == InDouble ? '"' : '\'';
                    if (c == '\\')
                    {
                        chars[i] = ' ';
                        if (i + 1 < chars.Length) { chars[i + 1] = ' '; i++; }
                    }
                    else if (c == quote) state = Normal;
                    else chars[i] = ' ';
                    break;
            }
        }
        return new string(chars);
    }

    /// <summary>
    /// Clamps out-of-range rgb()/rgba() components (§4.2.1/§4.2.2: "Values outside the device
    /// gamut should be clipped": percentage components to [0,100], number components to [0,255]).
    /// AngleSharp fails to parse an over-range value and DROPS the whole declaration, so
    /// <c>rgb(101%, 0%, 0%)</c> — which must render exactly like #ff0000 — silently inherited;
    /// the suite's -078 swatch family asserts precisely this clamping.
    /// </summary>
    private static string NormalizeColorRanges(string css)
    {
        if (string.IsNullOrEmpty(css) ||
            !(css.Contains("rgb(", StringComparison.OrdinalIgnoreCase) || css.Contains("rgba(", StringComparison.OrdinalIgnoreCase)))
            return css;

        return System.Text.RegularExpressions.Regex.Replace(css,
            @"rgba?\(([^)]*)\)",
            match =>
            {
                var parts = match.Groups[1].Value.Split(',');
                if (parts.Length < 3) return match.Value;
                var clamped = new string[parts.Length];
                for (var i = 0; i < parts.Length; i++)
                {
                    var part = parts[i].Trim();
                    // Skip the CSS3 alpha comma-form's optional trailing component and anything
                    // that isn't a bare number/percentage (space-separated modern syntax, var()…).
                    var isPercent = part.EndsWith("%", StringComparison.Ordinal);
                    var numeric = isPercent ? part[..^1] : part;
                    if (!float.TryParse(numeric, System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var value))
                    {
                        clamped[i] = parts[i];
                        continue;
                    }
                    var limit = isPercent ? 100f : 255f;
                    var fixedValue = Math.Clamp(value, 0f, limit);
                    clamped[i] = fixedValue == value ? parts[i]
                        : fixedValue.ToString("0.############", System.Globalization.CultureInfo.InvariantCulture)
                          + (isPercent ? "%" : "");
                }
                return $"{match.Value[..match.Value.IndexOf('(')]}({string.Join(", ", clamped)})";
            },
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }

    // CSS properties that AngleSharp.Css doesn't reliably cascade via ComputeCurrentStyle()
    private static readonly string[] s_extraProps =
    [
        "flex-direction", "flex-wrap", "justify-content", "align-items",
        "align-self", "align-content", "flex-grow", "flex-shrink", "flex-basis", "order",
        "row-gap", "column-gap", "gap",
        "flex", "flex-flow",
        "min-width", "max-width", "min-height", "max-height", "visibility",
        "border-radius", "box-shadow", "text-shadow",
        "float", "clear",
        // CSS2 text properties
        "text-transform", "letter-spacing", "word-spacing", "text-indent",
        // CSS2 border style
        "border-style", "border-top-style", "border-right-style", "border-bottom-style", "border-left-style",
        // CSS2 list properties
        "list-style-type", "list-style-position", "list-style",
        // CSS2 outline
        "outline", "outline-width", "outline-style", "outline-color", "outline-offset",
        // CSS2 background image
        "background-image", "background-repeat", "background-position", "background-size",
        // CSS2 table properties
        "border-collapse", "border-spacing", "table-layout", "caption-side", "empty-cells",
        // CSS2 counter properties
        "counter-reset", "counter-increment",
        // CSS3 text overflow
        "text-overflow",
        // CSS3 filter
        "filter"
    ];

    /// <summary>
    /// Iterates all stylesheet rules that match <paramref name="element"/> and copies
    /// flex-related property values into the node's StyleOverrides dictionary.
    /// This works around AngleSharp.Css not cascading these properties through ComputeCurrentStyle().
    /// </summary>
    private static void ExtractMatchedCssProperties(IElement element, LayoutNode node)
    {
        if (element.Owner?.StyleSheets is null) return;

        _ruleOrder = 0;
        _inlineCacheElement = null;
        _staticMatches.Clear();
        _plainMatches.Clear();
        _pendingLinkOverrides.Clear();
        _pendingBackgroundRescues.Clear();
        _pendingAlignContentRescues.Clear();
        foreach (var sheet in element.Owner.StyleSheets.OfType<ICssStyleSheet>())
        {
            ProcessRules(sheet.Rules, element, node, mediaText: null);
        }
        // §6.4.1: origin, then specificity, then source order; the strongest is written last.
        var importantRanks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (rule, entry) in _plainMatches.OrderBy(m => CascadeRank(m.Entry.Origin, false))
                     .ThenBy(m => m.Entry.Specificity).ThenBy(m => m.Entry.Order).ToList())
            ApplyStaticRule(element, node, rule, entry, importantRanks);
        _plainMatches.Clear();
        ApplyRescuedBackgrounds(element, node);
        ApplyRescuedAlignContents(element, node);
        ApplyCascadeToExtractedRules(element, node);

        // Pseudo-element rules were lifted out of the sheets before the cascade ran (see
        // NeutralizePseudoElementRules), so they are applied here in CSS 2.1 §6.4.1/§6.4.3
        // cascade order (origin, !important, specificity, source order).
        ApplyPseudoElementRules(element, node);

        StampOwnInheritOverRelativeLengths(element, node);
        MirrorStartIndent(element, node);
    }

    /// <summary>The UA sheet indents a list, and a definition's description, on the side its lines
    /// start from (HTML §15.3.7: 'padding-inline-start', 'margin-inline-start'); the sheet can only
    /// name the left. Under 'direction: rtl' the indent moves to the right unless another origin
    /// sets that side, which leaves an outside marker the room it needs
    /// (list-style-image-006, list-style-type-018).</summary>
    private static void MirrorStartIndent(IElement element, LayoutNode node)
    {
        var box = node.TagName switch { "UL" or "OL" or "DIR" or "MENU" => "padding", "DD" => "margin", _ => null };
        if (box is null || node.GetDirection() != "rtl") return;
        var inline = InlineDeclarationsOf(element).Style;
        bool Declared(string side) =>
            node.StyleOverrides.ContainsKey($"{box}-{side}") ||
            inline?.GetPropertyValueSafe($"{box}-{side}") is { Length: > 0 } ||
            _staticMatches.Any(m => m.Origin != AngleSharp.Css.Dom.CascadeOrigin.UserAgent &&
                                    m.Style.GetPropertyValueSafe($"{box}-{side}") is { Length: > 0 });
        var (left, right) = (Declared("left"), Declared("right"));
        if (!left) node.StyleOverrides[$"{box}-left"] = "0px";
        if (!right) node.StyleOverrides[$"{box}-right"] = "40px";
    }

    private static readonly Regex s_fontRelativeLength =
        new(@"^[+-]?(\d+(\.\d*)?|\.\d+)(em|ex)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The element's own cascade - origin, !important, specificity, source order and
    /// the style attribute - WITHOUT inheritance (§6.2.1 distinguishes the specified/inherited
    /// value from the computed one). Used where the layout node's raw value could hide an
    /// 'inherit' keyword that AngleSharp already substituted.</summary>
    internal static ICssStyleDeclaration? ComputeExplicitStyleFor(IElement element)
    {
        try
        {
            var window = element.Owner?.DefaultView;
            if (window is null) return null;
            var device = element.Owner!.Context.GetService<IRenderDevice>() ?? new DefaultRenderDevice();
            return window.GetStyleCollection(device).ComputeExplicitStyle(element);
        }
        catch { return null; }
    }

    /// <summary>
    /// CSS 2.1 §6.2.1: 'inherit' takes the parent's COMPUTED value, and an 'em'/'ex' length
    /// computes against the font of the element that declares it (§4.3.2). AngleSharp resolves
    /// the keyword by copying the parent's SPECIFIED declaration into the element's own cascade,
    /// so <c>#child { margin: inherit }</c> under <c>#parent { font-size: 28px; margin: 2em }</c>
    /// reached layout as a bare "2em" that the child's own 40px font then scaled to 80px instead
    /// of 56px (margin-em-inherit-001, padding-em-inherit-001). Once the keyword is replaced it
    /// is indistinguishable from an authored "2em", so the element's own winning declaration is
    /// read here: where it is 'inherit' and the cascade substituted a font-relative length, the
    /// keyword goes to the override channel, which <see cref="StyleResolver"/> resolves against
    /// the parent's computed value (parents first).
    /// </summary>
    private static void StampOwnInheritOverRelativeLengths(IElement element, LayoutNode node)
    {
        List<string>? candidates = null;
        try
        {
            foreach (var property in node.Style)
            {
                if (property.Name is not { Length: > 0 } name || node.StyleOverrides.ContainsKey(name)) continue;
                // Margins, padding and border widths: those are the properties whose 'inherit'
                // StyleResolver re-resolves from the declared channel on every recascade. A
                // stamped 'inherit' on an offset was resolved once, so a later script change to
                // the parent's 'top' never reached the child (dynamic-top-change-002/003 kept a
                // stale position). Border widths join them because AngleSharp substitutes the
                // parent's SPECIFIED font-relative length ('border-width: 1em' becomes '1em' in
                // the child's cascade), which the child's own font then rescales
                // (inherit-computed-002: a 2em-font child read 32px for the parent's 16px).
                if (!(name.StartsWith("margin-", StringComparison.Ordinal) ||
                      name.StartsWith("padding-", StringComparison.Ordinal) ||
                      (name.StartsWith("border-", StringComparison.Ordinal) &&
                       name.EndsWith("-width", StringComparison.Ordinal)))) continue;
                if (s_fontRelativeLength.IsMatch(property.Value?.Trim() ?? "")) (candidates ??= []).Add(name);
            }
        }
        catch { return; }
        if (candidates is null) return;

        // Cheap gate before a second cascade pass: some matching rule or the style attribute
        // must spell 'inherit' for one of the candidates.
        ICssStyleDeclaration? inline = null;
        try { if (element.HasAttribute("style")) inline = element.GetStyle(); }
        catch { inline = null; }
        bool SaysInherit(ICssStyleDeclaration? style, string prop) =>
            style is not null && (string.Equals(style.GetPropertyValueSafe(prop)?.Trim(), "inherit",
                StringComparison.OrdinalIgnoreCase) ||
                (prop.StartsWith("border-", StringComparison.Ordinal) &&
                 prop.EndsWith("-width", StringComparison.Ordinal) &&
                 string.Equals(style.GetPropertyValueSafe("border-width")?.Trim(), "inherit",
                     StringComparison.OrdinalIgnoreCase)));
        if (!candidates.Any(prop => SaysInherit(inline, prop) || _staticMatches.Any(m => SaysInherit(m.Style, prop))))
            return;

        // The element's own cascade (origin, !important, specificity, order and the style
        // attribute), without inheritance: does 'inherit' win there?
        ICssStyleDeclaration? own = ComputeExplicitStyleFor(element);
        if (own is null) return;

        foreach (var prop in candidates)
            if (SaysInherit(own, prop))
                node.StyleOverrides[prop] = "inherit";
    }

    /// <summary>A rule's place in the §6.4.1 cascade: its declarations, the specificity of
    /// the selector (the most specific matching part of a list), its source order across the
    /// document's sheets, and its origin (<see cref="AngleSharp.Css.Dom.CascadeOrigin"/>).</summary>
    private readonly record struct CascadeEntry(ICssStyleDeclaration Style, AngleSharp.Css.Priority Specificity,
        int Order, int Origin);

    /// <summary>A :link (or :lang-only) rule's declarations, waiting for the cascade
    /// post-pass before they reach the override channel.</summary>
    private sealed record PendingOverride(Dictionary<string, string> Properties, CascadeEntry Entry);

    [ThreadStatic] private static int _ruleOrder;
    [ThreadStatic] private static List<CascadeEntry>? _staticMatchList;
    [ThreadStatic] private static List<(ICssStyleRule Rule, CascadeEntry Entry)>? _plainMatchList;
    [ThreadStatic] private static List<PendingOverride>? _pendingLinkOverrideList;
    [ThreadStatic] private static List<(string Value, CascadeEntry Entry)>? _pendingBackgroundRescueList;
    [ThreadStatic] private static List<(string Value, CascadeEntry Entry)>? _pendingAlignContentRescueList;
    private static List<CascadeEntry> _staticMatches => _staticMatchList ??= [];
    private static List<(ICssStyleRule Rule, CascadeEntry Entry)> _plainMatches => _plainMatchList ??= [];
    private static List<PendingOverride> _pendingLinkOverrides => _pendingLinkOverrideList ??= [];
    private static List<(string Value, CascadeEntry Entry)> _pendingBackgroundRescues =>
        _pendingBackgroundRescueList ??= [];
    private static List<(string Value, CascadeEntry Entry)> _pendingAlignContentRescues =>
        _pendingAlignContentRescueList ??= [];

    private static AngleSharp.Css.Priority SpecificityFor(ICssStyleRule rule, IElement element)
    {
        try
        {
            var selector = rule.Selector;
            if (selector is AngleSharp.Css.Dom.IMultiSelector multi)
            {
                // A dynamic part matches only in its state: assume every state holds, so the
                // part the rule would apply through is the one whose specificity counts.
                using (AngleSharp.Dom.DynamicPseudoState.AssumingAll())
                    if (multi.GetMatchingSelector(element) is { } part) return part.Specificity;
            }
            return selector.Specificity;
        }
        catch { return AngleSharp.Css.Priority.Zero; }
    }

    private static int OriginOf(ICssStyleRule rule) => AngleSharp.Css.Dom.CascadeOrigin.Of(rule);

    /// <summary>§6.4.1 precedence of a declaration: normal declarations rank by origin
    /// (default sheet, user agent, user, author); author and then user !important outrank
    /// every normal one.</summary>
    private static int CascadeRank(int origin, bool important) => !important ? origin : origin switch
    {
        AngleSharp.Css.Dom.CascadeOrigin.Author => 4,
        AngleSharp.Css.Dom.CascadeOrigin.User => 5,
        _ => origin,
    };

    /// <summary>Whether declaration <paramref name="a"/> wins over <paramref name="b"/> in the
    /// cascade: rank, then specificity, then source order (§6.4.1 steps 2–4).</summary>
    private static bool Outranks(CascadeEntry a, bool aImportant, CascadeEntry b, bool bImportant)
    {
        var (ra, rb) = (CascadeRank(a.Origin, aImportant), CascadeRank(b.Origin, bImportant));
        if (ra != rb) return ra > rb;
        var bySpecificity = a.Specificity.CompareTo(b.Specificity);
        if (bySpecificity != 0) return bySpecificity > 0;
        return a.Order > b.Order;
    }

    private static bool IsImportant(ICssStyleDeclaration style, string property)
    {
        try { return string.Equals(style.GetPropertyPriority(property), "important", StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    /// <summary>The property names a declaration block sets: its longhands, plus the names its
    /// source text spells (shorthands).</summary>
    private static HashSet<string> DeclaredNames(ICssStyleDeclaration style)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var property in style)
                if (property.Name is { Length: > 0 } name) names.Add(name);
            foreach (var decl in SplitCssDeclarations(style.CssText ?? ""))
                if (decl.IndexOf(':') is var colon and > 0) names.Add(decl[..colon].Trim());
        }
        catch { /* an unreadable block declares nothing */ }
        return names;
    }

    /// <summary>The dynamic (:hover/:active/:focus) and :link/:lang rules leave AngleSharp's
    /// cascade and reach the style through Lite's own channels, which outrank every rule
    /// AngleSharp cascades. So each declaration is checked against the static rules that
    /// match the element: one that loses the §6.4.1 cascade to them is dropped
    /// (c21-pseu-cls-000: 'a:hover { color: red }' loses to the later 'a.test { color: green }'
    /// of equal specificity, so hovering leaves the link green).
    /// The surviving dynamic rules are kept in cascade order for the live merge, which checks
    /// them against the style attribute of that moment (<see cref="NotInStyleAttribute"/>);
    /// the :link/:lang ones are checked against it here.</summary>
    private static void ApplyCascadeToExtractedRules(IElement element, LayoutNode node)
    {
        if (node.DynamicRules is not { Count: > 0 } && _pendingLinkOverrides.Count == 0) return;
        var statics = _staticMatches.Select(entry => (Entry: entry, Names: DeclaredNames(entry.Style))).ToList();
        ICssStyleDeclaration? inline = null;
        try { if (element.HasAttribute("style")) inline = element.GetStyle(); }
        catch { inline = null; }
        var inlineNames = inline is null ? null : DeclaredNames(inline);

        if (node.DynamicRules is { Count: > 0 } rules)
        {
            var kept = new List<DynamicRule>(rules.Count);
            foreach (var rule in rules)
            {
                var entry = new CascadeEntry(rule.Style, rule.Specificity, rule.Order, rule.Origin);
                foreach (var property in rule.Properties.Keys.ToList())
                    if (IsShadowed(property, entry, statics, null, null)) rule.Properties.Remove(property);
                if (rule.Properties.Count > 0) kept.Add(rule);
            }
            kept.Sort((a, b) => a.Specificity.CompareTo(b.Specificity) is var c and not 0 ? c : a.Order.CompareTo(b.Order));
            node.DynamicRules = kept.Count > 0 ? kept : null;
            if (kept.Exists(rule => rule.Properties.ContainsKey("white-space"))) Current.DynamicWhiteSpaceHosts.Add(node);
        }
        foreach (var pending in _pendingLinkOverrides
                     .OrderBy(p => p.Entry.Specificity).ThenBy(p => p.Entry.Order))
            foreach (var (property, value) in pending.Properties)
                if (!IsShadowed(property, pending.Entry, statics, inline, inlineNames))
                    node.StyleOverrides[property] = value;
        _pendingLinkOverrides.Clear();
    }

    /// <summary>The raw value of the rule's own DECLARED <c>background</c> shorthand from its
    /// source text (not AngleSharp's synthesized per-rule shorthand), or null. Both rescue
    /// paths — a shorthand AngleSharp dropped and the declared-text expansion — feed the same
    /// cascade-aware post-pass.</summary>
    private static string? DeclaredBackgroundValue(string cssText)
    {
        if (string.IsNullOrEmpty(cssText)) return null;
        string? value = null;
        foreach (var declaration in SplitCssDeclarations(cssText))
        {
            var colon = declaration.IndexOf(':');
            if (colon <= 0) continue;
            if (!declaration[..colon].Trim().Equals("background", StringComparison.OrdinalIgnoreCase)) continue;
            value = declaration[(colon + 1)..].Trim();
            // The priority is carried by the entry's own declaration (IsImportant at the
            // shadow check), not by the raw value (§4.1.9).
            var bang = value.LastIndexOf('!');
            if (bang >= 0 && value[bang..].TrimEnd().Equals("!important", StringComparison.OrdinalIgnoreCase))
                value = value[..bang].Trim();
        }
        return value;
    }

    private static readonly List<(CascadeEntry Entry, HashSet<string> Names)> s_noStatics = [];

    /// <summary>The declarations of a matching dynamic rule that the element's style attribute, as
    /// scripts have left it, does not outrank.</summary>
    internal static IEnumerable<KeyValuePair<string, string>> NotInStyleAttribute(DynamicRule rule)
    {
        var element = rule.Element;
        if (element.GetAttribute("style") is not { Length: > 0 } text) return rule.Properties;
        // AngleSharp follows the attribute on HTML and SVG elements only.
        var inline = element is AngleSharp.Html.Dom.IHtmlElement or AngleSharp.Svg.Dom.ISvgElement
            ? element.GetStyle() : new AngleSharp.Css.Parser.CssParser().ParseDeclaration(text);
        if (inline is null) return rule.Properties;
        var names = DeclaredNames(inline);
        var entry = new CascadeEntry(rule.Style, rule.Specificity, rule.Order, rule.Origin);
        return rule.Properties.Where(p => !IsShadowed(p.Key, entry, s_noStatics, inline, names));
    }

    /// <summary>The element's style attribute and the property names it declares, cached per
    /// element for the rule loop (null when it has none or it does not parse).</summary>
    private static (ICssStyleDeclaration? Style, HashSet<string>? Names) InlineDeclarationsOf(IElement element)
    {
        if (ReferenceEquals(_inlineCacheElement, element)) return (_inlineCacheStyle, _inlineCacheNames);
        ICssStyleDeclaration? inline = null;
        try { if (element.HasAttribute("style")) inline = element.GetStyle(); }
        catch { inline = null; }
        _inlineCacheElement = element;
        _inlineCacheStyle = inline;
        _inlineCacheNames = inline is null ? null : DeclaredNames(inline);
        return (_inlineCacheStyle, _inlineCacheNames);
    }

    [ThreadStatic] private static IElement? _inlineCacheElement;
    [ThreadStatic] private static ICssStyleDeclaration? _inlineCacheStyle;
    [ThreadStatic] private static HashSet<string>? _inlineCacheNames;

    /// <summary>True when a declaration of <paramref name="property"/> from another matching
    /// rule (or the style attribute) outranks <paramref name="entry"/>: §6.4.1 origin and
    /// !important, then §6.4.3 specificity and source order. A shorthand is shadowed when any
    /// of its longhands is ('background' by a later 'background-color'); its unshadowed
    /// longhands are carried separately.</summary>
    private static bool IsShadowed(string property, CascadeEntry entry,
        List<(CascadeEntry Entry, HashSet<string> Names)> statics,
        ICssStyleDeclaration? inline, HashSet<string>? inlineNames)
    {
        var important = IsImportant(entry.Style, property);
        bool Declares(HashSet<string> names) => names.Contains(property) ||
            names.Any(n => n.StartsWith(property + "-", StringComparison.OrdinalIgnoreCase));
        foreach (var (other, names) in statics)
            if (Declares(names) && Outranks(other, IsImportant(other.Style, property), entry, important))
                return true;
        // The style attribute outranks every normal rule declaration (§6.4.3: specificity
        // 1,0,0,0); an !important rule declaration loses only to an !important attribute one.
        return inline is not null && Declares(inlineNames!) && (!important || IsImportant(inline, property));
    }

    /// <summary>Applies the deferred raw-background rescues in §6.4.1 cascade order
    /// (specificity, then source order), skipping every longhand a higher-ranked matching
    /// rule or the style attribute already declares. The rescuing rule's own expansion is the
    /// recovery path for shorthands AngleSharp dropped, so within the rule the shorthand
    /// still resets its earlier longhands (background-reset-001); across rules the cascade
    /// decides (table-visual-layout-012).</summary>
    private static void ApplyRescuedBackgrounds(IElement element, LayoutNode node)
    {
        if (_pendingBackgroundRescues.Count == 0) return;
        var statics = _staticMatches.Select(entry => (Entry: entry, Names: DeclaredNames(entry.Style))).ToList();
        ICssStyleDeclaration? inline = null;
        try { if (element.HasAttribute("style")) inline = element.GetStyle(); }
        catch { inline = null; }
        var inlineNames = inline is null ? null : DeclaredNames(inline);

        foreach (var (rawBg, entry) in _pendingBackgroundRescues
                     .OrderBy(r => r.Entry.Specificity).ThenBy(r => r.Entry.Order))
        {
            if (SplitBackgroundShorthand(rawBg) is not { } longhands) continue;
            foreach (var (prop, val) in longhands)
            {
                if (IsShadowed(prop, entry, statics, inline, inlineNames)) continue;
                if (val is null) node.StyleOverrides.Remove(prop);
                else node.StyleOverrides[prop] = val;
            }
            // StoreProp's contract: everything this cascade pass wrote is retractable when the
            // element is re-resolved after a class/attribute change (body.before { background:
            // red } → body.after { background: green } must not keep the red).
            node.CascadeAppliedProps.Add("background");
            foreach (var key in node.StyleOverrides.Keys) node.CascadeAppliedProps.Add(key);
        }
        _pendingBackgroundRescues.Clear();
    }

    /// <summary>Applies the deferred raw 'align-content' rescues in §6.4.1 cascade order
    /// (specificity, then source order), skipping one that a higher-ranked matching rule or the
    /// style attribute already declares — the rule the background rescue follows.</summary>
    private static void ApplyRescuedAlignContents(IElement element, LayoutNode node)
    {
        if (_pendingAlignContentRescues.Count == 0) return;
        var statics = _staticMatches.Select(entry => (Entry: entry, Names: DeclaredNames(entry.Style))).ToList();
        ICssStyleDeclaration? inline = null;
        try { if (element.HasAttribute("style")) inline = element.GetStyle(); }
        catch { inline = null; }
        var inlineNames = inline is null ? null : DeclaredNames(inline);

        foreach (var (rawAlign, entry) in _pendingAlignContentRescues
                     .OrderBy(r => r.Entry.Specificity).ThenBy(r => r.Entry.Order))
            if (!IsShadowed("align-content", entry, statics, inline, inlineNames))
                StoreProp(node, "align-content", rawAlign);
        _pendingAlignContentRescues.Clear();
    }

    /// <summary>A style rule of a document's sheets: its place in the source order, the condition
    /// of the @media block around it, and whether a :hover, :active or :focus decides it.</summary>
    internal sealed record SheetRule(ICssStyleRule Rule, int Order, string? MediaText, bool IsDynamic);

    private static List<SheetRule> CollectSheetRules(IDocument document)
    {
        var collected = new List<SheetRule>();
        var order = 0;
        foreach (var sheet in document.StyleSheets.OfType<ICssStyleSheet>())
            Collect(sheet.Rules, null, sheet.OwnerNode is IElement owner && Current.SuspendedSheets.Contains(owner));
        return collected;

        void Collect(ICssRuleList rules, string? mediaText, bool suspended)
        {
            foreach (var rule in rules)
            {
                if (rule is ICssMediaRule media) Collect(media.Rules, media.Media.MediaText, suspended);
                if (rule is not ICssStyleRule style) continue;
                order++;
                if (suspended || style.SelectorText is not { Length: > 0 } selector || PseudoElementRegex.IsMatch(selector)) continue;
                var dynamic = DynamicStateRegex.IsMatch(selector);
                // A :link or :lang rule takes part in the cascade elsewhere.
                if (dynamic || !DynamicPseudoRegex.IsMatch(selector)) collected.Add(new(style, order, mediaText, dynamic));
            }
        }
    }

    /// <summary>§5.11.3: collects again the :hover, :active and :focus rules that can apply to an
    /// element. The parser did it for the page as it was loaded; a script that changes a class, an
    /// attribute or the tree, or creates the element, changes which ones can.</summary>
    internal static void RefreshDynamicRules(LayoutNode node)
    {
        if (node.DomNode is not IElement element || element.Owner is not { } document ||
            node.OwningDocument is not { ParserContext: { } context } owner) return;
        var previous = Current;
        Current = context;
        try
        {
            var rules = owner.SheetRules ??= CollectSheetRules(document);
            var had = node.DynamicRules is not null;
            node.DynamicRules = null;
            node.ClearMediaStateStyles();
            if (node.MediaConditionalStyles.Count > 0) DropUnmatchedMediaStyles(element, node, rules);
            foreach (var (rule, order, mediaText, dynamic) in rules)
            {
                if (!dynamic) continue;
                _ruleOrder = order;
                TryExtractPseudoClassRule(element, node, rule, mediaText);
            }
            if (node.DynamicRules is not null)
            {
                _staticMatches.Clear();
                foreach (var (rule, order, mediaText, dynamic) in rules)
                {
                    if (dynamic || mediaText is not null || !StaticRuleMatches(element, rule.SelectorText)) continue;
                    _staticMatches.Add(new CascadeEntry(rule.Style, SpecificityFor(rule, element), order, OriginOf(rule)));
                }
                _pendingLinkOverrides.Clear();
                ApplyCascadeToExtractedRules(element, node);
            }
            if (had || node.DynamicRules is not null) Interaction.PseudoClassState.Invalidate();
        }
        finally { Current = previous; }
    }

    /// <summary>Takes back what the parser stored for @media rules that no longer match the element.
    /// One that matches only now reaches it through the cascade (<see cref="CssRules"/>).</summary>
    private static void DropUnmatchedMediaStyles(IElement element, LayoutNode node, List<SheetRule> rules)
    {
        var kept = new HashSet<(string, string, string)>();
        foreach (var (rule, _, mediaText, dynamic) in rules)
            if (!dynamic && mediaText is not null && StaticRuleMatches(element, rule.SelectorText))
                foreach (var (prop, value) in MediaDeclarations(rule.Style.CssText, rule.Style))
                    kept.Add((mediaText, prop, value));
        if (node.MediaConditionalStyles.RemoveAll(style => !kept.Contains((style.MediaText, style.Property, style.Value))) == 0) return;
        node.MediaOverrides.Clear();
        foreach (var style in node.MediaConditionalStyles)
            if (MediaQueryEvaluator.Matches(style.MediaText, ViewportWidth, ViewportHeight)) node.MediaOverrides[style.Property] = style.Value;
    }

    /// <summary>
    /// Recursively processes a rule list, descending into @media blocks.
    /// <paramref name="mediaText"/> is non-null when inside a media rule.
    /// </summary>
    private static void ProcessRules(ICssRuleList rules, IElement element, LayoutNode node, string? mediaText)
    {
        foreach (var rule in rules)
        {
            if (rule is ICssMediaRule mediaRule)
            {
                var text = mediaRule.Media.MediaText;
                // Descend into nested rules, passing the media condition down
                ProcessRules(mediaRule.Rules, element, node, text);
                continue;
            }

            if (rule is not ICssStyleRule styleRule) continue;
            _ruleOrder++;

            // Handle ::before / ::after pseudo-element selectors
            if (TryExtractPseudoElementRule(element, node, styleRule))
                continue;

            // Handle pseudo-class selectors (:hover, :focus, :active)
            if (TryExtractPseudoClassRule(element, node, styleRule, mediaText))
                continue;

            var selectorText = styleRule.SelectorText;
            if (string.IsNullOrWhiteSpace(selectorText)) continue;
            if (!StaticRuleMatches(element, selectorText)) continue;

            if (mediaText is null)
            {
                // Recorded for the cascade post-pass in ExtractMatchedCssProperties: it applies the
                // matching rules in cascade order, and a static rule may outrank a dynamic/:link
                // rule's declarations.
                var entry = new CascadeEntry(styleRule.Style, SpecificityFor(styleRule, element), _ruleOrder, OriginOf(styleRule));
                _staticMatches.Add(entry);
                _plainMatches.Add((styleRule, entry));
            }
            else
            {
                // Media-conditional rule — store for deferred evaluation and apply if currently matches
                StoreMediaProps(node, mediaText, styleRule.Style.CssText, styleRule.Style, target: "override");
            }
        }
    }

    private static bool StaticRuleMatches(IElement element, string selectorText)
    {
        // In XML documents type selectors are case-sensitive (§5.2, via §4.1.3's
        // document-language rule): 'DIV' does not match <div> (case-sensitive-007).
        if (Current.IsXmlDocument && !XmlTypeSelectorMatches(element, selectorText)) return false;
        try { return element.Matches(selectorText); }
        catch { return false; } // malformed selector
    }

    /// <summary>Copies the declarations AngleSharp's own cascade does not carry from one matching
    /// rule into the node's override channel. The caller applies the rules from the weakest to
    /// the strongest (§6.4.1): in source order, a later <c>* { border: 1px solid }</c> beat
    /// <c>p { border: none }</c> (html-attribute-010).</summary>
    private static void ApplyStaticRule(IElement element, LayoutNode node, ICssStyleRule styleRule,
        CascadeEntry entry, Dictionary<string, int> importantRanks)
    {
        var style = styleRule.Style;
        // §12.5.1: a 'list-style' declaration that is in error contributes nothing.
        // AngleSharp still reports longhand/initial values for one, so its expansion
        // must not reach the override channel when the rule's own text carries the
        // shorthand; ParseCssTextForListStyle below is authoritative for both the
        // shorthand and any explicit longhands, in declaration order.
        var rawListStyle = ParseCssTextToDict(styleRule.Style.CssText).ContainsKey("list-style");
        // §6.4.3: the style attribute outranks every normal rule declaration. Writing a
        // matched rule's value into the override channel let it beat the attribute,
        // which reaches layout only through AngleSharp's computed style:
        // 'p { float: left }' won over '<p style="float: right">' (c5525-fltwidth-003).
        var (inlineStyle, inlineNames) = InlineDeclarationsOf(element);
        // §6.4.2: a more important declaration already written stays.
        bool Loses(string prop) =>
            (inlineStyle is not null && IsShadowed(prop, entry, s_noStatics, inlineStyle, inlineNames)) ||
            (importantRanks.TryGetValue(prop, out var rank) && CascadeRank(entry.Origin, IsImportant(style, prop)) < rank);
        foreach (var prop in s_extraProps)
        {
            if (rawListStyle && prop is "list-style" or "list-style-type" or "list-style-position")
                continue;
            // With no 'list-style' in the source, AngleSharp's shorthand getter
            // synthesizes one from whatever longhands the rule declares ('list-style:
            // inside' for a lone list-style-position) - treating that as a shorthand
            // would reset the components it did not name. The longhands themselves are
            // already applied below and by ParseCssTextForListStyle.
            if (!rawListStyle && prop is "list-style")
                continue;
            var val = style.GetPropertyValueSafe(prop);
            if (string.IsNullOrEmpty(val) || Loses(prop)) continue;
            StoreProp(node, prop, val);
            if (IsImportant(style, prop)) importantRanks[prop] = CascadeRank(entry.Origin, true);
        }
        ParseCssTextForFlexProps(styleRule.Style.CssText, node, Loses);
        // AngleSharp drops a whole 'align-content' declaration written with a Box
        // Alignment keyword ('align-content: start'): the raw source is the only record.
        // Deferred like the background rescue, so it cannot stomp a more specific rule.
        if (RescuedAlignContentFor(styleRule) is { } rawAc)
            _pendingAlignContentRescues.Add((rawAc, entry));
        // The rule's DECLARED `background` shorthand expands like the rescue below —
        // deferred to the cascade post-pass so the shorthand competes per longhand at
        // the rule's own cascade position instead of stomping a more specific rule's
        // longhand in document order (table-visual-layout-012). 'background-color' is
        // deliberately absent from s_extraProps, so this declared-text pass is the only
        // writer for the shorthand's colour component.
        if (DeclaredBackgroundValue(styleRule.Style.CssText) is { } declaredBg)
            _pendingBackgroundRescues.Add((declaredBg, entry));
        // AngleSharp's list-style shorthand getter drops the position longhand when the
        // source puts it first ('list-style: inside square' loses 'inside'), so the
        // shorthand is re-decomposed from the rule's own text.
        ParseCssTextForListStyle(styleRule.Style.CssText, node);
        // Same rescue as the cascade path: re-apply the shorthand from the source when
        // AngleSharp dropped it. The write is DEFERRED to the cascade post-pass: the
        // rescue expands the whole shorthand, so applying it in document order let a
        // lower-specificity rule's expansion stomp a higher-specificity rule's
        // background-color (table-visual-layout-012: td { background: orange } painted
        // #cell { background-color: blue } orange).
        if (RescuedBackgroundFor(styleRule) is { } rawBg)
            _pendingBackgroundRescues.Add((rawBg, entry));
        if (RescuedListStyleFor(styleRule) is { } rawLs)
            DecomposeListStyle(node, rawLs);
        ExtractTransitionAndAnimation(styleRule.Style.CssText, node);
        if (RescuedTransitionFor(styleRule) is { } rawTrans)
            node.TransitionSpecs.AddRange(ParseTransitionValue(rawTrans));
        if (RescuedAnimationFor(styleRule) is { } rawAnim)
            node.AnimationSpecs.AddRange(ParseAnimationValue(rawAnim));
    }

    /// <summary>The declarations of an @media rule, shorthands the painters do not read expanded.</summary>
    private static Dictionary<string, string> MediaDeclarations(string cssText, ICssStyleDeclaration style)
    {
        var props = new Dictionary<string, string>();

        // Collect via GetPropertyValue for known extra props
        foreach (var prop in s_extraProps)
        {
            var val = style.GetPropertyValueSafe(prop);
            if (!string.IsNullOrEmpty(val))
                props[prop] = val;
        }

        // Also parse CssText to get all properties (display, color, etc.)
        if (!string.IsNullOrEmpty(cssText))
        {
            foreach (var decl in SplitCssDeclarations(cssText))
            {
                var colon = decl.IndexOf(':');
                if (colon < 0) continue;
                var prop = decl[..colon].Trim().ToLowerInvariant();
                var val = decl[(colon + 1)..].Trim().Replace("!important", "").Trim();
                if (!string.IsNullOrEmpty(val))
                    props.TryAdd(prop, val);
            }
        }

        // The paint reads background LONGHANDS, and MediaOverrides are stored as raw property
        // keys — a shorthand inside a media block must decompose exactly like the plain path
        // does (case-sensitive-001: 'BacKgrOUNd: UrL(...)' inside @MeDIa).
        if (props.TryGetValue("background", out var bgShorthand) && SplitBackgroundShorthand(bgShorthand) is { } bgLonghands)
        {
            props.Remove("background");
            foreach (var (prop, val) in bgLonghands)
                if (val is not null) props[prop] = val;
        }

        return props;
    }

    /// <summary>
    /// Stores all properties from a media-conditional style rule on the node.
    /// Each property is saved into MediaConditionalStyles so it can be re-evaluated on resize,
    /// and applied immediately if the media query currently matches.
    /// </summary>
    private static void StoreMediaProps(LayoutNode node, string mediaText, string cssText,
        ICssStyleDeclaration style, string target)
    {
        var props = MediaDeclarations(cssText, style);
        if (props.Count == 0) return;

        var matches = MediaQueryEvaluator.Matches(mediaText, ViewportWidth, ViewportHeight);
        var targetDict = target switch
        {
            "hover" => node.MediaHoverStyles,
            "focus" => node.MediaFocusStyles,
            "active" => node.MediaActiveStyles,
            _ => node.MediaOverrides,
        };

        foreach (var (prop, val) in props)
        {
            // Record for future resize re-evaluation
            node.MediaConditionalStyles.Add(new MediaConditionalStyle(mediaText, prop, val, target));

            // Apply immediately if the query matches at current viewport
            if (matches)
                targetDict[prop] = val;
        }
    }

    private static readonly HashSet<string> s_flexDirectionValues =
        ["row", "row-reverse", "column", "column-reverse"];
    private static readonly HashSet<string> s_flexWrapValues =
        ["nowrap", "wrap", "wrap-reverse"];

    /// <summary>
    /// Stores a property whose value contains <c>var()</c> into StyleOverrides.
    /// Expands common shorthands (padding, margin) into their longhand forms.
    /// </summary>
    private static void StoreVarProp(LayoutNode node, string prop, string val)
    {
        if (prop is "padding" or "margin")
        {
            node.StyleOverrides[$"{prop}-top"] = val;
            node.StyleOverrides[$"{prop}-right"] = val;
            node.StyleOverrides[$"{prop}-bottom"] = val;
            node.StyleOverrides[$"{prop}-left"] = val;
        }
        else if (prop == "gap")
        {
            node.StyleOverrides["row-gap"] = val;
            node.StyleOverrides["column-gap"] = val;
        }
        else
        {
            node.StyleOverrides[prop] = val;
        }
    }

    private static void StoreProp(LayoutNode node, string prop, string val)
    {
        // Everything this cascade pass writes must be retractable when the element is
        // re-resolved after a class/attribute change. A shorthand is stored as its LONGHANDS
        // ('background: green' → background-color), so marking only the shorthand left the
        // longhands behind and a restyled body kept its parse-time background
        // (background-root-101 through -103). Inline styles set later (JsStyle) remove their
        // key from CascadeAppliedProps, so they are never retracted by this marking.
        StorePropCore(node, prop, val);
        node.CascadeAppliedProps.Add(prop);
        foreach (var key in node.StyleOverrides.Keys) node.CascadeAppliedProps.Add(key);
    }

    private static void StorePropCore(LayoutNode node, string prop, string val)
    {
        if (prop == "background")
        {
            ExpandBackgroundShorthand(node, val);
        }
        else if (prop == "gap")
        {
            var parts = val.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            node.StyleOverrides["row-gap"] = parts[0];
            node.StyleOverrides["column-gap"] = parts.Length > 1 ? parts[1] : parts[0];
        }
        else if (prop == "flex")
        {
            // Decompose flex shorthand into flex-grow, flex-shrink, flex-basis
            DecomposeFlexShorthand(node, val);
        }
        else if (prop == "flex-flow")
        {
            // Decompose flex-flow shorthand into flex-direction + flex-wrap
            var parts = val.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            foreach (var p in parts)
            {
                var lower = p.ToLowerInvariant();
                if (s_flexDirectionValues.Contains(lower))
                    node.StyleOverrides["flex-direction"] = lower;
                else if (s_flexWrapValues.Contains(lower))
                    node.StyleOverrides["flex-wrap"] = lower;
            }
        }
        else if (prop == "border-style")
        {
            // Expand shorthand to individual sides
            var parts = val.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 1)
            {
                node.StyleOverrides["border-top-style"] = parts[0];
                node.StyleOverrides["border-right-style"] = parts[0];
                node.StyleOverrides["border-bottom-style"] = parts[0];
                node.StyleOverrides["border-left-style"] = parts[0];
            }
            else if (parts.Length == 2)
            {
                node.StyleOverrides["border-top-style"] = parts[0];
                node.StyleOverrides["border-bottom-style"] = parts[0];
                node.StyleOverrides["border-right-style"] = parts[1];
                node.StyleOverrides["border-left-style"] = parts[1];
            }
            else if (parts.Length == 3)
            {
                node.StyleOverrides["border-top-style"] = parts[0];
                node.StyleOverrides["border-right-style"] = parts[1];
                node.StyleOverrides["border-left-style"] = parts[1];
                node.StyleOverrides["border-bottom-style"] = parts[2];
            }
            else if (parts.Length >= 4)
            {
                node.StyleOverrides["border-top-style"] = parts[0];
                node.StyleOverrides["border-right-style"] = parts[1];
                node.StyleOverrides["border-bottom-style"] = parts[2];
                node.StyleOverrides["border-left-style"] = parts[3];
            }
        }
        else if (prop is "outline" or "outline-style" &&
                 val.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Any(p => p.Equals("hidden", StringComparison.OrdinalIgnoreCase)))
        {
            // §18.4: 'outline-style' takes the border styles except 'hidden', so a declaration
            // naming it is invalid and ignored (§4.2) and the earlier declaration stands
            // (outline-style-hidden-001: 'solid' then 'hidden' keeps the green outline).
        }
        else if (prop == "outline")
        {
            // outline shorthand: [width] [style] [color]
            var parts = val.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            foreach (var p in parts)
            {
                var lower = p.ToLowerInvariant();
                if (lower is "solid" or "dotted" or "dashed" or "double" or "groove" or "ridge" or "inset" or "outset" or "none")
                    node.StyleOverrides["outline-style"] = lower;
                else if (lower is "thin" or "medium" or "thick" || lower.EndsWith("px"))
                    node.StyleOverrides["outline-width"] = lower;
                else
                    node.StyleOverrides["outline-color"] = lower;
            }
        }
        else if (prop == "list-style")
        {
            // list-style shorthand: [type] [position] [image]
            DecomposeListStyle(node, val);
        }
        else
        {
            // A css-wide keyword stays RAW here: rules cascade per element in document order,
            // so a child's 'inherit' can be stored before its parent's value lands. BoxEngine
            // resolves the pending keywords in tree order at the start of every layout.
            node.StyleOverrides[prop] = val;
        }
    }

    /// <summary>Decomposes a 'list-style' shorthand value into the longhands the list code
    /// reads (§12.5.1): [type | position | image], in any order. The position and type tokens
    /// are stored even when AngleSharp's own expansion of the shorthand dropped them.</summary>
    /// <para>§12.5.1: "A value of 'none' within the 'list-style' property sets whichever of
    /// 'list-style-type' and 'list-style-image' are not otherwise specified to 'none'. However,
    /// if both are otherwise specified, the declaration is in error (and thus ignored)." A
    /// single 'none' sets both when neither is given; 'none none' names each one; and a third
    /// marker (or a 'none' next to both a type and a url) makes the whole declaration invalid —
    /// it must contribute NOTHING, not a partial expansion (list-style-020's .seven series).</para>
    private static void DecomposeListStyle(LayoutNode node, string val)
    {
        if (!TryDecomposeListStyle(val, out var type, out var position, out var image)) return;
        node.StyleOverrides["list-style-type"] = type;
        node.StyleOverrides["list-style-position"] = position;
        node.StyleOverrides["list-style-image"] = image;
    }

    /// <summary>Parses one 'list-style' value per §12.5.1's grammar; false when the declaration
    /// is in error (the caller then leaves the longhands untouched). Omitted components take
    /// their initial values, as a shorthand does.</summary>
    private static bool TryDecomposeListStyle(string val, out string type, out string position, out string image)
    {
        type = "disc";
        position = "outside";
        image = "none";
        if (string.IsNullOrWhiteSpace(val)) return false;

        string? typeToken = null, positionToken = null, imageToken = null;
        var nones = 0;
        foreach (var p in SplitBackgroundTokens(val.Trim()))
        {
            var lower = p.ToLowerInvariant();
            if (lower is "inside" or "outside")
            {
                if (positionToken is not null) return false;
                positionToken = lower;
            }
            else if (lower.StartsWith("url(", StringComparison.Ordinal))
            {
                if (imageToken is not null) return false;
                imageToken = lower;
            }
            else if (lower == "none") nones++;
            else if (Layout.CssCounterStyles.Known.Contains(lower))
            {
                if (typeToken is not null) return false;
                typeToken = lower;
            }
            else return false;      // not a list-style component: the declaration is invalid
        }

        // 'none' fills both 'list-style-type' and 'list-style-image' when neither is otherwise
        // specified, one of them when one is given, and none when both are given.
        if (nones > 0)
        {
            var fillable = (typeToken is null && imageToken is null) ? 2
                         : (typeToken is null || imageToken is null) ? 1 : 0;
            if (nones > fillable) return false;
            typeToken ??= "none";
            imageToken ??= "none";
        }

        type = typeToken ?? type;
        position = positionToken ?? position;
        image = imageToken ?? image;
        return true;
    }

    /// <summary>Re-applies 'list-style' declarations from the rule's own text: AngleSharp's
    /// shorthand getter drops the position longhand when the source puts it first
    /// ('list-style: inside square'), which left inside markers painting outside.</summary>
    private static void ParseCssTextForListStyle(string cssText, LayoutNode node)
    {
        if (string.IsNullOrEmpty(cssText)) return;
        foreach (var declaration in SplitCssDeclarations(cssText))
        {
            var colonIdx = declaration.IndexOf(':');
            if (colonIdx < 0) continue;
            var prop = declaration[..colonIdx].Trim().ToLowerInvariant();
            var val = declaration[(colonIdx + 1)..].Trim();
            if (prop == "list-style")
            {
                if (val.Length == 0) continue;
                if (val is "inherit" or "initial" or "unset")
                {
                    // §6.2.1: a css-wide keyword on a shorthand sets every longhand; StyleResolver
                    // later resolves 'inherit' against the parent (list-style-017/018).
                    node.StyleOverrides["list-style-type"] = val;
                    node.StyleOverrides["list-style-position"] = val;
                    node.StyleOverrides["list-style-image"] = val;
                    continue;
                }
                DecomposeListStyle(node, val);
            }
            else if (prop is "list-style-type" or "list-style-position" or "list-style-image" &&
                     val.Length > 0 && val is not ("inherit" or "initial" or "unset"))
            {
                // Explicit longhands keep their place in the declaration order: a longhand after
                // the shorthand wins over it, exactly as the cascade says (§6.4.1).
                node.StyleOverrides[prop] = val;
            }
        }
    }

    private static void DecomposeFlexShorthand(LayoutNode node, string val)
    {
        val = val.Trim().ToLowerInvariant();
        switch (val)
        {
            case "none":
                node.StyleOverrides["flex-grow"] = "0";
                node.StyleOverrides["flex-shrink"] = "0";
                node.StyleOverrides["flex-basis"] = "auto";
                return;
            case "auto":
                node.StyleOverrides["flex-grow"] = "1";
                node.StyleOverrides["flex-shrink"] = "1";
                node.StyleOverrides["flex-basis"] = "auto";
                return;
        }

        var parts = val.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1)
        {
            // Single value: if it's a number → flex: <grow> 1 0px
            // If it's a length/percent → flex: 1 1 <basis>
            if (float.TryParse(parts[0], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out _))
            {
                node.StyleOverrides["flex-grow"] = parts[0];
                node.StyleOverrides["flex-shrink"] = "1";
                node.StyleOverrides["flex-basis"] = "0px";
            }
            else
            {
                node.StyleOverrides["flex-grow"] = "1";
                node.StyleOverrides["flex-shrink"] = "1";
                node.StyleOverrides["flex-basis"] = parts[0];
            }
        }
        else if (parts.Length == 2)
        {
            node.StyleOverrides["flex-grow"] = parts[0];
            // Second value: number → shrink, length → basis
            if (float.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out _))
            {
                node.StyleOverrides["flex-shrink"] = parts[1];
                node.StyleOverrides["flex-basis"] = "0px";
            }
            else
            {
                node.StyleOverrides["flex-shrink"] = "1";
                node.StyleOverrides["flex-basis"] = parts[1];
            }
        }
        else if (parts.Length >= 3)
        {
            node.StyleOverrides["flex-grow"] = parts[0];
            node.StyleOverrides["flex-shrink"] = parts[1];
            node.StyleOverrides["flex-basis"] = parts[2];
        }
    }

    /// <summary>
    /// Parses the raw CssText of a rule's style declaration to extract flex properties
    /// that AngleSharp.Css may not expose via GetPropertyValue.
    /// </summary>
    private static void ParseCssTextForFlexProps(string cssText, LayoutNode node,
        Func<string, bool>? shadowedByStyleAttribute = null)
    {
        if (string.IsNullOrEmpty(cssText)) return;

        foreach (var declaration in SplitCssDeclarations(cssText))
        {
            var colonIdx = declaration.IndexOf(':');
            if (colonIdx < 0) continue;

            var prop = declaration[..colonIdx].Trim().ToLowerInvariant();
            // §6.4.2: '!important' is the declaration's priority, not part of its value. The
            // raw text kept it, so 'clear: both !important' stored "both !important", which no
            // reader knows (the box did not clear).
            var val = WithoutImportant(declaration[(colonIdx + 1)..].Trim());

            if (string.IsNullOrEmpty(val)) continue;

            // CSS custom properties (--*): store for var() resolution
            if (prop.StartsWith("--"))
            {
                node.CustomProperties[prop] = val;
                continue;
            }

            // Properties with var() references must be stored in overrides
            // because AngleSharp cannot resolve CSS custom properties.
            if (val.Contains("var(", StringComparison.OrdinalIgnoreCase))
            {
                StoreVarProp(node, prop, val);
                continue;
            }

            // Only extract our target properties. The declared `background` shorthand is NOT
            // expanded here: it goes through the same cascade-aware deferral as the
            // AngleSharp-dropped rescue (see ProcessRules), or a lower-specificity rule's
            // expansion would stomp a higher-specificity rule's background-color
            // (table-visual-layout-012).
            if (Array.IndexOf(s_extraProps, prop) >= 0 && shadowedByStyleAttribute?.Invoke(prop) != true)
                StoreProp(node, prop, val);
        }
    }

    /// <summary>A raw declaration value without its trailing <c>! important</c> priority
    /// (§6.4.2; §4.1.8 allows whitespace and comments-free spacing between '!' and the
    /// keyword, which is ASCII case-insensitive).</summary>
    internal static string WithoutImportant(string value)
    {
        var v = value.TrimEnd();
        if (!v.EndsWith("important", StringComparison.OrdinalIgnoreCase)) return value;
        var k = v.Length - "important".Length - 1;
        while (k >= 0 && v[k] is ' ' or '\t' or '\r' or '\n' or '\f') k--;
        return k >= 0 && v[k] == '!' ? v[..k].TrimEnd() : value;
    }

    /// <summary>
    /// Extracts the element-matching base selector from a single pseudo-element selector part
    /// (CSS 2.1 §5.10 / §5.12). Preserves the implicit universal selector when a combinator or
    /// descendant whitespace precedes the pseudo-element (<c>div :after</c> → <c>div *</c>, not
    /// <c>div</c>; specificity-011).
    /// </summary>
    internal static string ExtractPseudoElementBaseSelector(string part)
    {
        var m = PseudoElementRegex.Match(part);
        if (!m.Success) return part.Trim();
        var before = part[..m.Index];
        var trimmedBefore = before.TrimEnd();
        if (trimmedBefore.Length == 0) return string.Empty;
        if (before.Length > trimmedBefore.Length || trimmedBefore[^1] is '>' or '+' or '~')
            return trimmedBefore + " *";
        return trimmedBefore;
    }

    private readonly record struct PseudoWinner(int Rank, int Specificity, int Order)
    {
        public bool OutranksOrTies(PseudoWinner other) =>
            Rank != other.Rank ? Rank > other.Rank :
            Specificity != other.Specificity ? Specificity > other.Specificity :
            Order >= other.Order;
    }

    /// <summary>
    /// Applies all neutralized pseudo-element rules to <paramref name="node"/> in CSS 2.1 §6.4.1 /
    /// §6.4.3 cascade order: origin &amp; !important rank, then selector specificity, then source
    /// order (specificity-005, specificity-008, specificity-009, specificity-011).
    /// </summary>
    private static void ApplyPseudoElementRules(IElement element, LayoutNode node)
    {
        if (_pseudoElementRules.Count == 0) return;

        Dictionary<string, PseudoWinner>? beforeWinners = null;
        Dictionary<string, PseudoWinner>? afterWinners = null;
        Dictionary<string, PseudoWinner>? firstLetterWinners = null;
        Dictionary<string, PseudoWinner>? firstLineWinners = null;

        for (var order = 0; order < _pseudoElementRules.Count; order++)
        {
            var (selector, ruleStyle) = _pseudoElementRules[order];
            if (string.IsNullOrEmpty(selector)) continue;
            var origin = AngleSharp.Css.Dom.CascadeOrigin.Of(ruleStyle.Parent as ICssRule);

            foreach (var rawPart in SplitSelectorList(selector))
            {
                var part = rawPart.Trim();
                if (part.Length == 0) continue;
                var lower = part.ToLowerInvariant();
                bool isBefore = lower.Contains("::before") || lower.Contains(":before");
                bool isAfter = lower.Contains("::after") || lower.Contains(":after");
                bool isFirstLetter = lower.Contains("::first-letter") || lower.Contains(":first-letter");
                bool isFirstLine = lower.Contains("::first-line") || lower.Contains(":first-line");
                if (!isBefore && !isAfter && !isFirstLetter && !isFirstLine) continue;

                var baseSelector = ExtractPseudoElementBaseSelector(part);
                if (baseSelector.Length > 0)
                {
                    // §5.11.3 with §5.12: 'div:hover:before' matches as the interaction state has
                    // it now, so an element it could ever match is matched again when that changes.
                    if (DynamicStateRegex.IsMatch(baseSelector) && !Current.DynamicPseudoHosts.Contains(node))
                        RegisterDynamicPseudoHost(element, node, baseSelector);
                    try { if (!element.Matches(baseSelector)) continue; }
                    catch { continue; }
                }

                var cssText = ruleStyle.CssText;
                if (string.IsNullOrEmpty(cssText)) continue;

                var (props, important) = ParseDeclarations(cssText);
                foreach (var longhand in ruleStyle)
                {
                    if (string.IsNullOrEmpty(longhand.Value)) continue;
                    if (!props.ContainsKey(longhand.Name))
                    {
                        props[longhand.Name] = longhand.Value;
                        if (IsImportant(ruleStyle, longhand.Name))
                            important.Add(longhand.Name);
                    }
                }

                var specificity = ComputeSpecificity(part);

                if (isBefore)
                {
                    node.BeforeStyles ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    beforeWinners ??= new Dictionary<string, PseudoWinner>(StringComparer.OrdinalIgnoreCase);
                    MergePseudoProps(node.BeforeStyles, beforeWinners, props, important, origin, specificity, order);
                }
                if (isAfter)
                {
                    node.AfterStyles ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    afterWinners ??= new Dictionary<string, PseudoWinner>(StringComparer.OrdinalIgnoreCase);
                    MergePseudoProps(node.AfterStyles, afterWinners, props, important, origin, specificity, order);
                }
                if (isFirstLetter)
                {
                    node.FirstLetterStyles ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    firstLetterWinners ??= new Dictionary<string, PseudoWinner>(StringComparer.OrdinalIgnoreCase);
                    MergePseudoProps(node.FirstLetterStyles, firstLetterWinners, props, important, origin, specificity, order);
                }
                if (isFirstLine)
                {
                    node.FirstLineStyles ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    firstLineWinners ??= new Dictionary<string, PseudoWinner>(StringComparer.OrdinalIgnoreCase);
                    MergePseudoProps(node.FirstLineStyles, firstLineWinners, props, important, origin, specificity, order);
                }
            }
        }
    }

    /// <summary>Records an element whose pseudo-elements a :hover/:active/:focus rule can style
    /// (<see cref="RefreshDynamicPseudoElements"/> re-matches it when the state changes).</summary>
    private static void RegisterDynamicPseudoHost(IElement element, LayoutNode node, string baseSelector)
    {
        using (AngleSharp.Dom.DynamicPseudoState.AssumingAll())
        {
            try { if (!element.Matches(baseSelector)) return; }
            catch { return; }
        }
        Interaction.PseudoClassState.Install();
        Current.DynamicPseudoHosts.Add(node);
    }

    private static void MergePseudoProps(
        Dictionary<string, string> target,
        Dictionary<string, PseudoWinner> winners,
        Dictionary<string, string> props,
        HashSet<string> important,
        int origin,
        int specificity,
        int order)
    {
        foreach (var (p, v) in props)
        {
            var candidate = new PseudoWinner(CascadeRank(origin, important.Contains(p)), specificity, order);
            if (!winners.TryGetValue(p, out var existing) || candidate.OutranksOrTies(existing))
            {
                winners[p] = candidate;
                target[p] = v;
            }
        }
    }

    /// <summary>
    /// Detects ::before / ::after pseudo-element selectors, strips them,
    /// matches the base selector, and stores all properties for later synthetic child creation.
    /// </summary>
    private static bool TryExtractPseudoElementRule(IElement element, LayoutNode node, ICssStyleRule rule)
        => TryExtractPseudoElementRule(element, node, rule.SelectorText, rule.Style);

    private static bool TryExtractPseudoElementRule(
        IElement element, LayoutNode node, string? selector, ICssStyleDeclaration ruleStyle)
    {
        if (selector is null) return false;

        // Pseudo-element names are ASCII case-insensitive (§4.1.3; case-sensitive-003's
        // '.bef:BeFoRe'). A selector LIST names each part's own pseudo ('.bef:before, .af:after'
        // puts content on ::before of .bef and ::after of .af — handling the list whole gave
        // every matching element BOTH pseudos and doubled the sentences).
        var handled = false;
        foreach (var rawPart in SplitSelectorList(selector))
        {
            var part = rawPart.Trim();
            var lower = part.ToLowerInvariant();
            bool isBefore = lower.Contains("::before") || lower.Contains(":before");
            bool isAfter = lower.Contains("::after") || lower.Contains(":after");
            bool isFirstLetter = lower.Contains("::first-letter") || lower.Contains(":first-letter");
            bool isFirstLine = lower.Contains("::first-line") || lower.Contains(":first-line");
            if (!isBefore && !isAfter && !isFirstLetter && !isFirstLine) continue;

            // Strip the pseudo-element to get the part's base selector.
            var baseSelector = ExtractPseudoElementBaseSelector(part);
            if (baseSelector.Length > 0)
            {
                try { if (!element.Matches(baseSelector)) { handled = true; continue; } }
                catch { handled = true; continue; }
            }

            var cssText = ruleStyle.CssText;
            if (string.IsNullOrEmpty(cssText)) return true;

            var props = ParseCssTextToDict(cssText);
            // The raw text keeps shorthands as written; the getters read longhands, so add the
            // longhands AngleSharp expanded ('background: green' → background-color — the
            // content-171 ::before stripe never painted).
            foreach (var longhand in ruleStyle)
                if (!props.ContainsKey(longhand.Name) && !string.IsNullOrEmpty(longhand.Value))
                    props[longhand.Name] = longhand.Value;

            if (isBefore)
            {
                node.BeforeStyles ??= new Dictionary<string, string>();
                foreach (var (p, v) in props) node.BeforeStyles[p] = v;
            }
            if (isAfter)
            {
                node.AfterStyles ??= new Dictionary<string, string>();
                foreach (var (p, v) in props) node.AfterStyles[p] = v;
            }
            if (isFirstLetter)
            {
                node.FirstLetterStyles ??= new Dictionary<string, string>();
                foreach (var (p, v) in props) node.FirstLetterStyles[p] = v;
            }
            if (isFirstLine)
            {
                node.FirstLineStyles ??= new Dictionary<string, string>();
                foreach (var (p, v) in props) node.FirstLineStyles[p] = v;
            }
            handled = true;
        }

        return handled;
    }

    /// <summary>Takes pseudo-classes out of a selector. §5.3: where nothing else is left of a simple
    /// selector, the universal one was meant ('.menu :hover' is '.menu *:hover'). Without it the rest
    /// is another selector: '.menu', which does not match the descendants.</summary>
    private static string StripPseudoClasses(string selector, Regex pseudoClass) =>
        pseudoClass.Replace(selector, match =>
            match.Index == 0 || char.IsWhiteSpace(selector[match.Index - 1]) || ">+~,(".Contains(selector[match.Index - 1]) ? "*" : "");

    /// <summary>
    /// Detects pseudo-class selectors (:hover, :focus, :active), strips them,
    /// matches the base selector, and stores properties in the appropriate dict.
    /// Returns true if the rule was a pseudo-class rule (whether matched or not).
    /// When <paramref name="mediaText"/> is non-null the rule is media-conditional.
    /// </summary>
    private static bool TryExtractPseudoClassRule(IElement element, LayoutNode node, ICssStyleRule rule,
        string? mediaText = null)
    {
        var selector = rule.SelectorText;

        if (selector is null)
            return false;

        // Only intercept dynamic pseudo-classes (not structural ones). Pseudo-class names are
        // ASCII case-insensitive (§4.1.3), so ':LinK, :viSiTed' is the same selector — the
        // case-sensitive Contains check let it fall through to element.Matches, whose :link
        // semantics the UA sheet then outranked (case-sensitive-003's anchors stayed blue).
        var dynamicPseudo = DynamicPseudoRegex.Match(selector);
        if (!dynamicPseudo.Success)
            return false;

        // Strip pseudo-classes to get the base selector. The :lang(...) form goes whole and
        // FIRST — stripping the bare name first would leave its argument behind as a base
        // fragment that matches nothing.
        var baseSelector = StripPseudoClasses(StripPseudoClasses(selector, LangPseudoRegex), DynamicPseudoRegex).Trim();

        // ':link'/':visited' are Lite's own matching: AngleSharp's cascade skips rules carrying
        // dynamic pseudo-classes entirely and its Matches never reports the link state, so a
        // rule like ':LinK, :viSiTed { color: green }' would vanish and the injected UA sheet's
        // `a { color: blue }` would win the cascade (case-sensitive-003). §5.11.3: a link the
        // user has visited is :visited; the current document is in the history, so a link to
        // the document itself (the c21-pseud-link-002/003 `href=""`) is visited. Every other
        // link is unvisited. A :visited rule keeps only the privacy-safe properties the engine
        // applies (color); it is not treated as visited on an unvisited link.
        var href = element.GetAttribute("href");
        var isLink = element.LocalName is "a" or "area" or "link" && href is not null;
        var isVisited = isLink && IsSameDocumentLink(element);
        bool PartCanMatch(string part)
        {
            if (part.Contains(":link", StringComparison.OrdinalIgnoreCase) && (!isLink || isVisited)) return false;
            if (part.Contains(":visited", StringComparison.OrdinalIgnoreCase) && !isVisited) return false;
            return true;
        }

        // Every :lang(...) argument in the selector must match the element's inherited
        // language — Lite's own reading (§5.11.4), because AngleSharp's Matches reports no
        // language on XML-parsed documents and its cascade drops the whole rule anyway.
        foreach (Match langArg in LangPseudoRegex.Matches(selector))
            if (!ElementMatchesLang(element, langArg.Value)) return true;

        if (baseSelector.Length > 0 && baseSelector.Any(c => c != ','))
        {
            // A selector list leaves commas behind the strip — match each part.
            var matched = false;
            var anyPart = false;
            foreach (var part in baseSelector.Split(','))
            {
                var piece = part.Trim();
                if (piece.Length == 0) continue;
                anyPart = true;
                try { if (element.Matches(piece)) { matched = true; break; } }
                catch { return true; }
            }
            if (anyPart && !matched) return true;
        }

        // Extract all CSS properties from this rule
        var cssText = rule.Style.CssText;
        if (string.IsNullOrEmpty(cssText)) return true;

        var props = new Dictionary<string, string>();

        // Parse from CssText to get all properties
        foreach (var decl in SplitCssDeclarations(cssText))
        {
            var colon = decl.IndexOf(':');
            if (colon < 0) continue;
            var prop = decl[..colon].Trim().ToLowerInvariant();
            var val = decl[(colon + 1)..].Trim().Replace("!important", "").Trim();
            // A css-wide keyword on the 'font' shorthand must not be stored as a literal —
            // the value would resolve as a font-family list naming "inherit" and fall back
            // to the wrong face (case-sensitive-003's :link anchors rendered box glyphs).
            if (prop == "font" && val is "inherit" or "initial" or "unset") continue;
            if (!string.IsNullOrEmpty(val))
                props[prop] = val;
        }

        // Also try GetPropertyValue for known extra properties
        foreach (var prop in s_extraProps)
        {
            var val = rule.Style.GetPropertyValueSafe(prop);
            if (!string.IsNullOrEmpty(val) && !props.ContainsKey(prop))
                props[prop] = val;
        }

        // The painters read longhands ('outline-style', 'outline-width'), but CssText keeps
        // the shorthand a rule declared ('outline: 10px solid black'): add every longhand the
        // parsed declaration holds, so a dynamic rule's shorthand reaches the paint.
        foreach (var property in rule.Style)
        {
            if (property.Name is { Length: > 0 } name && !props.ContainsKey(name) &&
                property.Value is { Length: > 0 } value && !name.StartsWith("--", StringComparison.Ordinal))
                props[name] = value.Replace("!important", "").Trim();
        }

        if (mediaText is null)
        {
            // Regular pseudo-class rule
            var hasHover = selector.Contains(":hover", StringComparison.OrdinalIgnoreCase);
            var hasFocus = selector.Contains(":focus", StringComparison.OrdinalIgnoreCase);
            var hasActive = selector.Contains(":active", StringComparison.OrdinalIgnoreCase);
            var hasLink = selector.Contains(":link", StringComparison.OrdinalIgnoreCase);
            // A :hover/:active/:focus rule keeps its whole selector: it is re-matched against
            // the live interaction state at style resolution, so the state may sit on any
            // compound ('textarea:focus + span', 'div:hover p'). The rule is kept only when
            // it could ever match this element (every dynamic pseudo-class assumed true).
            // :link/:lang are decided above and stripped (AngleSharp reports neither); a list
            // part that also needs :visited never applies, since every link is unvisited.
            var live = string.Join(", ", selector.Split(',')
                .Where(PartCanMatch)
                .Select(part => StripPseudoClasses(StripPseudoClasses(part, LangPseudoRegex), LinkStateStripRegex).Trim())
                .Where(part => part.Length > 0));
            if ((hasHover || hasFocus || hasActive) && live.Length > 0)
            {
                bool couldMatch;
                using (AngleSharp.Dom.DynamicPseudoState.AssumingAll())
                {
                    try { couldMatch = element.Matches(live); }
                    catch { couldMatch = false; }
                }
                if (couldMatch)
                {
                    Interaction.PseudoClassState.Install();
                    (node.DynamicRules ??= []).Add(new DynamicRule(element, live, props, rule.Style,
                        SpecificityFor(rule, element), _ruleOrder, OriginOf(rule)));
                }
            }
            else if (!hasHover && !hasFocus && !hasActive)
            {
                // :link applies to unvisited links (all links are unvisited here) and a rule
                // whose only dynamic pseudo-class is :lang applies as an ordinary author rule
                // (AngleSharp's cascade drops both). Every link is unvisited, so a selector
                // part that also needs :visited never matches: a rule made only of such parts
                // ('a:visited') applies to nothing — it used to fall through to here and style
                // every link as visited (c21-pseu-cls-000's red 'a:visited').
                // A part that strips to nothing (':lang(en)', ':link') is universal: its
                // pseudo-class was decided above.
                var staticLive = string.Join(", ", selector.Split(',')
                    .Where(PartCanMatch)
                    .Select(part => StripPseudoClasses(StripPseudoClasses(part, LangPseudoRegex), LinkStateStripRegex).Trim())
                    .Where(part => part.Length > 0));
                bool liveMatches;
                try { liveMatches = staticLive.Length > 0 && element.Matches(staticLive); }
                catch { liveMatches = false; }
                // The declarations reach the override channel after the cascade post-pass,
                // which drops any a later or more specific static rule outranks. They still
                // beat the injected UA sheet's plain `a { color: blue }` (§6.4.1 author beats
                // UA: case-sensitive-003's anchors stayed blue under the TryAdd form).
                if (liveMatches)
                    _pendingLinkOverrides.Add(new(props, new CascadeEntry(rule.Style,
                        SpecificityFor(rule, element), _ruleOrder, OriginOf(rule))));
            }
        }
        else
        {
            // Media-conditional pseudo-class rule — store and apply if matching
            if (selector.Contains(":hover", StringComparison.OrdinalIgnoreCase))
                StoreMediaProps(node, mediaText, cssText, rule.Style, target: "hover");
            if (selector.Contains(":focus", StringComparison.OrdinalIgnoreCase))
                StoreMediaProps(node, mediaText, cssText, rule.Style, target: "focus");
            if (selector.Contains(":active", StringComparison.OrdinalIgnoreCase))
                StoreMediaProps(node, mediaText, cssText, rule.Style, target: "active");
        }

        return true;
    }

    /// <summary>CSS 2.1 §5.11.3: a link is :visited when the user has visited its target. The
    /// document being rendered is in the history, so a link to the document itself (an empty
    /// or same-document href, as the CSS1 c21-pseud-link-002/003 cases use) is visited. Other
    /// targets are not tracked by the headless engine and stay unvisited.</summary>
    private static bool IsSameDocumentLink(IElement element)
    {
        var href = element.GetAttribute("href");
        if (href is null)
        {
            return false;
        }

        if (href.Length == 0)
        {
            return true;
        }

        // A fragment-only href (the pseudo-013 / html-attribute-020 `<a href="#">`) points at a
        // location inside the document that has not been visited as a separate page; §5.11.3's
        // :link applies to it, so it is NOT treated as the visited current document. A href
        // that resolves to the document's own URL (the c21-pseud-link-002/003 relative twin)
        // is the visited document.
        if (href.Contains('#'))
        {
            return false;
        }

        var documentUrl = element.Owner?.DocumentUri;
        if (string.IsNullOrEmpty(documentUrl) || documentUrl == "about:blank")
        {
            // XML-parsed documents (the .xht WPT twins) report about:blank rather than the
            // served URL; the parse state's base URL is the document's own URL.
            documentUrl = _baseUrl;
        }

        if (string.IsNullOrEmpty(documentUrl) || documentUrl == "about:blank")
        {
            documentUrl = element.BaseUri;
        }

        return !string.IsNullOrEmpty(documentUrl)
            && Uri.TryCreate(documentUrl, UriKind.Absolute, out var document)
            && Uri.TryCreate(document, href, out var target)
            && Uri.Compare(document, target, UriComponents.HttpRequestUrl, UriFormat.Unescaped,
                   StringComparison.OrdinalIgnoreCase) == 0;
    }

    private static readonly Regex AttributeSelectorRegex = new(@"\[[^\]]*\]", RegexOptions.Compiled);

    /// <summary>Whether every type selector in the selector list matches the element's
    /// local name case-sensitively (XML documents only). Checks the rightmost compound of
    /// each part — the subject the rule would apply to.</summary>
    private static bool XmlTypeSelectorMatches(IElement element, string selector)
    {
        // A SELECTOR LIST matches when ANY part matches (§5.2.1's comma semantics), so the
        // case-sensitivity pre-filter must be per part too: 'body, #test { counter-reset: c }'
        // matched the #test div through its '#test' part even though its 'body' part names a
        // different element — requiring every part to pass skipped the whole rule on XML-served
        // documents and left every counter at zero (the WPT content-counters twins). The full
        // match still runs through element.Matches below, which ORs the parts.
        foreach (var rawPart in selector.Split(','))
        {
            var part = AttributeSelectorRegex.Replace(rawPart, "[]").Trim(); // '[a="b" i]' names no type
            if (part.Length == 0) continue;
            var compound = part.Split([' ', '>', '+', '~'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            if (compound is null) continue;
            var i = 0;
            while (i < compound.Length && (AsciiChar.IsLetterOrDigit(compound[i]) || compound[i] is '-' or '_')) i++;
            var type = compound[..i];
            if (type.Length == 0 || type == "*") return true;
            if (element.LocalName.Equals(type, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    /// <summary>Whether <paramref name="element"/>'s language matches a ':lang(...)' selector
    /// fragment (§5.11.4): the nearest lang/xml:lang attribute on the element or an ancestor,
    /// or - when none is in scope - the document's own language. The argument is a language
    /// RANGE: it matches the language itself or a more specific tag that extends it with a
    /// hyphen (':lang(en)' matches en-US; ':lang(en-GB)' does not match 'en'), compared ASCII
    /// case-insensitively. The argument may be a quoted string or a wildcard.</summary>
    private static bool ElementMatchesLang(IElement element, string langFragment)
    {
        var open = langFragment.IndexOf('(');
        var close = langFragment.LastIndexOf(')');
        if (open < 0 || close <= open) return false;
        var wanted = langFragment[(open + 1)..close].Trim().Trim('"', '\'');
        if (wanted.Length == 0 || wanted == "*") return true;

        string? inherited = null;
        for (var node = element; node is not null; node = node.ParentElement)
        {
            // An EMPTY lang attribute is itself the in-scope language: HTML §3.2.6.2 makes
            // 'lang=""' say "the language is unknown", which suppresses the HTTP/meta document
            // language instead of falling back to it (the-lang-attribute-009/010).
            if (node.HasAttribute("lang"))
            {
                inherited = node.GetAttribute("lang")!.Trim();
                break;
            }
            // XML documents carry the namespaced spelling; HTML uses the bare attribute. In an
            // HTML document a literal 'xml:lang' attribute sits in no namespace and sets no
            // language (HTML §3.2.6.2) — only the XML-namespaced one, which the HTML parser
            // gives foreign (SVG/MathML) elements, counts (xml-lang-selectors-002).
            var htmlDocument = node.Owner is AngleSharp.Html.Dom.IHtmlDocument;
            var xmlLang = node.Attributes.FirstOrDefault(a =>
                !htmlDocument && a.Name.Equals("xml:lang", StringComparison.OrdinalIgnoreCase) ||
                a.NamespaceUri == "http://www.w3.org/XML/1998/namespace" && a.LocalName == "lang");
            if (xmlLang is not null) { inherited = xmlLang.Value.Trim(); break; }
        }
        inherited ??= DocumentLanguage(element);
        if (string.IsNullOrEmpty(inherited)) return false;
        // A language range matches when the tags are equal, or when the element's tag is the
        // range plus a hyphen and further subtags: 'en' never matches ':lang(en-GB)'.
        return inherited.Equals(wanted, StringComparison.OrdinalIgnoreCase) ||
            inherited.Length > wanted.Length &&
            inherited.StartsWith(wanted, StringComparison.OrdinalIgnoreCase) &&
            inherited[wanted.Length] == '-';
    }

    /// <summary>The document language for ':lang()' when no lang attribute is in scope
    /// (§5.11.4): the response's Content-Language header, else an HTML
    /// <c>meta http-equiv="content-language"</c>.</summary>
    private static string? DocumentLanguage(IElement element)
    {
        if (Current.ContentLanguage is { Length: > 0 } header) return header;
        if (element.Owner is not { } document) return null;
        // An HTML document, or an XHTML document (the XML parser): 'meta http-equiv' is
        // meaningful in both. A plain XML document has no such element semantics.
        var xhtml = document is AngleSharp.Html.Dom.IHtmlDocument ||
            document.DocumentElement?.NamespaceUri == "http://www.w3.org/1999/xhtml";
        if (!xhtml) return null;
        foreach (var meta in document.QuerySelectorAll("meta[http-equiv]"))
            if (string.Equals(meta.GetAttribute("http-equiv"), "content-language",
                    StringComparison.OrdinalIgnoreCase) &&
                meta.GetAttribute("content")?.Trim() is { Length: > 0 } content)
                return content;
        return null;
    }

    // ---- CSS rule storage for the LayoutNode-based cascade (StyleResolver) ----

    /// <summary>A collected author style rule with the data needed for a correct cascade.</summary>
    internal sealed record CssRule(
        string Selector,
        int Specificity,
        int Order,
        Dictionary<string, string> Properties,
        HashSet<string> ImportantProps,
        RuleOrigin Origin = RuleOrigin.Author);

    /// <summary>CSS 2.1 §6.4.1 cascade origins. Ascending precedence for normal declarations is
    /// UA &lt; user &lt; author; for !important declarations author loses to user (the CSS 2.1
    /// balance-of-power rule), so the tier order is UA-normal &lt; user-normal &lt; author-normal
    /// &lt; author-important &lt; user-important.</summary>
    internal enum RuleOrigin
    {
        Ua = 0,
        User = 1,
        Author = 2,
    }

    internal static List<CssRule> CssRules => Current.CssRules;

    /// <summary>CSS 2.1 §6.4.4: a presentational hint (<c>&lt;font color&gt;</c>, <c>bgcolor</c>,
    /// <c>align</c>…) is an AUTHOR-level rule of specificity zero placed at the start of the
    /// author style sheet. So any author declaration of the property on the element (a rule
    /// or the style attribute) overrides it, and so does a user !important one, while UA
    /// declarations, user normal declarations and the parent's INHERITED value lose to it.
    /// The old test read the element's computed style, which includes inheritance and every
    /// origin: a <c>&lt;font color=green&gt;</c> inside <c>div { color: red }</c>, or under the
    /// user sheet's <c>* { color: red }</c>, stayed red (html-precedence-003). A declared
    /// <c>auto</c> still leaves the hint in place, as before. <paramref name="rules"/> carries
    /// the element's OWN document's rule snapshot for the dynamic re-apply path — the ambient
    /// <see cref="CssRules"/> is only correct mid-parse.</summary>
    internal static bool PresentationalHintIsOverridden(IElement element, string property,
        IReadOnlyList<CssRule>? rules = null)
    {
        static bool Declares(string? value) =>
            value?.Trim() is { Length: > 0 } v && !v.Equals("auto", StringComparison.OrdinalIgnoreCase);

        try
        {
            if (element.HasAttribute("style") && Declares(element.GetStyle()?.GetPropertyValue(property))) return true;
        }
        catch { /* an unparsable style attribute declares nothing */ }

        foreach (var rule in rules ?? CssRules)
        {
            if (rule.Origin == RuleOrigin.Ua) continue;
            string? value = null;
            var important = false;
            if (rule.Properties.TryGetValue(property, out var direct))
            {
                value = direct;
                important = rule.ImportantProps.Contains(property);
            }
            else
            {
                foreach (var (shorthand, longhands) in ShorthandLonghands)
                {
                    if (!rule.Properties.TryGetValue(shorthand, out var sh) ||
                        Array.IndexOf(longhands, property) < 0) continue;
                    value = sh;
                    important = rule.ImportantProps.Contains(shorthand);
                    break;
                }
            }
            if (!Declares(value)) continue;
            if (rule.Origin == RuleOrigin.User && !important) continue;
            bool matches;
            try { matches = element.Matches(rule.Selector); }
            catch { continue; }
            if (matches) return true;
        }
        return false;
    }

    /// <summary>
    /// Collects all CSS style rules from the document's stylesheets for the runtime cascade
    /// (StyleResolver) used by dynamically created elements and className changes.
    /// </summary>
    private static void CollectCssRules(AngleSharp.Dom.IDocument document)
    {
        CssRules.Clear();
        Current.HasMediaRules = false;
        CollectRawBackgrounds(document);
        Current.CollectedSheets = SheetOwners(document);
        if (document.StyleSheets is null) return;
        foreach (var sheet in document.StyleSheets.OfType<ICssStyleSheet>())
        {
            // A suspended sheet (style.disabled, host author-disable, unselected alternate set)
            // contributes nothing to the cascade (CSS 2.1 §6.4).
            if (sheet.OwnerNode is IElement ownerNode && Current.SuspendedSheets.Contains(ownerNode)) continue;
            var origin = SheetOrigin(sheet);
            CollectRulesFromSheet(sheet.Rules, origin);
        }
    }

    private static RuleOrigin SheetOrigin(ICssStyleSheet sheet)
    {
        if (sheet.OwnerNode is not IElement owner) return RuleOrigin.Author;
        if (owner == Current.UaStyleElement) return RuleOrigin.Ua;
        if (Current.UserStyleElements.Contains(owner)) return RuleOrigin.User;
        return RuleOrigin.Author;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // 'background' shorthands rescued from the raw stylesheet text
    // ─────────────────────────────────────────────────────────────────────────
    //
    // AngleSharp.Css drops a whole `background` declaration when the position is written as a bare
    // keyword — `background: red url(x.png) right repeat-y` and `background: bottom green` both
    // vanish, leaving the element with whatever a lower-specificity rule set. The value is
    // perfectly good CSS 2.1 (§14.2), and the engine's own expander already understands it, so the
    // shorthand is read straight out of the stylesheet source and re-applied over the CSSOM's
    // version. Keyed by the rule's selector list, canonicalised so `body>div` and `body > div`
    // agree; a selector declared twice keeps the last value, which is what the cascade would do
    // for equal specificity anyway.

    private static Dictionary<string, (string Value, int Count)> s_rawBackgrounds => Current.RawBackgrounds;

    private static Dictionary<string, (string Value, int Count)> s_rawListStyles => Current.RawListStyles;

    private static Dictionary<string, (string Value, int Count)> s_rawAlignContents => Current.RawAlignContents;
    private static Dictionary<string, (string Value, int Count)> s_rawAnimations => Current.RawAnimations;
    private static Dictionary<string, (string Value, int Count)> s_rawTransitions => Current.RawTransitions;

    private static void CollectRawBackgrounds(AngleSharp.Dom.IDocument document)
    {
        s_rawBackgrounds.Clear();
        s_rawListStyles.Clear();
        s_rawAlignContents.Clear();
        s_rawAnimations.Clear();
        s_rawTransitions.Clear();
        foreach (var styleEl in document.QuerySelectorAll("style"))
            ScanRawBackgrounds(StripCssComments(styleEl.TextContent ?? string.Empty));
    }

    private static void ScanRawBackgrounds(string css)
    {
        var i = 0;
        while (i < css.Length)
        {
            var (start, open) = NextStatementBlock(css, i);
            if (open < 0) break;
            var close = MatchingBrace(css, open);
            if (close < 0) break;

            var prelude = css[start..open].Trim();
            var body = css[(open + 1)..close];
            if (prelude.StartsWith('@'))
            {
                // Conditional groups contain more style rules; everything else (@font-face,
                // @keyframes, @page) has no selector to key on.
                var name = prelude.Split(' ', '(', '\t', '\n', '\r')[0].ToLowerInvariant();
                if (name is "@media" or "@supports" or "@document" or "@layer")
                    ScanRawBackgrounds(body);
            }
            else if (prelude.Length > 0)
            {
                var key = CanonicalSelectorList(prelude);
                if (LastBackgroundDeclaration(body) is { } bg)
                {
                    var seen = s_rawBackgrounds.TryGetValue(key, out var prev) ? prev.Count : 0;
                    s_rawBackgrounds[key] = (bg, seen + 1);
                }
                // AngleSharp drops a whole 'list-style' declaration whose position token comes
                // first ('list-style: inside square'), so the raw source is the only record.
                if (LastRawDeclaration(body, "list-style") is { } ls)
                {
                    var seenLs = s_rawListStyles.TryGetValue(key, out var prevLs) ? prevLs.Count : 0;
                    s_rawListStyles[key] = (ls, seenLs + 1);
                }
                // Same for 'align-content' with a Box Alignment keyword: AngleSharp.Css 1.0 has no
                // grammar for 'start'/'end' and drops the whole declaration.
                if (LastRawDeclaration(body, "align-content") is { } ac)
                {
                    var seenAc = s_rawAlignContents.TryGetValue(key, out var prevAc) ? prevAc.Count : 0;
                    s_rawAlignContents[key] = (ac, seenAc + 1);
                }
                if (LastRawDeclaration(body, "animation") is { } anim)
                {
                    var seenAn = s_rawAnimations.TryGetValue(key, out var prevAn) ? prevAn.Count : 0;
                    s_rawAnimations[key] = (anim, seenAn + 1);
                }
                if (LastRawDeclaration(body, "transition") is { } trans)
                {
                    var seenTr = s_rawTransitions.TryGetValue(key, out var prevTr) ? prevTr.Count : 0;
                    s_rawTransitions[key] = (trans, seenTr + 1);
                }
            }
            i = close + 1;
        }
    }

    /// <summary>The next statement that owns a block: its start and the index of its block's
    /// <c>{</c>, or -1. CSS 2.1 §4.2 (as the parser reads it, patch 001): a <c>{</c> inside
    /// <c>()</c> or <c>[]</c> belongs to the enclosing prelude, an at-rule without a block ends
    /// at a top-level <c>;</c>, and a stray <c>}</c> or <c>)</c>/<c>]</c> is skipped. Taking
    /// any <c>{</c> as a block start read <c>p ( { … } p { background: red } ) p { … }</c>'s
    /// inner <c>p { background: red }</c> as a rule of its own, and the rescue painted every
    /// <c>p</c> red (matching-brackets-003).</summary>
    private static (int Start, int Open) NextStatementBlock(string css, int from)
    {
        var start = from;
        var depth = 0;
        var quote = '\0';
        for (var i = from; i < css.Length; i++)
        {
            var c = css[i];
            if (c == '\\') { i++; continue; }
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '"' or '\'') { quote = c; continue; }
            if (c is '(' or '[') { depth++; continue; }
            if (c is ')' or ']') { depth = Math.Max(0, depth - 1); continue; }
            if (depth > 0) continue;
            if (c == '{') return (start, i);
            if ((c == '}' && css.AsSpan(start, i - start).IsWhiteSpace()) ||
                (c == ';' && css.AsSpan(start, i - start).TrimStart().StartsWith("@")))
                start = i + 1;
        }
        return (start, -1);
    }

    /// <summary>Index of the next <paramref name="wanted"/> character that the CSS tokenizer would
    /// actually see: one that is neither backslash-escaped nor inside a string. `p\{x` has no
    /// block, and `content: "}"` does not close one — a scanner that misses either resynchronises
    /// on the wrong brace and starts attributing declarations to the wrong selector.</summary>
    private static int IndexOfSignificant(string s, int from, char wanted)
    {
        var quote = '\0';
        for (var i = from; i < s.Length; i++)
        {
            var c = s[i];
            if (c == '\\') { i++; continue; }
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '"' or '\'') { quote = c; continue; }
            if (c == wanted) return i;
        }
        return -1;
    }

    private static int MatchingBrace(string s, int open)
    {
        // CSS 2.1 §4.2: matching pairs (), [], {} close only with their own closer; a '}'
        // inside an open '(' or '[' does not end the enclosing rule block
        // (font-family-invalid-characters-002/004).
        var closers = new Stack<char>();
        var quote = '\0';
        for (var i = open; i < s.Length; i++)
        {
            var c = s[i];
            if (c == '\\') { i++; continue; }
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '"' or '\'') { quote = c; continue; }
            if (c == '{') closers.Push('}');
            else if (c == '(') closers.Push(')');
            else if (c == '[') closers.Push(']');
            else if (closers.Count > 0 && c == closers.Peek())
            {
                closers.Pop();
                if (closers.Count == 0) return i;
            }
        }
        return -1;
    }

    private static string StripCssComments(string css)
    {
        if (!css.Contains("/*", StringComparison.Ordinal)) return css;
        var sb = new System.Text.StringBuilder(css.Length);
        var i = 0;
        while (i < css.Length)
        {
            var start = css.IndexOf("/*", i, StringComparison.Ordinal);
            if (start < 0) { sb.Append(css, i, css.Length - i); break; }
            sb.Append(css, i, start - i);
            var end = css.IndexOf("*/", start + 2, StringComparison.Ordinal);
            if (end < 0) break;
            i = end + 2;
        }
        return sb.ToString();
    }

    /// <summary>Returns the value of the last `background:` (not `background-*:`) declaration in a
    /// rule body, with any !important flag removed, or null when the rule has none.</summary>
    private static string? LastBackgroundDeclaration(string body)
    {
        string? found = null;
        var depth = 0;
        var braces = 0;
        var sawBrace = false;
        var quote = '\0';
        var start = 0;
        for (var i = 0; i <= body.Length; i++)
        {
            if (i < body.Length)
            {
                var c = body[i];
                if (c == '\\') { i++; continue; }
                if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
                if (c is '"' or '\'') { quote = c; continue; }
                if (c == '{') { braces++; sawBrace = true; continue; }
                if (c == '}') { braces = Math.Max(0, braces - 1); continue; }
                if (c == '(') { depth++; continue; }
                if (c == ')') { depth = Math.Max(0, depth - 1); continue; }
                if (c != ';' || depth != 0 || braces != 0) continue;
            }
            var decl = body[start..Math.Min(i, body.Length)];
            start = i + 1;
            // A declaration containing a block is malformed (CSS 2.1 §4.2) and is dropped whole,
            // so a `background` written inside one must not be read back out of it.
            var hadBrace = sawBrace;
            sawBrace = false;
            if (hadBrace) continue;
            var colon = IndexOfSignificant(decl, 0, ':');
            if (colon < 0) continue;
            var propName = decl[..colon].Trim();
            if (propName.StartsWith("background-", StringComparison.OrdinalIgnoreCase))
            {
                // A later background-* longhand overrides an earlier shorthand (§14.2 ordering),
                // so do not rescue an earlier shorthand over it.
                found = null;
                continue;
            }
            if (!propName.Equals("background", StringComparison.OrdinalIgnoreCase)) continue;
            var value = decl[(colon + 1)..].Trim();
            if (value.EndsWith("important", StringComparison.OrdinalIgnoreCase))
            {
                var head = value[..^"important".Length].TrimEnd();
                if (head.EndsWith('!')) value = head[..^1].TrimEnd();
            }
            // The rescue only restores a value the converters refused; one the CSS 2.1 §4.2
            // scan rejects (a BAD_STRING, a BAD_URI such as an unclosed url(, a stray ';') is
            // malformed and stays dropped.
            if (value.Length > 0 && AngleSharp.Css.Parser.CssComponentScan.IsWellFormedValue(value)) found = value;
        }
        return found;
    }

    /// <summary>Canonicalises a selector list so the stylesheet's own text and AngleSharp's
    /// re-serialisation of it produce the same key: whitespace collapsed, spaces around
    /// combinators removed, and the comma-separated parts sorted (order carries no meaning).</summary>
    private static string CanonicalSelectorList(string selectors)
    {
        var parts = SplitSelectorList(selectors)
            .Select(CanonicalSelector)
            .Where(s => s.Length > 0)
            .ToList();
        parts.Sort(StringComparer.Ordinal);
        return string.Join(',', parts);
    }

    private static string CanonicalSelector(string selector)
    {
        var sb = new System.Text.StringBuilder(selector.Length);
        var pendingSpace = false;
        foreach (var c in selector)
        {
            if (char.IsWhiteSpace(c)) { pendingSpace = sb.Length > 0; continue; }
            if (c is '>' or '+' or '~')
            {
                while (sb.Length > 0 && sb[^1] == ' ') sb.Length--;
                pendingSpace = false;
            }
            else if (pendingSpace && sb.Length > 0 && sb[^1] is not ('>' or '+' or '~'))
            {
                sb.Append(' ');
            }
            pendingSpace = false;
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>The raw `background` shorthand declared for a rule's selector list, but only when
    /// AngleSharp lost the whole background family for that rule. When it kept anything — even a
    /// longhand written after the shorthand, which must win over it (§14.2 ordering) — its parse is
    /// authoritative and re-expanding the source would clobber that ordering. A selector that
    /// declares a background more than once is left alone too: the source order that decides
    /// between them is not recoverable from the CSSOM rule alone, so abstaining keeps the engine
    /// no worse than it was.</summary>
    /// <summary>The last 'list-style' declaration in a rule body — same tokenizer rules as
    /// <see cref="LastBackgroundDeclaration"/> (no strings, no nested braces, !important
    /// stripped).</summary>
    private static string? LastRawDeclaration(string body, string prop)
    {
        string? found = null;
        var depth = 0;
        var braces = 0;
        var sawBrace = false;
        var quote = '\0';
        var start = 0;
        for (var i = 0; i <= body.Length; i++)
        {
            var c = i < body.Length ? body[i] : ';';
            if (quote != '\0')
            {
                if (c == quote && (i == 0 || body[i - 1] != '\\')) quote = '\0';
                continue;
            }
            if (c is '"' or '\'') { quote = c; continue; }
            if (c == '(') depth++;
            else if (c == ')') depth = Math.Max(0, depth - 1);
            else if (c == '{') braces++;
            else if (c == '}') { braces--; sawBrace = true; }
            else if (c == ';' || i == body.Length)
            {
                var decl = body[start..Math.Min(i, body.Length)];
                start = i + 1;
                var hadBrace = sawBrace;
                sawBrace = false;
                if (hadBrace) continue;
                if (depth > 0) continue;
                var colon = IndexOfSignificant(decl, 0, ':');
                if (colon < 0) continue;
                if (!decl[..colon].Trim().Equals(prop, StringComparison.OrdinalIgnoreCase)) continue;
                var value = decl[(colon + 1)..].Trim();
                if (value.EndsWith("important", StringComparison.OrdinalIgnoreCase))
                {
                    var head = value[..^"important".Length].TrimEnd();
                    if (head.EndsWith('!')) value = head[..^1].TrimEnd();
                }
                if (value.Length > 0 && AngleSharp.Css.Parser.CssComponentScan.IsWellFormedValue(value)) found = value;
            }
        }
        return found;
    }

    /// <summary>The rule's raw 'list-style' declaration when AngleSharp's own view of the rule
    /// no longer carries one — the whole declaration was dropped (position token first).</summary>
    private static string? RescuedListStyleFor(ICssStyleRule styleRule)
    {
        if (string.IsNullOrEmpty(styleRule.SelectorText)) return null;
        if (!s_rawListStyles.TryGetValue(CanonicalSelectorList(styleRule.SelectorText), out var raw)) return null;
        if (raw.Count != 1) return null;
        var cssText = styleRule.Style?.CssText;
        if (!string.IsNullOrEmpty(cssText) &&
            cssText.Contains("list-style", StringComparison.OrdinalIgnoreCase)) return null;
        return raw.Value;
    }

    /// <summary>The rule's raw 'align-content' declaration when AngleSharp's own view of the rule
    /// no longer carries one — the whole declaration was dropped (Box Alignment 'start' or
    /// 'end').</summary>
    private static string? RescuedAlignContentFor(ICssStyleRule styleRule)
    {
        if (string.IsNullOrEmpty(styleRule.SelectorText)) return null;
        if (!s_rawAlignContents.TryGetValue(CanonicalSelectorList(styleRule.SelectorText), out var raw)) return null;
        if (raw.Count != 1) return null;
        var cssText = styleRule.Style?.CssText;
        if (!string.IsNullOrEmpty(cssText) &&
            cssText.Contains("align-content", StringComparison.OrdinalIgnoreCase)) return null;
        return raw.Value;
    }

    private static string? RescuedAnimationFor(ICssStyleRule styleRule)
    {
        if (string.IsNullOrEmpty(styleRule.SelectorText)) return null;
        if (!s_rawAnimations.TryGetValue(CanonicalSelectorList(styleRule.SelectorText), out var raw)) return null;
        if (raw.Count != 1) return null;
        var cssText = styleRule.Style?.CssText;
        if (!string.IsNullOrEmpty(cssText) &&
            cssText.Contains("animation", StringComparison.OrdinalIgnoreCase)) return null;
        return raw.Value;
    }

    private static string? RescuedTransitionFor(ICssStyleRule styleRule)
    {
        if (string.IsNullOrEmpty(styleRule.SelectorText)) return null;
        if (!s_rawTransitions.TryGetValue(CanonicalSelectorList(styleRule.SelectorText), out var raw)) return null;
        if (raw.Count != 1) return null;
        var cssText = styleRule.Style?.CssText;
        if (!string.IsNullOrEmpty(cssText) &&
            cssText.Contains("transition", StringComparison.OrdinalIgnoreCase)) return null;
        return raw.Value;
    }

    private static string? RescuedBackgroundFor(ICssStyleRule styleRule)
    {
        if (string.IsNullOrEmpty(styleRule.SelectorText)) return null;
        if (OriginOf(styleRule) != AngleSharp.Css.Dom.CascadeOrigin.Author) return null;
        if (!s_rawBackgrounds.TryGetValue(CanonicalSelectorList(styleRule.SelectorText), out var raw))
            return null;
        if (raw.Count != 1) return null;
        var cssText = styleRule.Style?.CssText;
        if (!string.IsNullOrEmpty(cssText) &&
            cssText.Contains("background", StringComparison.OrdinalIgnoreCase))
        {
            // When AngleSharp kept an earlier background-* longhand (e.g. background-color: red)
            // while dropping a later `background:` shorthand (background-reset-001), rescue the
            // shorthand only if at least one of its declared components is missing from CSSOM.
            if (SplitBackgroundShorthand(raw.Value) is not { } expected) return null;
            var dropped = false;
            foreach (var (prop, val) in expected)
            {
                if (val is null || IsBackgroundInitial(prop, val)) continue;
                if (string.IsNullOrEmpty(styleRule.Style?.GetPropertyValueSafe(prop)))
                {
                    dropped = true;
                    break;
                }
            }
            if (!dropped) return null;
        }
        return raw.Value;
    }

    private static bool IsBackgroundInitial(string prop, string val) => prop switch
    {
        "background-image" => val == "none",
        "background-repeat" => val == "repeat",
        "background-attachment" => val == "scroll",
        "background-position" => val == "0% 0%",
        "background-color" => val == "transparent",
        "background-size" => val == "auto",
        _ => false,
    };

    /// <summary>Splits a CSS declaration block on top-level semicolons, ignoring ';' inside
    /// parentheses (such as <c>url(data:image/png;base64,...)</c>) and quoted strings (CSS 2.1 §4.1.1).</summary>
    private static List<string> SplitCssDeclarations(string cssText)
    {
        var result = new List<string>();
        var depth = 0;
        var quote = '\0';
        var start = 0;
        for (var i = 0; i <= cssText.Length; i++)
        {
            if (i < cssText.Length)
            {
                var c = cssText[i];
                if (c == '\\') { i++; continue; }
                if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
                if (c is '"' or '\'') { quote = c; continue; }
                if (c == '(') { depth++; continue; }
                if (c == ')') { depth = Math.Max(0, depth - 1); continue; }
                if (c != ';' || depth != 0) continue;
            }
            if (i > start)
            {
                var part = cssText[start..i];
                if (!string.IsNullOrWhiteSpace(part)) result.Add(part);
            }
            start = i + 1;
        }
        return result;
    }

    private static void CollectRulesFromSheet(ICssRuleList rules, RuleOrigin origin = RuleOrigin.Author)
    {
        foreach (var rule in rules)
        {
            if (rule is ICssMediaRule mediaRule)
            {
                Current.HasMediaRules = true;
                if (MediaQueryEvaluator.Matches(mediaRule.Media.MediaText, ViewportWidth, ViewportHeight))
                    CollectRulesFromSheet(mediaRule.Rules, origin);
                continue;
            }
            if (rule is not ICssStyleRule styleRule) continue;

            if (string.IsNullOrEmpty(styleRule.SelectorText)) continue;

            var (props, important) = ParseDeclarations(styleRule.Style.CssText);
            // The CSSOM serializes a 'font' shorthand with spaces around the size/line-height
            // slash ("font: 20px / 1 Ahem") and AngleSharp's cascade exposes no line-height
            // longhand for it, so extract the component from the shorthand text here (§15.8) —
            // without it every 'font: x/y' rule laid out at 'normal' leading.
            if (!props.ContainsKey("line-height") &&
                FontDeclarationValue(styleRule.Style.CssText) is { } fontValue &&
                LineHeightComponentOf(fontValue) is { } fontLh)
                props["line-height"] = fontLh;
            // A `background` AngleSharp refused to parse never reaches CssText, so it is merged in
            // from the stylesheet source before the empty-rule check — a rule whose only
            // declaration is such a shorthand would otherwise be dropped outright.
            if (RescuedBackgroundFor(styleRule) is { } rawBg &&
                SplitBackgroundShorthand(rawBg) is { } rawLonghands)
            {
                foreach (var (prop, val) in rawLonghands)
                    if (val is not null) props[prop] = val;
            }
            // An 'align-content' written with a Box Alignment keyword ('align-content: start') is
            // dropped whole by AngleSharp too, so it never reaches CssText either. This table is
            // what StyleResolver.Apply reads when an element is resolved again — built by script,
            // restyled by a class change — and a declaration missing here is retracted for good:
            // a wrapping flex container's lines sprang back to 'stretch' as soon as a page's
            // script created it.
            if (RescuedAlignContentFor(styleRule) is { } rawAlign)
                props["align-content"] = rawAlign;
            if (props.Count == 0) continue;

            // A selector list ("a, b") gets one entry per selector so each keeps its own specificity.
            foreach (var sel in SplitSelectorList(styleRule.SelectorText))
            {
                var s = sel.Trim();
                if (s.Length == 0) continue;
                // A pseudo-ELEMENT rule styles a generated/partial box, never the element itself:
                // `div:first-letter { color: green }` must not turn the whole div green. Those rules
                // are captured separately into Before/After/FirstLetter/FirstLineStyles by
                // TryExtractPseudoElementRule. Pseudo-CLASSES (:hover, :first-child) are unaffected.
                if (IsPseudoElementSelector(s)) continue;
                CssRules.Add(new CssRule(s, ComputeSpecificity(s), CssRules.Count, props, important, origin));
            }
        }
    }

    /// <summary>
    /// Pseudo-element rules lifted out of the stylesheets before the cascade runs, kept so
    /// <see cref="TryExtractPseudoElementRule"/> can still see their original selectors.
    /// </summary>
    private static List<(string Selector, ICssStyleDeclaration Style)> _pseudoElementRules => Current.PseudoElementRules;

    /// <summary>
    /// Removes pseudo-element rules from the CSSOM so they cannot style the originating element.
    /// AngleSharp matches <c>div:first-letter</c> against the DIV itself, so a rule meant for the
    /// first letter turned the WHOLE element green — and nothing downstream can undo that, because
    /// by then it is indistinguishable from an authored declaration. The rules are recorded first
    /// and re-applied per element as ::before/::after/::first-letter/::first-line styles.
    /// The selector is rewritten (rather than the rule deleted) to keep every other index stable.
    /// <para>The pass can run more than once on a document: a script that reads layout mid-parse
    /// projects the partial document, and a sheet that appears after that (a later
    /// <c>&lt;style&gt;</c>, or one a script creates and fills) must be lifted at the final
    /// parse too — §6.4 cascades every sheet of the document, whenever it arrived
    /// (first-letter-dynamic-001's script-filled <c>*:after { border }</c> sheet). The list is
    /// rebuilt in document order; a rule lifted by an earlier pass is re-read from its recorded
    /// original selector, since its own selector text is already rewritten.</para>
    /// </summary>
    private static void NeutralizePseudoElementRules(AngleSharp.Dom.IDocument document)
    {
        _pseudoElementRules.Clear();
        if (document.StyleSheets is null) return;
        foreach (var sheet in document.StyleSheets.OfType<ICssStyleSheet>())
            NeutralizePseudoElementRules(sheet.Rules);
    }

    private static void NeutralizePseudoElementRules(ICssRuleList rules)
    {
        foreach (var rule in rules)
        {
            if (rule is ICssMediaRule mediaRule) { NeutralizePseudoElementRules(mediaRule.Rules); continue; }
            if (rule is not ICssStyleRule styleRule) continue;
            if (Current.LiftedPseudoElementRules.TryGetValue(styleRule, out var lifted))
            {
                _pseudoElementRules.Add((lifted, styleRule.Style));
                continue;
            }
            var selector = styleRule.SelectorText;
            if (string.IsNullOrEmpty(selector) || !IsPseudoElementSelector(selector)) continue;

            _pseudoElementRules.Add((selector, styleRule.Style));
            Current.LiftedPseudoElementRules[styleRule] = selector;
            // Only the PSEUDO-ELEMENT parts of a selector list are lifted out. A list that
            // mixes them with normal parts (`div p:first-letter, span { … }`) used to be
            // neutralized whole, so the normal part never reached the cascade and the span
            // rendered unstyled (first-letter-selector-011..014, first-line-selector-016,
            // first-letter-selector-028). The recorded entry keeps the ORIGINAL list, whose
            // per-part handling in TryExtractPseudoElementRule skips non-pseudo parts.
            var normalParts = SplitSelectorList(selector)
                .Select(p => p.Trim()).Where(p => p.Length > 0 && !IsPseudoElementSelector(p)).ToList();
            try { styleRule.SelectorText = normalParts.Count > 0 ? string.Join(", ", normalParts) : "lite-neutralized-pseudo-element"; }
            catch { /* read-only CSSOM: leave it; the element-level leak stays for this rule */ }
        }
    }

    /// <summary>
    /// True when a selector targets a pseudo-ELEMENT (::before, ::after, ::first-letter,
    /// ::first-line, including their legacy single-colon spellings). Deliberately does NOT match
    /// pseudo-classes such as <c>:first-child</c>, which merely share a prefix with
    /// <c>:first-letter</c>.
    /// </summary>
    private static bool IsPseudoElementSelector(string selector)
    {
        if (selector.Contains("::", StringComparison.Ordinal)) return true;
        foreach (var legacy in new[] { ":before", ":after", ":first-letter", ":first-line" })
        {
            var idx = selector.IndexOf(legacy, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) continue;
            // Must be the whole token: ":first-letter" matches, ":first-letters" does not.
            var end = idx + legacy.Length;
            if (end == selector.Length || !char.IsLetterOrDigit(selector[end]) && selector[end] != '-')
                return true;
        }
        return false;
    }

    /// <summary>Parses a declaration block, separating normal and !important declarations.
    /// §4.2 parsing errors: a declaration whose value is illegal for the property is ignored
    /// here, so an earlier valid declaration of the same property survives the cascade
    /// ('width: 0; width: -1px' computes to 0, not auto).</summary>
    internal static (Dictionary<string, string> Props, HashSet<string> Important) ParseDeclarations(string cssText)
    {
        var props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var important = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (property, value, isImportant) in EnumerateDeclarations(cssText))
        {
            props[property] = value;
            if (isImportant) important.Add(property);
        }
        return (props, important);
    }

    /// <summary>The legal declarations of a block in source order, duplicates included (see
    /// <see cref="ParseDeclarations"/>).</summary>
    internal static IEnumerable<(string Property, string Value, bool Important)> EnumerateDeclarations(string cssText)
    {
        if (string.IsNullOrEmpty(cssText)) yield break;

        foreach (var decl in SplitCssDeclarations(cssText))
        {
            var colon = decl.IndexOf(':');
            if (colon < 0) continue;
            var prop = decl[..colon].Trim().ToLowerInvariant();
            var raw = decl[(colon + 1)..].Trim();
            var importantCandidate = false;
            // "!important" may be written with whitespace after the bang ("! important"), which
            // is what the CSS 2.1 test suite does — matching the literal token alone missed it.
            if (raw.EndsWith("important", StringComparison.OrdinalIgnoreCase))
            {
                var head = raw[..^"important".Length].TrimEnd();
                if (head.EndsWith('!'))
                {
                    raw = head[..^1].TrimEnd();
                    importantCandidate = true;
                }
            }
            if (string.IsNullOrEmpty(raw) || IsIllegalPropertyValue(prop, raw)) continue;
            // A css-wide keyword on a SHORTHAND sets every longhand to it (§6.2.1: 'inherit'
            // is valid as the whole value of any property, shorthand included). Without the
            // expansion the keyword sits on a shorthand the keyword resolver cannot see
            // (PropertyTable tracks longhands), and the suite's "* { font: inherit }" reset
            // rules then leak the raw keyword into the font reads — font-family resolved to
            // the provisioned 'inherit' test font (white-space-normal-003's instruction
            // paragraph rendered in it), font-size/weight stayed unset.
            if (ShorthandLonghands.TryGetValue(prop, out var longhands) &&
                raw.Trim() is "inherit" or "initial" or "unset")
            {
                foreach (var longhand in longhands) yield return (longhand, raw, importantCandidate);
                continue;
            }
            yield return (prop, raw, importantCandidate);
        }
    }

    /// <summary>The longhands of a CSS 2.1 shorthand; none for any other property.</summary>
    internal static string[] LonghandsOf(string property) => ShorthandLonghands.GetValueOrDefault(property, []);

    /// <summary>CSS 2.1's shorthands and the PropertyTable longhands each expands to when its
    /// value is a css-wide keyword. Longhands the engine does not track are omitted — the
    /// keyword resolver would drop them anyway.</summary>
    private static readonly Dictionary<string, string[]> ShorthandLonghands = new(StringComparer.OrdinalIgnoreCase)
    {
        ["font"] = new[] { "font-family", "font-size", "font-variant", "font-weight", "font-style", "line-height" },
        ["background"] = new[] { "background-color", "background-image", "background-attachment", "background-position", "background-repeat" },
        ["list-style"] = new[] { "list-style-type", "list-style-position", "list-style-image" },
        ["margin"] = new[] { "margin-top", "margin-right", "margin-bottom", "margin-left" },
        ["padding"] = new[] { "padding-top", "padding-right", "padding-bottom", "padding-left" },
        ["border"] = new[]
        {
            "border-top-width", "border-right-width", "border-bottom-width", "border-left-width",
            "border-top-style", "border-right-style", "border-bottom-style", "border-left-style",
            "border-top-color", "border-right-color", "border-bottom-color", "border-left-color",
        },
        ["border-width"] = new[] { "border-top-width", "border-right-width", "border-bottom-width", "border-left-width" },
        ["border-style"] = new[] { "border-top-style", "border-right-style", "border-bottom-style", "border-left-style" },
        ["border-color"] = new[] { "border-top-color", "border-right-color", "border-bottom-color", "border-left-color" },
        ["border-top"] = new[] { "border-top-width", "border-top-style", "border-top-color" },
        ["border-right"] = new[] { "border-right-width", "border-right-style", "border-right-color" },
        ["border-bottom"] = new[] { "border-bottom-width", "border-bottom-style", "border-bottom-color" },
        ["border-left"] = new[] { "border-left-width", "border-left-style", "border-left-color" },
        ["outline"] = new[] { "outline-color", "outline-style", "outline-width" },
    };

    // Properties whose value grammar forbids negative lengths in CSS 2.1: width and
    // min/max-width (§10.4), height and min/max-height (§10.7), padding (§8.4),
    // border widths (§8.5.1), font-size (§15.7), line-height (§10.8.1), border-spacing
    // (§17.6.1) and outline-width (§18.4). A negative value is a parse error, not a
    // clamped computation.
    private static readonly HashSet<string> NonNegativeProperties = new(StringComparer.Ordinal)
    {
        "width", "min-width", "max-width",
        "height", "min-height", "max-height",
        "padding", "padding-top", "padding-right", "padding-bottom", "padding-left",
        "border-width", "border-top-width", "border-right-width", "border-bottom-width", "border-left-width",
        "outline-width", "font-size", "line-height", "border-spacing",
    };

    /// <summary>True when a value carries a negative number (<c>-1px</c>, <c>-10%</c>, or a
    /// bare negative <c>line-height</c>). <c>-0</c> equals 0 and stays legal; non-numeric
    /// leading dashes (vendor junk) are not lengths.</summary>
    internal static bool ContainsNegativeNumber(string value)
    {
        foreach (var token in value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.Length < 2 || token[0] != '-') continue;
            var end = 1;
            while (end < token.Length && (char.IsDigit(token[end]) || token[end] == '.')) end++;
            if (end > 1 &&
                double.TryParse(token[1..end], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var number) &&
                number > 0)
                return true;
        }
        return false;
    }

    private static bool IsIllegalPropertyValue(string prop, string value) =>
        NonNegativeProperties.Contains(prop) && ContainsNegativeNumber(value);

    /// <summary>
    /// Computes a CSS 2.1 §6.4.3 specificity score ((a &lt;&lt; 16) | (b &lt;&lt; 8) | c) for a
    /// compound/complex selector. Single-colon CSS 2.1 pseudo-elements (:before, :after,
    /// :first-letter, :first-line) count in c (element/pseudo-element), not b (pseudo-class).
    /// </summary>
    internal static int ComputeSpecificity(string selector)
    {
        int a = 0, b = 0, c = 0;
        int i = 0;
        while (i < selector.Length)
        {
            var ch = selector[i];
            if (ch == '#') { a++; i++; SkipIdent(selector, ref i); }
            else if (ch == '.' || ch == '[') { b++; i++; if (ch == '[') SkipTo(selector, ref i, ']'); else SkipIdent(selector, ref i); }
            else if (ch == ':')
            {
                i++;
                if (i < selector.Length && selector[i] == ':')
                {
                    c++;
                    i++;
                    SkipIdent(selector, ref i);
                }
                else
                {
                    var nameStart = i;
                    SkipIdent(selector, ref i);
                    var name = selector.AsSpan(nameStart, i - nameStart);
                    if (name.Equals("before", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("after", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("first-letter", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("first-line", StringComparison.OrdinalIgnoreCase))
                    {
                        c++;
                    }
                    else
                    {
                        b++;
                        if (i < selector.Length && selector[i] == '(') SkipTo(selector, ref i, ')');
                    }
                }
            }
            else if (char.IsLetter(ch)) { c++; SkipIdent(selector, ref i); } // type selector
            else i++; // combinators, '*', whitespace
        }
        return (Math.Min(a, 255) << 16) | (Math.Min(b, 255) << 8) | Math.Min(c, 255);
    }

    private static void SkipIdent(string s, ref int i)
    {
        while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '-' || s[i] == '_')) i++;
    }

    private static void SkipTo(string s, ref int i, char end)
    {
        while (i < s.Length && s[i] != end) i++;
        if (i < s.Length) i++;
    }

    private static IEnumerable<string> SplitSelectorList(string selectorText)
    {
        if (string.IsNullOrEmpty(selectorText)) yield break;
        int depth = 0, start = 0;
        for (int i = 0; i < selectorText.Length; i++)
        {
            if (selectorText[i] == '(') depth++;
            else if (selectorText[i] == ')') depth--;
            else if (selectorText[i] == ',' && depth == 0)
            {
                yield return selectorText[start..i];
                start = i + 1;
            }
        }
        yield return selectorText[start..];
    }
}
