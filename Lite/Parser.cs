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

internal static class Parser
{
    static Parser()
    {
        // EncodingSniffer registers this for byte decoding; unregistering AngleSharp's
        // EncodingMetaHandler (which also registered it) must not leave a fragment-only
        // parse without the legacy code pages.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    private const string UserAgentStylesheet = """
        div, section, article, header, footer, main, nav, aside, form, ul, ol, li, fieldset, figure, figcaption, address, details, summary, dialog { display: block; }
        label { display: inline; }
        center { display: block; text-align: center; }
        center table { margin-left: auto; margin-right: auto; }
        body { display: block; margin: 8px; }
        h1 { display: block; font-size: 2em; margin-top: 0.67em; margin-bottom: 0.67em; margin-left: 0px; margin-right: 0px; font-weight: bold; }
        h2 { display: block; font-size: 1.5em; margin-top: 0.83em; margin-bottom: 0.83em; margin-left: 0px; margin-right: 0px; font-weight: bold; }
        h3 { display: block; font-size: 1.17em; margin-top: 1em; margin-bottom: 1em; margin-left: 0px; margin-right: 0px; font-weight: bold; }
        h4 { display: block; font-size: 1em; margin-top: 1.33em; margin-bottom: 1.33em; margin-left: 0px; margin-right: 0px; font-weight: bold; }
        h5 { display: block; font-size: 0.83em; margin-top: 1.67em; margin-bottom: 1.67em; margin-left: 0px; margin-right: 0px; font-weight: bold; }
        h6 { display: block; font-size: 0.67em; margin-top: 2.33em; margin-bottom: 2.33em; margin-left: 0px; margin-right: 0px; font-weight: bold; }
        p { display: block; margin-top: 1em; margin-bottom: 1em; margin-left: 0px; margin-right: 0px; cursor: text; }
        h1, h2, h3, h4, h5, h6 { cursor: text; }
        a[href] { color: blue; text-decoration: underline; cursor: pointer; }
        img { display: inline; }
        marquee { display: inline-block; overflow: hidden !important; }
        input { display: inline-block; cursor: text; }
        input[type="checkbox"] { cursor: default; }
        button { display: inline-block; cursor: pointer; border-top-width: 1px; border-right-width: 1px; border-bottom-width: 1px; border-left-width: 1px; border-top-color: #a0a0a0; border-right-color: #a0a0a0; border-bottom-color: #a0a0a0; border-left-color: #a0a0a0; border-top-style: solid; border-right-style: solid; border-bottom-style: solid; border-left-style: solid; }
        strong, b { font-weight: bold; }
        em, i, cite, dfn { font-style: italic; }
        u, ins { text-decoration: underline; }
        s, del, strike { text-decoration: line-through; }
        small { font-size: 0.83em; }
        sub { font-size: 0.83em; vertical-align: sub; }
        sup { font-size: 0.83em; vertical-align: super; }
        mark { background-color: yellow; color: black; }
        code, kbd, samp, var, tt { font-family: monospace; }
        pre { display: block; font-family: monospace; white-space: pre; margin-top: 1em; margin-bottom: 1em; }
        blockquote { display: block; margin-top: 1em; margin-bottom: 1em; margin-left: 40px; margin-right: 40px; }
        hr { display: block; border-top-width: 1px; border-top-color: gray; margin-top: 0.5em; margin-bottom: 0.5em; }
        br { display: inline; }
        dl { display: block; margin-top: 1em; margin-bottom: 1em; }
        dt { display: block; font-weight: bold; }
        dd { display: block; margin-left: 40px; }
        ul, dir, menu { display: block; list-style-type: disc; margin-top: 1em; margin-bottom: 1em; margin-left: 0px; padding-left: 40px; }
        ol { list-style-type: decimal; margin-top: 1em; margin-bottom: 1em; margin-left: 0px; padding-left: 40px; }
        ul ul, ul ol, ol ul, ol ol { margin-top: 0px; margin-bottom: 0px; }
        form { display: block; margin-top: 0px; margin-bottom: 1em; }
        fieldset { margin-top: 0px; margin-bottom: 0px; margin-left: 2px; margin-right: 2px; }
        li { display: list-item; }
        table { display: table; border-collapse: separate; }
        thead { display: table-header-group; }
        tbody { display: table-row-group; }
        tfoot { display: table-footer-group; }
        tr { display: table-row; }
        td { display: table-cell; padding-top: 1px; padding-right: 1px; padding-bottom: 1px; padding-left: 1px; }
        th { display: table-cell; font-weight: bold; padding-top: 1px; padding-right: 1px; padding-bottom: 1px; padding-left: 1px; }
        textarea { display: inline-block; cursor: text; font-family: monospace; font-size: 13px; }
        select { display: inline-block; cursor: pointer; }
        progress { display: inline-block; }
        meter { display: inline-block; }
        datalist { display: none; }
        output { display: inline; }
        input[type="radio"] { cursor: pointer; }
        input[type="password"] { cursor: text; }
        input[type="number"] { cursor: text; }
        input[type="range"] { cursor: pointer; }
        abbr { text-decoration: underline; }
        address { display: block; font-style: italic; }
        q::before { content: open-quote; }
        q::after { content: close-quote; }
        head, script, style, noscript, meta, link, title, base { display: none; }
        """;

    // Tags that should not appear in the layout tree.
    // NOTE: TEMPLATE is intentionally NOT here — a <template> element IS in the DOM (so JS can reach
    // it), but it renders nothing (display:none) and its parsed content lives in an inert fragment
    // exposed as template.content (see the TEMPLATE clause in Traverse). HEAD and SCRIPT follow the
    // same rule: they are real DOM nodes (document.head, document.currentScript, script-element
    // bootstraps like getElementsByTagName('script')[0].parentNode.insertBefore) that never render.
    // SkipTags now only means "projects into the DOM but renders nothing": the tags below ARE
    // projected (tree-construction fidelity, document.head.children, …) and are kept invisible
    // through the UA stylesheet's display:none rules.
    private static readonly HashSet<string> SkipTags =
        ["STYLE", "NOSCRIPT", "META", "LINK", "TITLE"];

    /// <summary>The parser configuration every HTML parse path shares. Registers a scripting
    /// service so AngleSharp parses with the scripting flag ON (REC §8.2.5: &lt;noscript&gt;
    /// content parses as raw text and the in-head-noscript rules apply — the parse-fidelity
    /// corpus runs scripting-enabled). Lite executes scripts through its own loader; the
    /// service's evaluation entry point deliberately no-ops.
    /// The parse always receives an already-decoded Unicode string, so AngleSharp's
    /// <see cref="AngleSharp.Browser.EncodingMetaHandler"/> must not run: it treats a
    /// &lt;meta charset&gt; declaration as an encoding change over the re-encoded UTF-8 bytes,
    /// which either mojibakes non-ASCII text or forces the engine to rewrite the author's
    /// declaration before parsing (the html5lib tests19 cases measured that rewrite as a
    /// pipeline tree deviation). Encoding sniffing belongs to <see cref="EncodingSniffer"/>,
    /// before the string pipeline starts.</summary>
    internal static IConfiguration ParseConfiguration(int width, int height) => BaseParseConfiguration()
        .WithRenderDevice(new DefaultRenderDevice
        {
            DeviceWidth = width,
            DeviceHeight = height,
            ViewPortWidth = width,
            ViewPortHeight = height
        });

    /// <summary>Device-less variant for pre-page fragment parses (see ParseFragmentCore).</summary>
    private static IConfiguration ParseConfiguration() => BaseParseConfiguration().WithRenderDevice();

    private static IConfiguration BaseParseConfiguration() => Configuration.Default
        .Without<AngleSharp.Browser.IMetaHandler>()
        .WithCss()
        .With(new ParserScriptService());

    /// <summary>The scripting service the fork's parse loop calls when a parser-inserted script
    /// reaches the pause point. The fork pauses the tokenizer at every parser-inserted script
    /// (HandleScript → Prepare → WaitFor(RunScript)); this service decides what the pause does.
    /// With <see cref="ParseState.LiveParserScripts"/> unset it stays the historical no-op and
    /// the post-parse pump runs every script; with the flag set (parse-gate corpus runs, K1
    /// slice 1) inline parser-inserted classic scripts execute in position through the
    /// parse-phase engine, and document.write splices the live token stream. External scripts
    /// never reach the service (the fork has no loader, so the fetch produces no download) and
    /// defer/async park before Prepare returns, so both keep their post-parse buckets.</summary>
    private sealed class ParserScriptService : IScriptingService
    {
        public bool IsScripting => true;

        public bool SupportsType(string mimeType) => mimeType is "text/javascript" or "application/javascript"
            or "application/x-javascript" or "application/ecmascript" or "text/ecmascript" or "module";

        public Task EvaluateScriptAsync(IResponse response, ScriptOptions options,
            CancellationToken cancellationToken)
        {
            if (!Current.LiveParserScripts) return Task.CompletedTask;
            if (Current.IsFragment) return Task.CompletedTask;
            var scriptEl = options.Element as IElement;
            if (scriptEl is null || Current.LiveExecutedScripts.Contains(scriptEl)) return Task.CompletedTask;
            // A written script the sync flush already executed (WPT script_002): the tokenizer
            // tree-builds the element later and HandleScript reaches the service again — skip
            // by the source-text mark and release the count.
            var elementCode = scriptEl.TextContent ?? "";
            // Skip only — the collector owns the decrement (one per written occurrence); both
            // passes must see the mark for the same occurrence or the pump re-runs the script.
            if (Current.SyncExecutedScriptTexts.TryGetValue(elementCode, out var pending) && pending > 0)
                return Task.CompletedTask;
            var type = scriptEl.GetAttribute("type");
            if (string.Equals(type, "module", StringComparison.OrdinalIgnoreCase)) return Task.CompletedTask;
            if (Current.Sandboxed && !Current.InheritedSandbox.Contains("allow-scripts"))
                return Task.CompletedTask;
            // Only scripts of the document THIS flagged parse owns: the fork's iframe machinery
            // parses an iframe's srcdoc content into its own child context synchronously during
            // the embedder's parse (SetupElement → FrameRequestProcessor), and those duplicate
            // documents' scripts must never run here — the host's Traverse-side child parse is
            // authoritative and executes on the child's own engine.
            if (!ReferenceEquals(options.Document?.Context, Current.ParseContext))
                return Task.CompletedTask;
            string code;
            try
            {
                using var reader = new System.IO.StreamReader(response.Content, System.Text.Encoding.UTF8);
                code = reader.ReadToEnd();
            }
            catch
            {
                return Task.CompletedTask;
            }
            if (string.IsNullOrWhiteSpace(code)) return Task.CompletedTask;
            try
            {
                var engine = EnsureParsePhaseEngine(options.Document);
                engine.ExecuteLiveParserScript(scriptEl, code, _documentBaseUrl ?? _baseUrl ?? "");
                Current.LiveExecutedScripts.Add(scriptEl);
            }
            catch (Exception ex)
            {
                // The fork tracks engine faults on the context without letting them break the
                // parse; a failed live script must not either (the pump skips it either way).
                options.Document.Context.TrackError(ex);
            }
            return Task.CompletedTask;
        }
    }

    /// <summary>The parse-phase engine: created on the first live script of a flagged parse, over
    /// a minimal root whose DOM access projects the mid-parse tree lazily
    /// (<see cref="DocumentState.ForDomNode"/>). It is discarded with the parse state; the
    /// post-parse pipeline builds the real engine exactly as before, and the parse-gate dumps
    /// read the AngleSharp tree, so the projection identity divergence costs nothing here.</summary>
    private static JsEngine EnsureParsePhaseEngine(IDocument document)
    {
        if (Current.ParsePhaseEngine is { } engine) return engine;
        var address = _documentBaseUrl ?? _baseUrl ?? "";
        var docState = new DocumentState(document, address, address, [])
            { ParserContext = Current, Session = Session, Charset = Current.Charset, MediaType = Current.MediaType };
        var rootElement = document.DocumentElement ?? throw new InvalidOperationException(
            "The live parse reached a script before the document element existed.");
        var root = new LayoutNode(null, "HTML", string.Empty, ComputeCurrentStyleFor(rootElement))
            { DocumentState = docState };
        // The JsDocument facade adopts a backing document only when the root's DomNode IS the
        // source document's document element (see JsDocument's ctor): without this the DOM
        // queries fall back to the (empty) projection walk and every mid-parse getElementById
        // miss behaves like a script that never touched the tree.
        root.DomNode = rootElement;
        docState.Bind(root);
        engine = JsEngine.Create(root, Current.ViewportWidth, Current.ViewportHeight, docState);
        docState.Engine = engine;
        engine.LiveParserMode = true;
        Current.ParsePhaseEngine = engine;
        // A frame parse wires its parent browsing context BEFORE the parse runs (HTML: the
        // nested context exists, with its parent relationship, before any of the child
        // document's scripts) — the child's first live script must see parent/top/frameElement.
        if (Current.PendingParentEngine is { } parentEngine && Current.PendingFrameNode is { } frameNode)
            engine.SetParentContext(parentEngine, Scripting.Dom.JsElement.For(parentEngine.RawEngine, frameNode));
        return engine;
    }

    /// <summary>The live write's sync flush (WPT document-write/script_002: "document.write
    /// script executed synchronously" — a script element in the written markup runs before the
    /// writing script's next statement). The written text was already spliced into the token
    /// stream at the insertion point; this pass scans it for COMPLETE script elements and runs
    /// each one now, jumping the fork source's index past the script's own text first so a
    /// write INSIDE it lands after it in the stream (mirroring the fork's per-script
    /// save/restore at HandleScript). The fork's post-execution index restore then makes the
    /// tokenizer re-read the whole written span: the tree grows in place and the service skips
    /// the already-run scripts by their SyncExecutedScriptTexts mark. Incomplete scripts (a
    /// close tag the following source completes) are NOT sync-executed — the tokenizer reaches
    /// them with their full text and the service runs them then, after the writing script.</summary>
    internal static void FlushWrittenScriptsSync(Scripting.JsEngine engine, AngleSharp.Dom.IDocument forkDoc, string written, int insertPoint)
    {
        if (string.IsNullOrEmpty(written) || !written.Contains("script", StringComparison.OrdinalIgnoreCase)) return;
        var source = forkDoc.Source;
        var p = insertPoint;
        var baseUrl = _documentBaseUrl ?? _baseUrl ?? "";
        var delta = 0L;
        var cursor = 0;
        while (cursor < written.Length)
        {
            var open = written.IndexOf("<script", cursor, StringComparison.OrdinalIgnoreCase);
            if (open < 0) return;
            var gt = written.IndexOf('>', open);
            if (gt < 0) return;
            var close = written.IndexOf("</script", gt, StringComparison.OrdinalIgnoreCase);
            if (close < 0) return;
            var closeEnd = written.IndexOf('>', close);
            if (closeEnd < 0) return;
            var code = written[(gt + 1)..close];
            if (Environment.GetEnvironmentVariable("LITE_TRACE_MSG") == "1")
                Console.WriteLine($"[sync-flush] code='{code}' marksBefore={string.Join(";", Current.SyncExecutedScriptTexts.Select(kv => kv.Key + "=" + kv.Value))}");
            source.Index = p + closeEnd + 1 + (int)delta;
            Current.SyncExecutedScriptTexts[code] =
                (Current.SyncExecutedScriptTexts.TryGetValue(code, out var n) ? n : 0) + 1;
            var before = Current.SyncFlushInserted;
            engine.ExecuteWrittenScriptCode(code, baseUrl);
            delta += Current.SyncFlushInserted - before;
            cursor = closeEnd + 1;
        }
    }

    /// <summary>The live write's splice reports its length so an enclosing sync flush can
    /// track how far the interleaved writes shift the written spans (see FlushWrittenScriptsSync).</summary>
    internal static void NoteSyncFlushInsert(int length) => Current.SyncFlushInserted += length;

    internal sealed record ScriptRecord(string? Code, string Url, bool IsModule = false, bool Inline = false,
        string? CrossOrigin = null, string? RequestedUrl = null, LayoutNode? Node = null,
        string? Continuation = null);

    internal sealed class ParseState
    {
        internal BrowserSession? Session;
        internal string? BaseUrl, DocumentBaseUrl;
        /// <summary>The exact source text handed to the DOM parser: document.write needs the
        /// raw suffix that follows a parser-inserted script (the parse-time writes splice
        /// into the live token stream).</summary>
        internal string? Source;
        /// <summary>The canonical name of the encoding the document bytes were decoded with
        /// (Encoding Standard name column): document.characterSet/inputEncoding/charset.</summary>
        internal string Charset = EncodingNames.Utf8;
        /// <summary>The response MIME type (see DocumentState.MediaType).</summary>
        internal string? MediaType;
        /// <summary>Cursor into <see cref="Source"/>: scripts are collected in document order,
        /// so each one consumes the next source span (its start tag through its end tag).</summary>
        internal int SourceCursor;
        internal IDocument? Document;
        internal int ViewportWidth = 800, ViewportHeight = 600, InlineModuleCounter;
        /// <summary>§12.3.2 quote nesting depth, advanced in document order by every
        /// open-quote/no-open-quote and close-quote/no-close-quote.</summary>
        internal int QuoteDepth;
        internal bool Verbose, IsFragment;
        /// <summary>True when the document was served as XML (application/xhtml+xml and
        /// friends): type selectors match case-sensitively per CSS 2.1 §5.1.</summary>
        internal bool IsXmlDocument;
        internal readonly List<ScriptRecord> PendingScripts = [], DeferredScripts = [], AsyncScripts = [];
        /// <summary>The sandboxing flag set this page inherited from its hosting frame (empty
        /// when unsandboxed) — nested iframes union it into their own parsed set.</summary>
        internal HashSet<string> InheritedSandbox = new(StringComparer.Ordinal);
        internal readonly Dictionary<string, List<int>> Counters = new();
        /// <summary>The counter instances each open element pushed (innermost last); an implicit
        /// counter-reset (§12.4.1) joins the enclosing element's list, so it ends with the
        /// scope of the element's parent rather than living for the rest of the document.</summary>
        internal readonly Stack<List<string>> CounterScopes = new();
        internal readonly List<CssRule> CssRules = [];
        internal readonly Dictionary<string, (string Value, int Count)> RawBackgrounds = new(StringComparer.Ordinal);
        internal readonly Dictionary<string, (string Value, int Count)> RawListStyles = new(StringComparer.Ordinal);
        internal readonly List<(string Selector, ICssStyleDeclaration Style)> PseudoElementRules = [];
        /// <summary>The injected UA style sheet element and the host-provided user style sheet
        /// elements: they decide each collected rule's cascade origin (CSS 2.1 §6.4.1).</summary>
        internal IElement? UaStyleElement;
        internal List<IElement> UserStyleElements = [];
        /// <summary>Style sheets suspended out of the cascade (style.disabled, host controls):
        /// their text is parked here while the element renders an empty sheet. AngleSharp drops
        /// disabled sheets from its collection but keeps serving cached computed reports, so
        /// suspension must change the sheet content the cache is keyed on.</summary>
        internal Dictionary<IElement, string> SuspendedSheetTexts = new();
        internal HashSet<IElement> SuspendedSheets = [];
        /// <summary>The rules of each suspended sheet, captured at suspension time: the
        /// recascade retracts exactly the properties these rules set on each element, because
        /// the AngleSharp style store never invalidates its parse-time computed reports.</summary>
        internal Dictionary<IElement, List<CssRule>> SuspendedRuleSnapshots = new();
        /// <summary>K1 slice 1: when set (parse-gate corpus runs), parser-inserted INLINE classic
        /// scripts execute in position through the fork's live pause path and document.write
        /// splices the live token stream. Real pages keep the post-parse execution model until
        /// the K1 projection sweep unifies the parse-phase and render projections.</summary>
        internal bool LiveParserScripts;
        /// <summary>Whether this parse carries a sandboxing flag set AT ALL (HTML §6.5): an
        /// EMPTY set is the strongest sandbox — nothing is allowed — and must be distinguishable
        /// from an unsandboxed page, whose set is also empty. The live-script gate reads this.</summary>
        internal bool Sandboxed;
        /// <summary>The browsing context THIS parse runs in. The fork parses an iframe's srcdoc
        /// content into its own child context SYNCHRONOUSLY during the embedder's parse
        /// (HtmlFrameElementBase.SetupElement → FrameRequestProcessor), so a flagged parse sees
        /// service calls for scripts of documents it does not own — the live-script gate reads
        /// the context identity and skips those (the host's Traverse-side child parse is
        /// authoritative and runs on the child's own engine).</summary>
        internal AngleSharp.IBrowsingContext? ParseContext;
        /// <summary>The parser-inserted inline scripts that already executed live during this
        /// parse: CollectScript skips them so the post-parse pump never re-runs them.</summary>
        internal HashSet<IElement> LiveExecutedScripts = [];
        /// <summary>The parse-phase engine created on the first live script of this parse
        /// (discarded with the state; see EnsureParsePhaseEngine).</summary>
        internal JsEngine? ParsePhaseEngine;
        /// <summary>Frame-parse parameters stashed so the parse-phase engine wires its parent
        /// browsing context BEFORE the first live script runs (HTML: a nested browsing context
        /// exists, with its parent relationship, before any of the child document's scripts).
        /// Without the early wiring the child's first live script sees `parent === window`.</summary>
        internal JsEngine? PendingParentEngine;
        internal LayoutNode? PendingFrameNode;
        /// <summary>Inline script sources the live write's sync flush already executed (WPT
        /// document-write/script_002: a written script runs before the writing script's next
        /// statement). When the tokenizer later tree-builds the written element and HandleScript
        /// reaches the service, a positive count skips the re-execution and is decremented.
        /// Count-keyed on the source text: a written script's tokenizer-built element is a
        /// DIFFERENT object from the sync pass's source span.</summary>
        internal Dictionary<string, int> SyncExecutedScriptTexts = new(StringComparer.Ordinal);
        /// <summary>Running total of characters the live writes spliced into the stream. The
        /// sync flush reads the delta around each script's execution: a write INSIDE a
        /// sync-executed script shifts every later span, so the next script's insertion-point
        /// jump must account for it (the fork's index restore re-reads from the original
        /// insertion point, so only relative positions matter).</summary>
        internal long SyncFlushInserted;
    }

    [ThreadStatic] private static ParseState? _current;
    private static ParseState Current { get => _current ??= new(); set => _current = value; }
    /// <summary>Whether the document being parsed was served as XML; type selectors match
    /// case-sensitively there (CSS 2.1 §5.1). Read by the selector engine.</summary>
    internal static bool IsXmlDocument => Current.IsXmlDocument;
    private static string? _baseUrl { get => Current.BaseUrl; set => Current.BaseUrl = value; }
    internal static string? BaseUrl => _baseUrl;
    /// <summary>Base URL for resolving relative references — equals the document URL unless
    /// a &lt;base href&gt; element overrides it.</summary>
    private static string? _documentBaseUrl { get => Current.DocumentBaseUrl; set => Current.DocumentBaseUrl = value; }
    // Classic scripts that run "in document position" during parse: inline scripts and external
    // (src) scripts without defer/async. Executed in document order, before deferred/async.
    private static List<ScriptRecord> _pendingScripts => Current.PendingScripts;
    // External classic scripts marked `defer` — executed after parsing, in document order.
    private static List<ScriptRecord> _deferredScripts => Current.DeferredScripts;
    // External classic scripts marked `async` — executed on the task queue, not in any order.
    private static List<ScriptRecord> _asyncScripts => Current.AsyncScripts;
    private static int _inlineModuleCounter { get => Current.InlineModuleCounter; set => Current.InlineModuleCounter = value; }
    private static BrowserSession Session => Current.Session ??= new BrowserSession();

    /// <summary>The live AngleSharp document from the last page load, kept alive so that
    /// innerHTML fragments can be parsed with the page's full stylesheet cascade.</summary>
    internal static IDocument? Document { get => Current.Document; private set => Current.Document = value; }


    /// <summary>Suppresses per-element debug logging during fragment (innerHTML) parsing.</summary>
    private static bool _verbose { get => Current.Verbose; set => Current.Verbose = value; }
    internal static int ViewportWidth { get => Current.ViewportWidth; private set => Current.ViewportWidth = value; }
    internal static int ViewportHeight { get => Current.ViewportHeight; private set => Current.ViewportHeight = value; }

    // CSS counter state maintained during document-order traversal.
    // A stack per counter name (CSS 2.1 §12.4): counter-reset pushes a new nested instance,
    // popped when its element's subtree is left; counters(name, sep) joins the whole stack.
    private static Dictionary<string, List<int>> _counters => Current.Counters;

    internal static LayoutNode TraverseHtml(string address, int viewportWidth = 800, int viewportHeight = 600)
        => TraversePage(new NavigationRequest(address), viewportWidth, viewportHeight).Root;

    /// <summary>Loads a document through the window's HTTP session, preserving cookies on redirects.</summary>
    internal static Page TraversePage(NavigationRequest request, int viewportWidth = 800, int viewportHeight = 600,
        BrowserSession? session = null, Lite.Scripting.Dom.SessionHistory? sessionHistory = null)
    {
        Current = new ParseState { Session = session ?? new BrowserSession() };
        _baseUrl = request.Url;
        _documentBaseUrl = request.Url;
        _pendingScripts.Clear();
        _deferredScripts.Clear();
        _asyncScripts.Clear();
        _inlineModuleCounter = 0;
        _counters.Clear();
        ViewportWidth = viewportWidth;
        ViewportHeight = viewportHeight;

        var config = ParseConfiguration(viewportWidth, viewportHeight).WithXml();

        using var message = new HttpRequestMessage(new System.Net.Http.HttpMethod(request.Method), request.Url);
        if (request.Body is not null)
        {
            var body = new ByteArrayContent(Encoding.UTF8.GetBytes(request.Body));
            body.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse(
                request.ContentType ?? "application/x-www-form-urlencoded");
            message.Content = body;
        }
        using var response = Session.Client.Send(message);
        var address = response.RequestMessage?.RequestUri?.AbsoluteUri ?? request.Url;
        // REC §8.2.2.1: the document bytes are decoded by the encoding-sniffing algorithm
        // (BOM, then the transport charset, then the 1024-byte meta prescan, then Lite's
        // implementation-defined UTF-8 default, with the late-declaration restart).
        var (html, charset) = EncodingSniffer.DecodeDocumentWithEncoding(
            response.Content.ReadAsByteArrayAsync().Result,
            response.Content.Headers.ContentType?.CharSet);
        Current.Charset = charset;
        if (!response.IsSuccessStatusCode)
        {
            // A browser renders the server's error body (search engines rate-limit with HTML
            // interstitials) instead of failing the load; surface the status as a diagnostic.
            Session.Diagnostics.Enqueue($"http {(int)response.StatusCode} {address}");
            Console.WriteLine($"[HTTP {(int)response.StatusCode}] {address}");
            if (html.Length == 0)
                response.EnsureSuccessStatusCode();
        }
        var mediaType = response.Content.Headers.ContentType?.MediaType;
        Current.MediaType = mediaType;
        Current.IsXmlDocument = mediaType is "application/xhtml+xml" or "text/xml" or "application/xml";
        // The XML parser mirrors the HTML one: it re-encodes the string content and honors
        // the XML declaration's encoding pseudo-attribute over those bytes. The string was
        // already decoded with the transport charset (§4.4: HTTP wins), so the declaration
        // now describes OUR bytes — align it with UTF-8 or a non-UTF-8 transport charset
        // double-decodes every non-ASCII attribute (character-encoding-003..016). The HTML
        // parser's <meta charset> handler is unregistered in ParseConfiguration for the same
        // reason, so the author's declaration is left intact in the tree.
        if (Current.IsXmlDocument)
            html = AlignXmlDeclarationCharset(html, "utf-8");
        var document = OpenDocument(config, response, address, html, mediaType);
        _baseUrl = address;
        _documentBaseUrl = address;
        return ParseOpenedDocument(document, address, viewportWidth, viewportHeight, sessionHistory: sessionHistory);
    }

    /// <summary>Opens the response body as a document, dispatching on the response's MIME
    /// type: XML types (XHTML 1.0 tests serve application/xhtml+xml) parse with the XML
    /// parser, whose case sensitivity, CDATA style text, self-closing syntax, and
    /// well-formedness handling all differ from the HTML parser. Everything else parses
    /// as HTML. The request's MIME type must be restated because Content() defaults it to
    /// text/html and the document factory dispatches on it.</summary>
    private static IDocument OpenDocument(IConfiguration config, HttpResponseMessage response,
        string address, string html, string? mediaType)
    {
        html = NormalizeImportantBangs(html);
        Current.Source = html;
        Current.SourceCursor = 0;
        var context = BrowsingContext.New(config.WithOnly<IDocumentFactory>(new XmlDispatchDocumentFactory()));
        return context.OpenAsync(req =>
        {
            req.Address(address);
            req.Content(html);
            if (mediaType is not null)
                req.Header("Content-Type", mediaType);
        }).Result;
    }

    /// <summary>The child-document variant of <see cref="OpenDocument"/>: the context is already
    /// built (an XML media type selects the XML parser).</summary>
    private static IDocument OpenDocument(IBrowsingContext context, string address, string html, string? mediaType) =>
        context.OpenAsync(req =>
        {
            req.Address(address);
            req.Content(html);
            if (mediaType is not null)
                req.Header("Content-Type", mediaType);
        }).Result;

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
    /// <summary>The pseudo-classes whose match follows the live interaction state.</summary>
    private static readonly Regex DynamicStateRegex =
        new(":(hover|focus|active)\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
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

    internal static void OnStyleSheetToggled(IElement styleElement)
    {
        var document = styleElement.Owner ?? Document;
        if (document is null) return;
        CollectCssRules(document);
        if (Current.Document == document)
            Current.Session?.AttachedDocumentState?.RefreshStyleRules([.. CssRules]);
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

    private static Page ParseOpenedDocument(IDocument document, string address, int viewportWidth, int viewportHeight,
        JsEngine? parentEngine = null, LayoutNode? frameNode = null, HashSet<string>? sandboxFlags = null,
        Lite.Scripting.Dom.SessionHistory? sessionHistory = null)
    {
        Document = document;

        // <base href> overrides the base used for resolving relative URLs (not the document URL).
        if (document.QuerySelector("base[href]")?.GetAttribute("href") is { Length: > 0 } baseHref &&
            Uri.TryCreate(new Uri(address), baseHref, out var resolvedBase))
            _documentBaseUrl = resolvedBase.AbsoluteUri;

        var head = document.Head ?? document.DocumentElement;

        // Track the UA and user style sheets that InjectOriginSheetsDom inserted into the
        // parsed document: every sheet is registered before CollectCssRules, so the document
        // order the cascade sees matches the DOM (UA < user < author). The marker attributes
        // come off once tracked so the DOM carries no engine fingerprints.
        InjectOriginSheetsDom(document);
        foreach (var el in document.QuerySelectorAll("style[data-lite-origin]").ToList())
        {
            var origin = el.GetAttribute("data-lite-origin");
            if (origin == "ua") Current.UaStyleElement = el;
            else if (origin == "user") Current.UserStyleElements.Add(el);
            MarkCascadeOrigin(el);
            el.RemoveAttribute("data-lite-origin");
        }

        // The user may disable author influence entirely (a normative UA conformance point) and
        // may select a preferred named set among alternate style sheets (HTML4 §14.3): both are
        // expressed by disabling sheets, which the cascade and CollectCssRules honor.
        ApplyUserAgentSheetControls(document);

        // Eagerly fetch and inline all <link rel="stylesheet"> files so that
        // ComputeCurrentStyle() sees the fully-cascaded styles synchronously. The rel is a
        // space-separated token set (HTML4 §14.3 / §6.12): alternate stylesheets belong to a
        // named set — the selected set's sheets are fetched and applied, every other
        // alternate is skipped (ApplyUserAgentSheetControls also disables its CSSOM sheet).
        foreach (var link in document.QuerySelectorAll("link[rel~='stylesheet']"))
        {
            var rel = link.GetAttribute("rel") ?? "";
            var isAlternate = rel.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Any(t => t.Equals("alternate", StringComparison.OrdinalIgnoreCase));
            if (isAlternate)
            {
                var selectedSet = Session?.SelectedStyleSheetSet;
                var title = link.GetAttribute("title");
                if (selectedSet is not { Length: > 0 } ||
                    string.IsNullOrEmpty(title) ||
                    !title.Equals(selectedSet, StringComparison.OrdinalIgnoreCase))
                    continue;
            }
            var href = link.GetAttribute("href");
            if (string.IsNullOrEmpty(href)) continue;
            try
            {
                string css;
                string cssBase;
                // The referrer charset is the encoding the ENGINE decided for the document
                // (Current.Charset) - not AngleSharp's IDocument.CharacterSet, which for XML
                // servings reports the XML declaration's own label, leaving the sheet decoding
                // a different encoding than the document's class attribute was read with
                // (character-encoding-010/011's selector mismatch).
                var sheetCharset = Current.Charset;
                if (DataUri.IsDataUri(href))
                {
                    if (!DataUri.TryDecodeText(href, out css, out _)) continue;
                    cssBase = _documentBaseUrl ?? _baseUrl ?? "";
                }
                else
                {
                    var cssUrl = ResolveUrl(href);
                    if (cssUrl is null) continue;
                    // §4.4 also consults the linking element's charset attribute and, failing
                    // that, the referring document's own encoding.
                    css = FetchCssText(cssUrl, link.GetAttribute("charset"), Current.Charset,
                                       out sheetCharset);
                    cssBase = cssUrl;
                }
                css = InlineImports(css, cssBase, sheetCharset);
                var styleEl = document.CreateElement("style");
                styleEl.TextContent = css;
                head.AppendChild(styleEl);
            }
            catch (Exception ex)
            {
                Session.Diagnostics.Enqueue($"css {href}: {ex.Message}");
                Console.WriteLine($"[CSS load error] {href}: {ex.Message}");
            }
        }

        // Decode HTML entities in author <style> text. Per HTML5, <style> is a raw-text element
        // (its content is never entity-decoded by an HTML parser) — but these vendored CSS2.1
        // reftests are authored as XHTML, where <style> content is normal PCDATA and a real
        // browser (parsing them as application/xhtml+xml) decodes it. Without this, a combinator
        // written as "body &gt; div" reaches the CSS parser as the literal, meaningless token
        // "&gt;" and the selector silently misbehaves. A style block with no entities is unchanged.
        // Strip XML CDATA markers for the same reason: an XHTML author writes
        //   <style type="text/css"><![CDATA[ ... ]]></style>
        // and the XML parser removes the wrapper before the CSS parser ever sees it. Parsed as
        // text/html, <style> is raw text, so the literal "<![CDATA[" is handed to the CSS parser,
        // which cannot tokenise it and drops the rules that follow. ~19% of the vendored CSS 2.1
        // corpus is authored this way. The markers are not valid CSS in any context, so removing
        // them unconditionally is safe; the common legacy "/* <![CDATA[ */ ... /* ]]> */" form
        // just leaves behind empty comments.
        // XML documents (application/xhtml+xml): AngleSharp.Xml builds generic elements
        // without the HTML style-sheet hookup, so parsed-in <style> elements never register
        // a CSSOM sheet and CollectCssRules sees nothing (the injected UA sheet registers
        // through the dynamic path). Rebuild each parsed style element as a fresh element,
        // which does register; attributes and text are copied verbatim.
        if (Current.IsXmlDocument)
        {
            foreach (var styleEl in document.QuerySelectorAll("style").ToList())
            {
                var replacement = document.CreateElement("style");
                foreach (var attr in styleEl.Attributes)
                    replacement.SetAttribute(attr.Name, attr.Value);
                replacement.TextContent = styleEl.TextContent;
                styleEl.Parent?.InsertBefore(replacement, styleEl);
                styleEl.Parent?.RemoveChild(styleEl);
                // Keep origin tracking pointing at the live element.
                if (Current.UaStyleElement == styleEl) Current.UaStyleElement = replacement;
                for (var u = 0; u < Current.UserStyleElements.Count; u++)
                    if (Current.UserStyleElements[u] == styleEl) Current.UserStyleElements[u] = replacement;
                MarkCascadeOrigin(replacement);
            }
        }

        foreach (var styleEl in document.QuerySelectorAll("style"))
        {
            var text = styleEl.TextContent;
            var cleaned = System.Net.WebUtility.HtmlDecode(text)
                .Replace("<![CDATA[", string.Empty, StringComparison.Ordinal)
                .Replace("]]>", string.Empty, StringComparison.Ordinal);
            cleaned = NormalizeSignedZero(cleaned);
            cleaned = NormalizeColorRanges(cleaned);
            if (cleaned != text) styleEl.TextContent = cleaned;
        }

        // Process @import in author <style> elements (skip the UA sheet, which has none).
        // The importing sheet is embedded: its referrer charset is the DOCUMENT's encoding
        // (§4.4 tier 4), the same value the <link> path hands its imports. Dropping it left
        // an inline import decoding UTF-8 and mismatching a Shift_JIS document's own class
        // attribute (at-charset-012).
        foreach (var styleEl in document.QuerySelectorAll("style"))
        {
            var text = styleEl.TextContent;
            if (text.Contains("@import", StringComparison.OrdinalIgnoreCase))
                styleEl.TextContent = InlineImports(text, _documentBaseUrl ?? _baseUrl ?? "", Current.Charset);
        }

        // §4.2 parsing errors: drop illegal declarations from the sheet text after import
        // inlining (so imported sheets are covered) — see DropIllegalDeclarations.
        foreach (var styleEl in document.QuerySelectorAll("style"))
        {
            var text = styleEl.TextContent;
            if (!text.Contains('-')) continue;
            var filtered = DropIllegalDeclarations(text);
            if (filtered != text) styleEl.TextContent = filtered;
        }

        // Collect @keyframes from all stylesheets before traversing the DOM
        AnimationRegistry.Clear();
        CollectKeyframes(document);

        // Collect @font-face rules and load custom fonts
        FontRegistry.Clear();
        CollectFontFaces(document);

        // Lift ::before/::after/::first-letter/::first-line rules out of the sheets BEFORE any
        // element style is computed — AngleSharp would otherwise match them against the element
        // itself. They are re-applied per element inside Traverse.
        NeutralizePseudoElementRules(document);

        // Collect all CSS rules for dynamic class-based style re-evaluation — and, before the
        // traversal, so it can ask which elements declare their own 'font-size'.
        CollectCssRules(document);

        var root = Traverse(document.DocumentElement, 0, DefaultFontSizePx);

        // Always create the JS engine so inline onclick/on* handlers work,
        // even when there are no external or inline script blocks. A parse-phase engine
        // (K1 slice 2a: the live parser-inserted scripts created one mid-parse) is ADOPTED
        // instead of replaced, so everything those scripts registered — globals, event
        // handlers, timers — stays live on the page's engine.
        var state = new DocumentState(document, address, _documentBaseUrl ?? address, CssRules.ToArray())
        { ParserContext = Current, Session = Session, Charset = Current.Charset, MediaType = Current.MediaType };
        Session?.Attach(state);
        var jsEngine = Current.ParsePhaseEngine is { } liveEngine
            ? liveEngine.Adopt(root, state)
            : JsEngine.Create(root, viewportWidth, viewportHeight, state);
        // The sandbox enforcement reads the flags mid-parse (the script pump gates on them),
        // so the engine carries the set before any script executes.
        jsEngine.SandboxFlags = sandboxFlags;
        // The browsing context's shared session history adopts this document before any
        // script runs, so history.length/state read the context's list from the start.
        sessionHistory?.AdoptFor(jsEngine, address);
        var page = new Page
        {
            Root = root,
            Engine = jsEngine,
            Document = document,
            BaseUrl = _documentBaseUrl,
            ViewportWidth = viewportWidth,
            ViewportHeight = viewportHeight,
            SandboxFlags = sandboxFlags,
        };
        if (parentEngine is not null && frameNode is not null)
        {
            frameNode.ChildPage = page;
            jsEngine.SetParentContext(parentEngine,
                Scripting.Dom.JsElement.For(parentEngine.RawEngine, frameNode));
        }
        QueueParsedDetailsNotifications(root, jsEngine);
        QueueParsedDetailsNotifications(root, jsEngine);

        // The body's link presentational hint paints its anchors (HTML §15.3.2): the anchor
        // consumption runs as a POST-TRaverse pass because a node's Parent link is unset
        // while its own hints run inside Traverse (hints fire before AddChild links it).
        ApplyLinkColorHints(root);

        // Now that the parent engine exists, wire each nested <iframe>'s child context
        // (parent/top/frameElement) and queue its load event. Done before the parent's scripts run
        // so they can immediately use iframe.contentWindow.
        WireChildFrames(root, jsEngine);

        // Start playback for any autoplaying <audio>/<video> (creates the backend + fires events).
        StartAutoplayMedia(root, jsEngine);

        // 1) In-position classic scripts (inline + external without defer/async), in document order.
        //    document.write() during these appends to the body (see JsDocument.write).
        //    A sandboxed page without the allow-scripts flag parses but never runs script
        //    (HTML §6.5.3) — none of the load pipeline's executions happen.
        var sandboxAllowsScripts = jsEngine.SandboxAllowsScripts;
        foreach (var script in _pendingScripts)
            if (sandboxAllowsScripts)
            {
                jsEngine.CurrentScriptContinuation = script.Continuation;
                try { jsEngine.Execute(script.Code!, script.Url, script.RequestedUrl); }
                finally
                {
                    jsEngine.CurrentScriptContinuation = null;
                    jsEngine.DocumentFacade.FlushParserWrites(script.Node);
                }
            }

        jsEngine.MarkDocumentInteractive();

        // Snapshot document-owned work before asynchronous completions can overlap another parse.
        var deferred = _deferredScripts.ToArray();
        var asyncScripts = _asyncScripts.ToArray();
        var remainingAsync = asyncScripts.Length;
        var deferredDone = false;
        var loaded = false;
        var bodyNode = FindFirst(root, n => n.TagName == "BODY");
        var onloadCode = bodyNode?.Attributes.GetValueOrDefault("onload");
        void FinishLoad()
        {
            if (loaded || !deferredDone || remainingAsync != 0) return;
            loaded = true;
            if (onloadCode is not null && sandboxAllowsScripts) jsEngine.Execute(onloadCode);
            jsEngine.DispatchLoad();
        }
        foreach (var script in asyncScripts)
            if (sandboxAllowsScripts)
                jsEngine.EnqueueMacrotask(() => jsEngine.RunDeferredScripts([script], () => { remainingAsync--; FinishLoad(); }));
        if (sandboxAllowsScripts)
            jsEngine.RunDeferredScripts(deferred, () =>
            {
                deferredDone = true;
                jsEngine.DispatchDomContentLoaded();
                FinishLoad();
            });
        else
        {
            deferredDone = true;
            jsEngine.DispatchLoad();
        }

        return page;
    }

    /// <summary>HTML §15.3.2: every anchor inside a body carrying a link presentational
    /// attribute takes that color (force-overriding the UA sheet's blue, which is exactly
    /// what the presentational tier means; author CSS beats it through the normal cascade).
    /// Runs post-traverse so the ancestor chain is wired.</summary>
    private static void ApplyLinkColorHints(LayoutNode root)
    {
        string? bodyLink = null;
        void Walk(LayoutNode node)
        {
            if (bodyLink is null && node.TagName == "BODY" &&
                node.StyleOverrides.TryGetValue("__link-color", out var found))
                bodyLink = found;
            // An author declaration of any tier outranks the presentational hint, so only
            // stamp the override when the anchor has no color from the cascade already.
            if (node.TagName == "A" && node.Attributes.ContainsKey("href") && bodyLink is not null
                && !node.StyleOverrides.ContainsKey("color"))
                node.StyleOverrides["color"] = bodyLink;
            foreach (var child in node.Children) Walk(child);
        }
        Walk(root);
    }

    /// <summary>Optimistically reports whether a media MIME type can be played. The simulated
    /// backend has no real decoder, so we accept the common container types (browsers return
    /// "maybe"/"probably" similarly). Used for &lt;source&gt; selection and canPlayType.</summary>
    internal static bool IsPlayableMediaType(string? type)
    {
        if (string.IsNullOrWhiteSpace(type)) return true;   // no hint → try it
        var t = type.ToLowerInvariant();
        return t.Contains("mp4") || t.Contains("mpeg") || t.Contains("mp3") || t.Contains("ogg")
            || t.Contains("webm") || t.Contains("wav") || t.Contains("aac") || t.Contains("m4a")
            || t.Contains("avc1") || t.Contains("mp4a") || t.StartsWith("audio/") || t.StartsWith("video/");
    }

    /// <summary>Starts playback for autoplaying media elements once the engine exists.</summary>
    private static void StartAutoplayMedia(LayoutNode root, JsEngine engine)
    {
        var stack = new Stack<LayoutNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (node.TagName is "AUDIO" or "VIDEO" && node.Attributes.ContainsKey("autoplay"))
                Scripting.Dom.JsElement.For(engine.RawEngine, node).play();
            foreach (var c in node.Children) stack.Push(c);
        }
    }

    /// <summary>Wires every nested &lt;iframe&gt; with a child Page into the parent browsing context:
    /// sets the child's parent/top/frameElement and queues the iframe's <c>load</c> event (deferred
    /// onto the parent's task queue so listeners added by parent scripts are attached first).</summary>
    private static void WireChildFrames(LayoutNode root, JsEngine parentEngine)
    {
        var stack = new Stack<LayoutNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (node.TagName == "IFRAME" && node.ChildPage is { } child)
            {
                var frameEl = Scripting.Dom.JsElement.For(parentEngine.RawEngine, node);
                child.Engine.SetParentContext(parentEngine, frameEl);
                var captured = node;
                if (!child.IsInitialAboutBlank)
                    parentEngine.EnqueueMacrotask(() =>
                        Scripting.EventDispatcher.DispatchToNode(captured, "load", parentEngine));
            }
            foreach (var c in node.Children) stack.Push(c);
        }
    }

    /// <summary>
    /// Parses an iframe's child document into an independent <see cref="Page"/> (its own LayoutNode
    /// tree and JS engine), without disturbing the parent's parse. The parent's parse statics and
    /// the <see cref="JsEngine.Instance"/> singleton are saved and restored around the child parse;
    /// the child Page keeps its own engine (reachable via <see cref="JsEngine.For"/>).
    /// </summary>
    /// <param name="content">A URL when <paramref name="isSrcdoc"/> is false, else inline HTML.</param>
    /// <param name="liveScripts">K1: execute parser-inserted inline classic scripts in
    /// position while the parse runs, with document.write splicing the live token stream.
    /// Real pages keep the flag-off post-parse model: the S2b measurement (flag-on units)
    /// surfaced 13 failures spanning the sandbox gate, frame message routing, media event
    /// ordering and the write-region contract tests, plus the empty-children projection
    /// limits — the flip waits for S2c's populated projections and those fixes.</param>
    internal static Page ParseChildPage(string content, bool isSrcdoc, string baseUrl, int viewportWidth, int viewportHeight,
        BrowserSession? session = null, JsEngine? parentEngine = null, LayoutNode? frameNode = null,
        HashSet<string>? sandboxFlags = null, bool liveScripts = false)
    {
        var savedContext = Current;
        var savedInstance = JsEngine.Instance;
        Current = new ParseState { Session = session ?? savedContext.Session, LiveParserScripts = liveScripts };
        if (liveScripts && parentEngine is not null && frameNode is not null)
        {
            Current.PendingParentEngine = parentEngine;
            Current.PendingFrameNode = frameNode;
        }
        // sandboxFlags non-null MEANS sandboxed (an empty set is the strongest sandbox); the
        // engine carries the same null-vs-empty distinction for the post-parse pump.
        if (sandboxFlags is not null)
        {
            Current.Sandboxed = true;
            Current.InheritedSandbox = new HashSet<string>(sandboxFlags, StringComparer.Ordinal);
        }

        try
        {
            _baseUrl = baseUrl;
            _documentBaseUrl = baseUrl;
            _pendingScripts.Clear();
            _deferredScripts.Clear();
            _asyncScripts.Clear();
            _inlineModuleCounter = 0;
            _counters.Clear();
            ViewportWidth = viewportWidth;
            ViewportHeight = viewportHeight;

            var config = ParseConfiguration(viewportWidth, viewportHeight);
            var address = baseUrl;
            string html;
            string? mediaType = null;
            if (isSrcdoc) html = content;
            else if (BlobUrlRegistry.TryResolve(content, out var blob) && blob is not null)
            {
                // blob: URLs (File API dependency) resolve from the in-process registry.
                address = content;
                html = blob.Content;
            }
            else
            {
                using var response = Session.Client.GetAsync(content).Result;
                // HTTP error responses still complete iframe navigation and fire load.
                address = response.RequestMessage?.RequestUri?.AbsoluteUri ?? content;
                // Same REC §8.2.2.1 decode as the top-level load: an iframe's document
                // carries its own encoding declarations.
                var (decoded, charset) = EncodingSniffer.DecodeDocumentWithEncoding(
                    response.Content.ReadAsByteArrayAsync().Result,
                    response.Content.Headers.ContentType?.CharSet);
                html = decoded;
                Current.Charset = charset;
                mediaType = response.Content.Headers.ContentType?.MediaType;
                Current.MediaType = mediaType;
            }
            // The child document dispatches on its MIME type exactly like the top-level load:
            // an XML media type (application/xml, text/xml, image/svg+xml, an XHTML document)
            // parses through the XML parser, not the HTML one.
            Current.IsXmlDocument = mediaType is "application/xhtml+xml" or "text/xml" or "application/xml"
                or "image/svg+xml" or "application/xhtml" or "text/xhtml";
            // Same XML declaration alignment as the top-level load (TraversePage). The HTML
            // parser's <meta charset> handler is unregistered in ParseConfiguration: the
            // content is already a decoded string, and letting the parser honor an unaligned
            // declaration over its re-encoded UTF-8 bytes mojibakes non-ASCII attributes (a
            // multibyte label such as eucjp_chars.html's <meta charset="euc-jp"> swallowed
            // the following tags' ASCII bytes) or forces a visible rewrite of the author's
            // declaration.
            if (Current.IsXmlDocument)
                html = AlignXmlDeclarationCharset(html, "utf-8");
            var parsedSource = NormalizeImportantBangs(html);
            Current.Source = parsedSource;
            Current.SourceCursor = 0;
            var childConfig = Current.IsXmlDocument ? config.WithXml() : config;
            var context = BrowsingContext.New(childConfig.WithOnly<IDocumentFactory>(new XmlDispatchDocumentFactory()));
            Current.ParseContext = context;
            var document = OpenDocument(context, address, parsedSource, mediaType);
            return ParseOpenedDocument(document, address, viewportWidth, viewportHeight, parentEngine, frameNode, sandboxFlags);
        }
        finally
        {
            Current = savedContext;
            JsEngine.Instance = savedInstance;
        }
    }

    /// <summary>HTML §6.5: parse a sandbox attribute into its flag set — ASCII-whitespace
    /// separated tokens matched case-sensitively against the flag names, unknown tokens ignored
    /// — unioned with the set the frame inherited. Empty/absent with no inheritance is the
    /// unsandboxed case (a null set on the Page).</summary>
    internal static HashSet<string>? ParseSandboxFlags(string? attribute, HashSet<string> inherited)
    {
        // An ABSENT attribute leaves the frame unsandboxed (unless it inherited flags); a
        // PRESENT but empty attribute is the strongest sandbox — every restriction applies
        // (HTML §6.5: the empty value is not "no sandbox").
        if (attribute is null)
            return inherited.Count > 0 ? new HashSet<string>(inherited, StringComparer.Ordinal) : null;
        var flags = new HashSet<string>(inherited, StringComparer.Ordinal);
        foreach (var token in DomWhitespace.Split(attribute)) flags.Add(token);
        return flags;
    }

    /// <summary>
    /// Walks all stylesheets and registers every @keyframes rule into <see cref="AnimationRegistry"/>.
    /// </summary>
    private static void CollectKeyframes(AngleSharp.Dom.IDocument document)
    {
        if (document.StyleSheets is null) return;
        foreach (var sheet in document.StyleSheets.OfType<ICssStyleSheet>())
            CollectKeyframesFromRules(sheet.Rules);
    }

    private static void CollectKeyframesFromRules(ICssRuleList rules)
    {
        foreach (var rule in rules)
        {
            if (rule is ICssKeyframesRule kfRule)
            {
                var frames = new List<(float Offset, Dictionary<string, string> Props)>();
                foreach (var fr in kfRule.Rules.OfType<ICssKeyframeRule>())
                {
                    // KeyText can be "from", "to", "0%", "50%", or comma-separated like "0%, 100%"
                    foreach (var key in fr.KeyText.Split(',', StringSplitOptions.TrimEntries))
                    {
                        float offset;
                        if (key.Equals("from", StringComparison.OrdinalIgnoreCase)) offset = 0f;
                        else if (key.Equals("to", StringComparison.OrdinalIgnoreCase)) offset = 1f;
                        else if (key.EndsWith('%') &&
                                 float.TryParse(key[..^1].Trim(),
                                     System.Globalization.NumberStyles.Float,
                                     System.Globalization.CultureInfo.InvariantCulture, out var pct))
                            offset = pct / 100f;
                        else continue;

                        var props = ParseCssTextToDict(fr.Style.CssText);
                        frames.Add((offset, props));
                    }
                }
                if (frames.Count > 0)
                    AnimationRegistry.Register(kfRule.Name, frames);
                continue;
            }

            // Descend into @media blocks
            if (rule is ICssMediaRule mediaRule)
                CollectKeyframesFromRules(mediaRule.Rules);
        }
    }

    private static string? ResolveUrl(string src) =>
        Lite.Network.UrlUtils.Resolve(src, _documentBaseUrl ?? _baseUrl);

    /// <summary>
    /// Recursively inlines <c>@import</c> rules (CSS 2.1 §6.3): fetches each imported sheet
    /// (resolved against <paramref name="baseUrl"/>), inlines ITS imports, and substitutes the
    /// text. A media-qualified import (<c>@import url(x) print;</c>) is wrapped in an @media block.
    /// </summary>
    private static string InlineImports(string css, string baseUrl, string? referrerCharset = null, int depth = 0)
    {
        if (depth > 8 || string.IsNullOrEmpty(css) ||
            !css.Contains("@import", StringComparison.OrdinalIgnoreCase))
            return css;

        // @import url("x") media;  |  @import "x" media;  |  @import 'x';
        var rx = new System.Text.RegularExpressions.Regex(
            @"@import\s+(?:url\(\s*)?['""]?([^'""\)\s]+)['""]?\s*\)?\s*([^;]*);",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        return rx.Replace(css, m =>
        {
            var importUrl = m.Groups[1].Value.Trim();
            var media = m.Groups[2].Value.Trim();
            var resolved = Lite.Network.UrlUtils.Resolve(importUrl, baseUrl);
            if (resolved is null) return "";
            try
            {
                var imported = FetchCssText(resolved, null, referrerCharset, out var importedCharset);
                imported = InlineImports(imported, resolved, importedCharset, depth + 1);
                return string.IsNullOrEmpty(media) ? imported : $"@media {media} {{\n{imported}\n}}";
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[@import load error] {resolved}: {ex.Message}");
                return "";
            }
        });
    }

    /// <summary>Walks all stylesheets and loads @font-face rules into <see cref="FontRegistry"/>.</summary>
    private static void CollectFontFaces(AngleSharp.Dom.IDocument document)
    {
        if (document.StyleSheets is null) return;
        foreach (var sheet in document.StyleSheets.OfType<ICssStyleSheet>())
            CollectFontFacesFromRules(sheet.Rules);
    }

    private static void CollectFontFacesFromRules(ICssRuleList rules)
    {
        foreach (var rule in rules)
        {
            if (rule is ICssFontFaceRule ffRule)
            {
                var family = ffRule.Family?.Trim().Trim('"', '\'');
                var srcRaw = ffRule.Source;
                if (string.IsNullOrWhiteSpace(family) || string.IsNullOrWhiteSpace(srcRaw)) continue;

                // Parse font-weight and font-style
                var weightStr = ffRule.Weight?.Trim().ToLowerInvariant() ?? "normal";
                var styleStr = ffRule.Style?.Trim().ToLowerInvariant() ?? "normal";
                var bold = weightStr is "bold" or "700" or "800" or "900";
                var italic = styleStr is "italic" or "oblique";

                // Extract URL from src: url("path") format
                var url = ExtractFontUrl(srcRaw);
                if (url == null) continue;

                var resolved = ResolveUrl(url);
                if (resolved == null) continue;

                try
                {
                    var fontBytes = ResourceLoader.FetchBytes(resolved, _baseUrl, Session);
                    if (fontBytes != null && fontBytes.Length > 0)
                        FontRegistry.Register(family, bold, italic, fontBytes);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[FontFace] Failed to load '{family}' from {resolved}: {ex.Message}");
                }
                continue;
            }

            if (rule is ICssMediaRule mediaRule)
                CollectFontFacesFromRules(mediaRule.Rules);
        }
    }

    private static string? ExtractFontUrl(string src)
    {
        // Match url("...") or url('...') or url(...)
        var idx = src.IndexOf("url(", StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return null;
        var start = idx + 4;
        if (start >= src.Length) return null;
        char? quote = null;
        if (src[start] == '"' || src[start] == '\'') { quote = src[start]; start++; }
        var end = quote.HasValue ? src.IndexOf(quote.Value, start) : src.IndexOf(')', start);
        if (end < 0) return null;
        return src[start..end].Trim();
    }

    /// <summary>
    /// Computes the cascade while tolerating values which AngleSharp.Css 1.0.2 parses but cannot
    /// convert to pixels (notably a unitless <c>line-height</c> from the <c>font</c> shorthand).
    /// Lite resolves relative and unitless values during layout, so retaining the cascaded value
    /// is both sufficient and more accurate than discarding the declaration.
    /// </summary>
    /// <summary>The guarded computed-style entry for code outside this class: AngleSharp's
    /// own extension throws on declarations it computes but cannot convert (unitless
    /// line-height from the font shorthand), which crashed presentational-hint resolution
    /// and DOM-projection styling the moment their pages rendered.</summary>
    internal static ICssStyleDeclaration ComputeCurrentStyleFor(IElement element) =>
        ComputeCurrentStyle(element);

    private static ICssStyleDeclaration ComputeCurrentStyle(IElement element) =>
        ComputeCurrentStyle(element, out _);

    private static ICssStyleDeclaration ComputeCurrentStyle(IElement element, out string? deferredLineHeight)
    {
        deferredLineHeight = null;
        var document = element.Owner
            ?? throw new InvalidOperationException("Cannot compute style for a detached element.");
        var window = document.DefaultView
            ?? throw new InvalidOperationException("Cannot compute style without a browsing context.");
        var device = document.Context.GetService<IRenderDevice>() ?? new DefaultRenderDevice();
        var styles = window.GetStyleCollection(device);
        var cascaded = styles.GetDeclarations(element);
        try
        {
            var computed = styles.ComputeDeclarations(element);
            RestoreRelativeLengths(computed, cascaded);
            return computed;
        }
        catch (Exception ex) when (IsUnsupportedCssUnitConversion(ex))
        {
            // AngleSharp.Css 1.0.2 represents a unitless line-height as a length with Unit.None,
            // then asks CssLengthValue.ToPixel to convert it. Temporarily neutralize only that
            // declaration so every other longhand (including font-size/family from `font`) is
            // still computed. Lite applies the saved multiplier during line layout.
            var lineHeight = cascaded.GetPropertyValueSafe(PropertyNames.LineHeight)?.Trim();
            if (double.TryParse(lineHeight, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out _))
            {
                var inline = element.GetStyle();
                var savedLineHeightCss = inline.CssText;
                try
                {
                    inline.SetProperty(PropertyNames.LineHeight, "normal", "important");
                    var computed = styles.ComputeDeclarations(element);
                    RestoreRelativeLengths(computed, cascaded);
                    deferredLineHeight = lineHeight;
                    return computed;
                }
                catch (Exception retry) when (IsUnsupportedCssUnitConversion(retry))
                {
                    // A second, unrelated unsupported conversion remains; retain the cascade.
                }
                finally
                {
                    inline.CssText = savedLineHeightCss;
                }
            }

            return cascaded;
        }
        catch (NullReferenceException ex) when (ex.StackTrace?.Contains(
            "AngleSharp.Css.Values.CssTupleValue", StringComparison.Ordinal) == true)
        {
            // AngleSharp.Css can dereference a missing member while computing a tuple-valued
            // declaration on modern result destinations. Keep its cascade so the document can
            // still load; Lite resolves the values it supports during layout.
            return cascaded;
        }
    }


    /// <summary>
    /// AngleSharp.Css resolves em/rem/percentage values against one global render device. CSS
    /// requires those units to use the element's computed context, which Lite owns. Preserve the
    /// cascaded typed length so layout can resolve it against the correct font or containing box.
    /// </summary>
    private static void RestoreRelativeLengths(
        ICssStyleDeclaration computed,
        ICssStyleDeclaration cascaded)
    {
        foreach (var property in cascaded)
        {
            if (property.RawValue is not CssLengthValue length || length.Type == CssLengthValue.Unit.Px)
                continue;

            computed.SetProperty(
                property.Name,
                property.Value,
                property.IsImportant ? "important" : null);
        }
    }

    private static bool IsUnsupportedCssUnitConversion(Exception ex) =>
        ex is InvalidOperationException &&
            ex.Message.Equals("Unsupported unit cannot be converted.", StringComparison.Ordinal) ||
        ex is ArgumentException &&
            ex.Message.StartsWith("A non null render device", StringComparison.Ordinal);

    /// <summary>The element's upper-case local tag name. An XML parse keeps a namespace prefix in
    /// TagName ("svg:svg" in XHTML), which no element-specific code recognised — prefixed inline
    /// SVG never rendered (absolute-replaced-width-*).</summary>
    internal static string TagOf(IElement element) =>
        (element.Prefix is null ? element.TagName : element.LocalName).ToUpperInvariant();

    private static LayoutNode Traverse(IElement element, int indent, float parentFontPx = DefaultFontSizePx, LayoutNode? parentNode = null)
    {
        // Normalize tag name to uppercase — AngleSharp returns lowercase for SVG namespace elements
        var tag = TagOf(element);
        if (_verbose)
        {
            var indentSpace = new string(' ', indent * 2);
            Console.WriteLine($"{indentSpace}Tag: {tag}, ID: {element.Id}, Class: {element.ClassName}");
        }

        // Determine whether this element has renderable element children (non-skipped, non-script).
        // If so, we walk ChildNodes in order so that interleaved text nodes (e.g. "text <em>italic</em> more")
        // are preserved as synthetic #TEXT children rather than being collapsed onto the parent.
        var hasMixedChildren = element.Children.Any(c =>
        {
            var ct = TagOf(c);
            return ct != "SCRIPT" && !SkipTags.Contains(ct);
        });

        // Trimming is right when this text is the whole line: CSS 2.1 §16.6.1 drops spaces at the
        // start and end of a LINE. It is wrong when a ::before/::after continues the line, so keep
        // the untrimmed form for CreatePseudoElementChildren to restore the adjacent boundary space.
        // Collapse here too, not just on the mixed-children path: with 'white-space: normal' a
        // newline or tab is collapsible whitespace and therefore a line-break opportunity. Line
        // breaking splits on U+0020 alone, so leaving raw newlines in meant source-wrapped text
        // with no spaces on a line (very common in the CSS 2.1 suite) never wrapped and overflowed.
        // ...but only when 'white-space' actually allows collapsing: pre / pre-wrap preserve every
        // space and newline, and pre-line preserves newlines as forced breaks while still
        // collapsing spaces. Collapsing unconditionally destroys those line breaks.
        var elementStyle = ComputeCurrentStyle(element, out var deferredLineHeight);
        var ws = elementStyle.GetPropertyValueSafe("white-space")?.Trim().ToLowerInvariant();
        var directTextRaw = hasMixedChildren
            ? ""
            : tag == "SCRIPT"
                ? string.Concat(element.ChildNodes.OfType<IText>().Select(t => t.Data)) // raw-text element: never collapse
                : NormalizeTextWhitespace(
                    string.Concat(element.ChildNodes.OfType<IText>().Select(t => t.Data)), ws);
        // Trimming implements §16.6.1's "remove the spaces at the start and end of a line", so it
        // only applies where 'white-space' collapses at all: under pre / pre-wrap every space is
        // significant, and a cell holding one space is a space wide, not zero.
        var preservesSpaces = ws is "pre" or "pre-wrap";
        var directText = hasMixedChildren
            ? ""   // text nodes become ordered #TEXT children below
            : preservesSpaces || tag == "SCRIPT" ? directTextRaw : directTextRaw.Trim(CssWhiteSpace);

        var href = tag == "A" ? element.GetAttribute("href") : null;
        var node = new LayoutNode(element.Id, tag, directText, elementStyle, href);
        if (directText.Length > 0 && directText.Length != directTextRaw.Length && !preservesSpaces && tag != "SCRIPT")
        {
            node.TrimmedLeadingSpace = Array.IndexOf(CssWhiteSpace, directTextRaw[0]) >= 0;
            node.TrimmedTrailingSpace = Array.IndexOf(CssWhiteSpace, directTextRaw[^1]) >= 0;
        }
        if (Current.IsXmlDocument)
            node.SourceTagName = element.TagName;
        // NOTE: node.DomNode is deliberately bound at the END of Traverse, not here. Attribute
        // capture below mirrors DOM values into the rendering cache; binding early would route
        // those writes back through element.SetAttribute — mutating the very NamedNodeMap the
        // capture loops enumerate ("Collection was modified") and materialising rendering-only
        // normalisations (option value fallbacks, canvas default sizes) as authored DOM attributes.
        if (deferredLineHeight is not null)
            node.StyleOverrides[PropertyNames.LineHeight] = deferredLineHeight;

        // CSS 2.1 §15.7: font-size COMPUTES to a length, and that length is what descendants
        // inherit. AngleSharp hands every descendant the specified value instead ("2em"), which
        // layout then re-resolved against the parent's already-scaled size, so a single
        // `font-size: 2em` doubled again at every level below it. Resolve it once here, against
        // the parent's computed size, and hand the result down.
        float fontPx;
        using (CssUnits.ForFont(parentNode)) fontPx = ResolveOwnFontSize(element, parentFontPx);
        node.ComputedFontSize = fontPx;

        // §15.8: the 'font' shorthand's optional /<line-height> component. Nothing expands the
        // shorthand, so the component used to vanish and the element laid out at 'normal'.
        if (OwnFontLineHeightDeclaration(element) is { } fontLh &&
            !node.StyleOverrides.ContainsKey(PropertyNames.LineHeight))
            node.StyleOverrides[PropertyNames.LineHeight] = fontLh;

        // Extract flex-related CSS properties that AngleSharp doesn't cascade
        ExtractMatchedCssProperties(element, node);

        // §6.4.3: an inline declaration outranks every non-important rule — the override
        // channel is the engine's inline channel (script mutations live there too, and
        // StyleResolver.Apply's tiers overwrite overrides at the important tiers exactly as
        // §6.4.3 orders). AngleSharp keeps an inline SHORTHAND under its own key while the
        // longhand keys carry the stylesheet's values, so a static style="border-style:none|
        // solid" attribute never reached the border readers or the table's §17.6.2.1 conflict
        // resolution (border-collapse-dynamic-cell-001/004/005 resolved outset through a
        // static inline solid). Stamp the BORDER declarations expanded, the same way JsStyle
        // expands mutations. (A full all-properties stamp was tried and REVERTED: it regressed
        // table-anonymous-objects-015 — the anonymous-table machinery reads some inline
        // declarations differently through the override channel; the general design needs its
        // own pass, the conflict family needs only the borders.)
        if (element.GetAttribute("style") is { Length: > 0 } inlineCss)
        {
            var (inlineProps, _) = ParseDeclarations(inlineCss);
            foreach (var (prop, value) in inlineProps)
            {
                if (!prop.StartsWith("border")) continue;
                node.StyleOverrides[prop] = value;
                foreach (var (longhand, longhandValue) in Scripting.Dom.JsStyle.Expand(prop, value))
                    node.StyleOverrides[longhand] = longhandValue;
            }
        }

        if (tag == "IMG")
        {
            var src = element.GetAttribute("src");
            node.Alt = element.GetAttribute("alt") ?? string.Empty;
            if (src != null) node.Attributes["src"] = src;

            if (!string.IsNullOrEmpty(src))
            {
                node.Attributes["_currentSrc"] = ResolveAgainstBase(src);
                node.Image = ResourceLoader.FetchImage(src, _documentBaseUrl ?? _baseUrl, Session);
            }

            // HTML presentational hints: width/height are lengths in px, or (HTML 4) percentages.
            // They are CSS declarations, not the image's intrinsic size — mixing the two derived
            // the "missing" dimension from the attribute of one axis and the bitmap of the other
            // (width="100%" height="50" on a 1x1 image gave a height of 39200). The intrinsic size
            // is the bitmap's; the attributes only stand in for it when there is no bitmap.
            ApplyDimensionAttribute(element, node, "width", "width");
            ApplyDimensionAttribute(element, node, "height", "height");
        }

        // <object>: a replaced element that renders its `data` resource, falling back to its
        // child content (which may be a nested <object>) when the resource cannot be displayed
        // (CSS2.1/HTML4 §13.3). Acid2's eyes are a 3-deep object chain: unknown type → 404 →
        // the eyes PNG. We only render images here; any non-image `type` (e.g. text/html) or a
        // resource that fails to decode falls through to the fallback content.
        bool objectShowsImage = false;
        if (tag == "OBJECT")
        {
            var data = element.GetAttribute("data");
            var type = element.GetAttribute("type");
            var couldBeImage = string.IsNullOrEmpty(type) ||
                               type.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(data) && couldBeImage)
            {
                var img = ResourceLoader.FetchImage(data, _baseUrl, Session);
                if (img is not null)
                {
                    node.Image = img;
                    node.Attributes["src"] = data;   // so the replaced-element paint path fires
                    objectShowsImage = true;          // suppress fallback content
                }
            }
        }

        if (tag is "TD" or "TH")
        {
            foreach (var attr in new[] { "colspan", "rowspan" })
            {
                var val = element.GetAttribute(attr);
                if (val != null) node.Attributes[attr] = val;
            }
        }

        if (tag == "FORM")
        {
            foreach (var attr in new[] { "action", "method", "name", "enctype", "target", "novalidate" })
            {
                var val = element.GetAttribute(attr);
                if (val != null) node.Attributes[attr] = val;
            }
        }

        if (tag is "INPUT" or "BUTTON")
        {
            foreach (var attr in new[] { "type", "value", "placeholder", "checked", "min", "max", "step", "name", "disabled", "readonly", "required", "maxlength", "pattern" })
            {
                var val = element.GetAttribute(attr);
                if (val != null) node.Attributes[attr] = val;
            }
            // Hidden inputs participate in submission but are not rendered.
            if (tag == "INPUT" && string.Equals(element.GetAttribute("type"), "hidden", StringComparison.OrdinalIgnoreCase))
                node.StyleOverrides["display"] = "none";
        }

        if (tag == "TEXTAREA")
        {
            foreach (var attr in new[] { "placeholder", "rows", "cols", "name", "disabled", "readonly", "required", "maxlength" })
            {
                var val = element.GetAttribute(attr);
                if (val != null) node.Attributes[attr] = val;
            }
            // Capture textarea content as its value
            var textContent = element.TextContent;
            if (!string.IsNullOrEmpty(textContent))
                node.Attributes["value"] = textContent;
        }

        if (tag == "SELECT")
        {
            foreach (var attr in new[] { "name", "disabled", "multiple", "size" })
            {
                var val = element.GetAttribute(attr);
                if (val != null) node.Attributes[attr] = val;
            }
            // Collect options
            var options = element.QuerySelectorAll("option");
            var optionTexts = new List<string>();
            var optionValues = new List<string>();
            string? selectedValue = null;
            foreach (var opt in options)
            {
                var optText = opt.TextContent.Trim();
                var optVal = opt.GetAttribute("value") ?? optText;
                optionTexts.Add(optText);
                optionValues.Add(optVal);
                if (opt.HasAttribute("selected"))
                    selectedValue = optVal;
            }
            node.Attributes["_options"] = string.Join("|", optionTexts);
            node.Attributes["_optionValues"] = string.Join("|", optionValues);
            if (selectedValue != null) node.Attributes["value"] = selectedValue;
            else if (optionValues.Count > 0) node.Attributes["value"] = optionValues[0];
        }

        if (tag == "PROGRESS")
        {
            foreach (var attr in new[] { "value", "max" })
            {
                var val = element.GetAttribute(attr);
                if (val != null) node.Attributes[attr] = val;
            }
        }

        if (tag == "METER")
        {
            foreach (var attr in new[] { "value", "min", "max", "low", "high", "optimum" })
            {
                var val = element.GetAttribute(attr);
                if (val != null) node.Attributes[attr] = val;
            }
        }

        if (tag == "OUTPUT")
        {
            foreach (var attr in new[] { "for", "name" })
            {
                var val = element.GetAttribute(attr);
                if (val != null) node.Attributes[attr] = val;
            }
        }

        if (tag == "OPTION")
        {
            // The effective option value (its `value` attribute, falling back to the text
            // content) is IDL behavior, not an attribute: materializing the fallback here
            // leaked value="" into the script-visible DOM and every serialization. Mirror
            // only what the DOM carries; the JsElement.value getter applies the fallback.
            if (element.GetAttribute("value") is { } optionValue) node.Attributes["value"] = optionValue;
            foreach (var attr in new[] { "label", "selected", "disabled" })
            {
                var val = element.GetAttribute(attr);
                if (val != null) node.Attributes[attr] = val;
            }
        }

        if (tag == "TEMPLATE")
        {
            // The template's parsed content is held inert (template.content) and never rendered.
            node.TemplateContent = BuildTemplateContent(element);
            node.StyleOverrides["display"] = "none";
        }

        // HEAD and SCRIPT are real DOM nodes (loader bootstraps walk
        // document.getElementsByTagName('script') and read .parentNode) hidden by the UA sheet
        // alone, so an author 'display: block' shows them like any other element (content-067:
        // a displayed meta's ::before; content-072: a displayed script's ::before).

        // <details>/<dialog> open state (drives layout collapse + the .open DOM property)
        if (tag is "DETAILS" or "DIALOG" && element.HasAttribute("open"))
            node.Attributes["open"] = "";

        // Capture inline event handlers for any element
        foreach (var attr in new[] { "onclick", "onchange", "oninput", "onsubmit", "onkeyup", "onkeydown", "onload" })
        {
            var val = element.GetAttribute(attr);
            if (val != null) node.Attributes[attr] = val;
        }

        // Capture HTML class attribute for selector matching
        if (element.HasAttribute("class"))
            node.Attributes["class"] = element.GetAttribute("class") ?? string.Empty;

        // Capture every authored attribute, so attribute selectors, getAttribute and attr() in
        // 'content' all see what the markup actually declared — only data-* and a per-tag
        // whitelist used to survive, which left e.g. `td:before { content: attr(abbr) }` empty.
        // Values the tag-specific blocks above normalised (an <input>'s value, a resolved src)
        // are already in place and keep priority.
        foreach (var attr in element.Attributes)
        {
            if (!node.Attributes.ContainsKey(attr.Name))
                node.Attributes[attr.Name] = attr.Value;
        }

        // SVG elements — capture all attributes for rendering
        if (IsSvgElement(tag))
        {
            foreach (var attr in element.Attributes)
                node.Attributes[attr.Name] = attr.Value;

            // SVG is a replaced element — give it block display and explicit
            // width/height so the layout engine creates a proper box for it.
            if (tag == "SVG")
            {
                node.StyleOverrides["display"] = "block";
                var svgW = element.GetAttribute("width");
                var svgH = element.GetAttribute("height");
                if (string.IsNullOrEmpty(svgW)) svgW = "300";
                if (string.IsNullOrEmpty(svgH)) svgH = "150";
                // A bare number is px; a percentage or unit length stays as written ('50%px' was invalid).
                static string Length(string v) => double.TryParse(v, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out _) ? v + "px" : v;
                svgW = Length(svgW.Trim());
                svgH = Length(svgH.Trim());
                // The attributes are presentational hints: an author 'width'/'height' wins
                // (absolute-replaced-width-003's svg { height: 100px } with no height attribute
                // kept the 150px default).
                static bool Declared(string? v) => !string.IsNullOrWhiteSpace(v) && v.Trim() != "auto";
                if (!Declared(elementStyle.GetPropertyValueSafe("width"))) node.StyleOverrides["width"] = svgW;
                if (!Declared(elementStyle.GetPropertyValueSafe("height"))) node.StyleOverrides["height"] = svgH;
            }
        }

        // Canvas element — capture width/height and set as block with explicit dimensions
        if (tag == "CANVAS")
        {
            var canvasW = element.GetAttribute("width");
            var canvasH = element.GetAttribute("height");
            if (string.IsNullOrEmpty(canvasW)) canvasW = "300";
            if (string.IsNullOrEmpty(canvasH)) canvasH = "150";
            node.Attributes["width"] = canvasW;
            node.Attributes["height"] = canvasH;
            node.StyleOverrides["display"] = "block";
            if (!canvasW.EndsWith("px")) canvasW += "px";
            if (!canvasH.EndsWith("px")) canvasH += "px";
            node.StyleOverrides["width"] = canvasW;
            node.StyleOverrides["height"] = canvasH;
        }

        // <iframe> — a replaced element hosting a nested browsing context (child Page). Default
        // 300×150 (CSS 2.1 / HTML); width/height attributes give an explicit box. The child
        // document is parsed into its own Page (independent layout tree + JS engine).
        if (tag == "IFRAME")
        {
            // width/height attributes are presentational hints (a pixel length or a percentage)
            // that author CSS overrides; with neither, 'auto' resolves to the 300x150 default
            // object size of a replaced element with no intrinsic dimensions (§10.3.2, §10.6.2).
            var iframeStyle = ComputeCurrentStyle(element);
            string? IframeSize(string attribute, int fallback)
            {
                var declared = iframeStyle.GetPropertyValueSafe(attribute)?.Trim();
                if (!string.IsNullOrEmpty(declared) && declared != "auto") return null;
                var raw = element.GetAttribute(attribute)?.Trim();
                if (raw is { Length: > 1 } && raw.EndsWith('%') &&
                    float.TryParse(raw[..^1], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var pct))
                    return $"{pct.ToString(System.Globalization.CultureInfo.InvariantCulture)}%";
                return int.TryParse(raw?.Replace("px", ""), out var px) && px >= 0 ? $"{px}px" : $"{fallback}px";
            }
            var iframeWidth = IframeSize("width", 300);
            var iframeHeight = IframeSize("height", 150);
            int cw = iframeWidth is { } w0 && w0.EndsWith("px") && int.TryParse(w0[..^2], out var pw) ? pw : 300;
            int ch = iframeHeight is { } h0 && h0.EndsWith("px") && int.TryParse(h0[..^2], out var ph) ? ph : 150;
            node.StyleOverrides["display"] = "block";
            if (iframeWidth is not null) node.StyleOverrides["width"] = iframeWidth;
            if (iframeHeight is not null) node.StyleOverrides["height"] = iframeHeight;
            foreach (var attr in new[] { "src", "srcdoc", "name", "sandbox" })
            {
                var v = element.GetAttribute(attr);
                if (v != null) node.Attributes[attr] = v;
            }

            try
            {
                var srcdoc = element.GetAttribute("srcdoc");
                var src = element.GetAttribute("src");
                var baseForChild = _documentBaseUrl ?? _baseUrl ?? "about://lite/";
                // HTML §6.5: the frame's sandbox flag set is the parsed sandbox attribute unioned
                // with the flags the frame itself inherited; the child page enforces the set.
                var childSandbox = ParseSandboxFlags(element.GetAttribute("sandbox"), Current.InheritedSandbox);
                if (srcdoc is not null)
                    node.ChildPage = ParseChildPage(srcdoc, isSrcdoc: true, baseForChild, cw, ch,
                        sandboxFlags: childSandbox, parentEngine: Current.ParsePhaseEngine, frameNode: node);
                else if (!string.IsNullOrEmpty(src) && !src.StartsWith("about:", StringComparison.OrdinalIgnoreCase))
                {
                    var childUrl = ResolveUrl(src) ?? src;
                    node.ChildPage = ParseChildPage(childUrl, isSrcdoc: false, childUrl, cw, ch,
                        sandboxFlags: childSandbox, parentEngine: Current.ParsePhaseEngine, frameNode: node);
                }
                else
                {
                    node.ChildPage = ParseChildPage("<!doctype html><html><head></head><body></body></html>",
                        isSrcdoc: true, baseForChild, cw, ch, sandboxFlags: childSandbox,
                        parentEngine: Current.ParsePhaseEngine, frameNode: node);
                    node.ChildPage.IsInitialAboutBlank = true;
                    node.ChildPage.Engine.SetCurrentUrl("about:blank");
                }
                node.ChildPage.SandboxFlags = childSandbox;
            }
            catch (Exception ex) { Console.WriteLine($"[iframe load] {ex.Message}"); }
        }

        // <audio> / <video> — replaced media elements. Capture reflected attributes, pick the
        // playable source (explicit src, else the first <source> with a supported type), and give
        // VIDEO a box (poster or 300×150). The backend/timeline is created lazily by JsElement.
        if (tag is "AUDIO" or "VIDEO")
        {
            foreach (var attr in new[] { "src", "controls", "autoplay", "loop", "muted",
                         "preload", "poster", "width", "height", "crossorigin", "data-duration" })
            {
                var v = element.GetAttribute(attr);
                if (v != null) node.Attributes[attr] = v;
            }

            var currentSrc = element.GetAttribute("src");
            if (string.IsNullOrEmpty(currentSrc))
            {
                foreach (var s in element.QuerySelectorAll("source"))
                {
                    var ss = s.GetAttribute("src");
                    if (string.IsNullOrEmpty(ss)) continue;
                    if (IsPlayableMediaType(s.GetAttribute("type"))) { currentSrc = ss; break; }
                }
            }
            // Resolve against the document base so the media backend gets an absolute URL
            // (VLC treats bare relative strings as filesystem paths, not http:// URLs).
            if (!string.IsNullOrEmpty(currentSrc)) node.Attributes["_currentSrc"] = ResolveAgainstBase(currentSrc);

            if (tag == "VIDEO")
            {
                var w = element.GetAttribute("width");
                var h = element.GetAttribute("height");
                node.StyleOverrides["display"] = "inline-block";
                node.StyleOverrides["width"] = string.IsNullOrEmpty(w) ? "300px" : (w.EndsWith("px") ? w : w + "px");
                node.StyleOverrides["height"] = string.IsNullOrEmpty(h) ? "150px" : (h.EndsWith("px") ? h : h + "px");
                var poster = element.GetAttribute("poster");
                if (!string.IsNullOrEmpty(poster)) node.Image = ResourceLoader.FetchImage(poster, _baseUrl, Session);
            }
            else // AUDIO renders a controls strip only when `controls` is present; otherwise no box.
            {
                if (element.HasAttribute("controls"))
                {
                    node.StyleOverrides["display"] = "inline-block";
                    node.StyleOverrides["width"] = "300px";
                    node.StyleOverrides["height"] = "54px";
                }
                else node.StyleOverrides["display"] = "none";
            }
        }

        // Apply CSS counters (counter-reset/counter-increment) in document order BEFORE traversing
        // children, and snapshot the resulting state onto the node (for counter()/counters() and the
        // ::before/::after generated content). The pushed instances are popped after the subtree.
        ApplyCounters(node, element, out var pushedCounters);
        Current.CounterScopes.Push(pushedCounters);
        // ::before comes next in document order: its counter properties apply now, inside this
        // element's scope, and its content reads the counters as they stand at that point.
        var beforeCounters = PseudoCounters(node, node.BeforeStyles, pushedCounters);
        var beforeQuoteDepth = AdvanceQuoteDepth(node, node.BeforeStyles);

        if (objectShowsImage || tag is "IFRAME" or "AUDIO" or "VIDEO")
        {
            // Replaced elements with no rendered children: a loaded <object> shows its image; an
            // <iframe> hosts a child Page; <audio>/<video> render their own controls/frame (their
            // <source>/<track> children and fallback text are inert).
        }
        else if (hasMixedChildren)
        {
            // Walk ChildNodes in DOM order so text nodes keep their position among element siblings.
            // e.g. <p>Hello <strong>world</strong>!</p> → [#TEXT("Hello"), strong, #TEXT("!")]
            var parentStyle = ComputeCurrentStyle(element);
            foreach (var childNode in element.ChildNodes)
            {
                if (childNode is IText textNode)
                {
                    // <script> is a raw-text element: its content is never collapsed — scripts
                    // read it back verbatim (document.currentScript.text) and whitespace can be
                    // syntactically significant (template strings, ASI hazards).
                    var text = tag == "SCRIPT" ? textNode.Data : CollapseWhitespace(textNode.Data);
                    // Include any non-empty text — whitespace-only nodes (" ") between
                    // inline siblings need to produce a space; purely empty strings are skipped.
                    // Whitespace-only nodes between block siblings are filtered out later in
                    // LayoutChildren (runs consisting solely of whitespace nodes are skipped).
                    if (text.Length > 0)
                    {
                        var textChild = new LayoutNode(null, "#text", text, parentStyle) { DomNode = textNode };
                        textChild.ResetNonInheritedStyles();
                        textChild.StyleOverrides[AngleSharp.Css.PropertyNames.Display] = "inline";
                        node.AddChild(textChild);
                    }
                }
                else if (childNode is IElement childEl)
                {
                    var childTag = TagOf(childEl);
                    if (childTag == "SCRIPT")
                    {
                        var scriptNode = Traverse(childEl, indent + 1, fontPx, node);
                        node.AddChild(scriptNode);
                        CollectScript(childEl, scriptNode);
                        continue;
                    }
                    node.AddChild(Traverse(childEl, indent + 1, fontPx, node));
                }
                else if (childNode is IComment comment)
                {
                    // Comments never render but must stay in the projected tree on the first
                    // pass too — script's childNodes must see them after a plain parse, and the
                    // CharacterData anchors resolve through the wrapper's bound node. The
                    // re-projection path (ProjectChildren) carries the same shape. display:none
                    // takes the node out of every layout stage (the SkipTags mechanism): a
                    // projected comment is tree-visible and render-invisible (line-height-127).
                    var commentChild = new LayoutNode(null, "#comment", comment.Data ?? string.Empty, parentStyle)
                    {
                        DomNode = comment
                    };
                    commentChild.ResetNonInheritedStyles();
                    commentChild.StyleOverrides[AngleSharp.Css.PropertyNames.Display] = "none";
                    node.AddChild(commentChild);
                }
            }
            RestoreInlineBoundarySpaces(node);
        }
        else
        {
            foreach (var child in element.Children)
            {
                var childTag = TagOf(child);
                if (childTag == "SCRIPT")
                {
                    var scriptNode = Traverse(child, indent + 1, fontPx, node);
                    node.AddChild(scriptNode);
                    CollectScript(child, scriptNode);
                    continue;
                }
                node.AddChild(Traverse(child, indent + 1, fontPx, node));
            }
        }

        // <table cellspacing> / <table cellpadding>: HTML presentational hints for 'border-spacing'
        // on the table and 'padding' on every cell in it. Ignoring them left the UA defaults
        // (2px spacing, 1px cell padding) in place, so a `cellpadding="0" cellspacing="0"` table
        // sat 3px lower and wider than the CSS-equivalent it is meant to match.
        if (tag == "TABLE")
            ApplyTableSpacingAttributes(element, node);
        ApplyPresentationalHints(element, node, tag);

        // <picture>: now that the <img> and <source> children exist, pick the source the <img>
        // should display (media/type-based selection; falls back to the <img>'s own src).
        if (tag == "PICTURE")
            SelectPictureSource(element, node);

        // ::after follows the children: its counter properties apply after the whole subtree,
        // and a counter-reset it makes has no following siblings to scope over.
        var afterPushed = new List<string>();
        var afterCounters = PseudoCounters(node, node.AfterStyles, afterPushed);
        var afterQuoteDepth = AdvanceQuoteDepth(node, node.AfterStyles);
        PopCounters(afterPushed);

        // Leaving this node's subtree: pop the counter instances it introduced (scope ends).
        Current.CounterScopes.Pop();
        PopCounters(pushedCounters);

        // Create ::before and ::after pseudo-element children, each reading its own snapshot.
        CreatePseudoElementChildren(node, directTextRaw, beforeCounters, afterCounters, beforeQuoteDepth, afterQuoteDepth);
        // ::first-letter runs after them: the spec includes ::before content in the first letter,
        // and the split needs the final child list.
        CreateFirstLetterChild(node);

        // Capture complete: only now is the rendering object bound to its DOM node, so any
        // later LayoutNode attribute write propagates to the authoritative AngleSharp element.
        node.DomNode = element;
        return node;
    }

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
        var display = node.TryResolveStyle("display", out var ov) ? ov : node.Style.GetPropertyValueSafe("display");
        if (!display.Trim().Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            // The rule channel only carries matched style rules; an inline declaration outranks
            // every non-important rule (§6.4.3) and lives in the style attribute
            // (content-counter-007's span style="counter-reset: c 48").
            var inline = element.GetAttribute("style") is { Length: > 0 } css ? ParseDeclarations(css).Item1 : null;
            string? Counter(string prop) => inline?.GetValueOrDefault(prop) ?? node.StyleOverrides.GetValueOrDefault(prop);
            ApplyCounterProperties(Counter("counter-reset"), Counter("counter-increment"), enclosing);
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
        if (pseudoStyles is null || !pseudoStyles.ContainsKey("content") ||
            ResolvePseudoDisplay(node, pseudoStyles).Equals("none", StringComparison.OrdinalIgnoreCase))
            return (node.CounterValues, node.CounterStacks);
        ApplyCounterProperties(pseudoStyles.GetValueOrDefault("counter-reset"),
            pseudoStyles.GetValueOrDefault("counter-increment"), scope);
        return SnapshotCounters();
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
        if (reset is not null && !reset.Equals("none", StringComparison.OrdinalIgnoreCase))
            foreach (var part in ParseCounterSpec(reset, 0))
            {
                if (!_counters.TryGetValue(part.Name, out var stack))
                    _counters[part.Name] = stack = new List<int>();
                if (scope is not null && scope.Contains(part.Name) && stack.Count > 0)
                    stack[^1] = part.Value;         // a later sibling's reset replaces the instance
                else
                {
                    stack.Add(part.Value);          // push a new nested instance
                    scope?.Add(part.Name);
                }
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
        string? ContentWith((Dictionary<string, int>? Values, Dictionary<string, List<int>>? Stacks) counters, string content,
            Dictionary<string, string> pseudoStyles, int quoteDepth)
        {
            var (values, stacks) = (node.CounterValues, node.CounterStacks);
            (node.CounterValues, node.CounterStacks) = counters;
            try { return ParseContentValue(content, node, new QuoteState(QuotePairs(node, pseudoStyles), quoteDepth)); }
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

        if (hasBefore)
        {
            var text = ContentWith(beforeCounters, node.BeforeStyles!["content"], node.BeforeStyles!, beforeQuoteDepth);
            var pseudoNode = new LayoutNode(null, "#pseudo-before", text!, node.Style);
            // 'content: url(...)': the box is the image (§12.2) — empty text, fetched bitmap.
            if (TryParseContentUrl(node.BeforeStyles!["content"]) is { } beforeUrl)
                pseudoNode.Image = ResourceLoader.FetchImage(beforeUrl, _documentBaseUrl ?? _baseUrl, Session);
            pseudoNode.StyleOverrides["display"] = ResolvePseudoDisplay(node, node.BeforeStyles!);
            foreach (var (p, v) in node.BeforeStyles!)
            {
                // 'display' is skipped: it was already resolved above (css-wide keywords), and
                // copying the raw value here would overwrite that with e.g. the literal "inherit".
                if (p != "content" && p != "display") pseudoNode.StyleOverrides[p] = v;
            }
            NormalizeGeneratedWhitespace(pseudoNode);
            pseudoNode.Parent = node;
            node.Children.Insert(0, pseudoNode);
        }

        if (hasAfter)
        {
            var text = ContentWith(afterCounters, node.AfterStyles!["content"], node.AfterStyles!, afterQuoteDepth);
            var pseudoNode = new LayoutNode(null, "#pseudo-after", text!, node.Style);
            if (TryParseContentUrl(node.AfterStyles!["content"]) is { } afterUrl)
                pseudoNode.Image = ResourceLoader.FetchImage(afterUrl, _documentBaseUrl ?? _baseUrl, Session);
            pseudoNode.StyleOverrides["display"] = ResolvePseudoDisplay(node, node.AfterStyles!);
            foreach (var (p, v) in node.AfterStyles!)
            {
                // 'display' is skipped: it was already resolved above (css-wide keywords), and
                // copying the raw value here would overwrite that with e.g. the literal "inherit".
                if (p != "content" && p != "display") pseudoNode.StyleOverrides[p] = v;
            }
            NormalizeGeneratedWhitespace(pseudoNode);
            pseudoNode.Parent = node;
            node.Children.Add(pseudoNode);
        }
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
        using var response = Session.Client.GetAsync(url).Result;
        response.EnsureSuccessStatusCode();
        var bytes = response.Content.ReadAsByteArrayAsync().Result;
        return DecodeCss(bytes, response.Content.Headers.ContentType?.CharSet,
                         linkCharset, referrerCharset, out usedCharset);
    }

    /// <summary>Decodes stylesheet bytes; see <see cref="FetchCssText"/> for the priority order.
    /// <paramref name="usedCharset"/> receives the encoding actually applied, which becomes the
    /// referrer charset for any sheet this one imports. Exposed for tests.</summary>
    internal static string DecodeCss(byte[] bytes, string? httpCharset, string? linkCharset,
        string? referrerCharset, out string usedCharset)
    {
        usedCharset = "utf-8";

        // The pinned CSS 2.1 §4.4 gives transport metadata priority over BOM/@charset.
        // Strip a BOM only when it belongs to the selected encoding.
        if (TryGetEncoding(httpCharset) is { } transportEncoding)
        {
            usedCharset = transportEncoding.WebName;
            var preamble = transportEncoding.GetPreamble();
            var offset = preamble.Length > 0 && bytes.AsSpan().StartsWith(preamble) ? preamble.Length : 0;
            return transportEncoding.GetString(bytes, offset, bytes.Length - offset);
        }
        // 2. BOM and/or @charset, consulted only without a usable transport charset. UTF-32
        // BOMs are NOT in the sniffing table (CSS Syntax 3 §3.2 decodes through WHATWG Decode,
        // whose BOM sniff knows only UTF-8/16) — a UTF-32 sheet falls through to the chain
        // below, whose UTF-8 read drops every non-ASCII rule (what the at-charset UTF-32
        // cases on both suites rely on).
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            // §4.4 tier 2: the BOM decides, and an @charset rule the sheet also carries is
            // simply ignored — the detection is done (character-encoding-017's UTF-8-BOM sheet
            // declaring iso-8859-15 still applies its ASCII rules; at-charset-042's "UTF-16BE"
            // declaration loses to the BOM the same way). The old throw-out contradicted the
            // very cases it cited: their green references need the BOM-decoded sheet applied.
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        }
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            usedCharset = "utf-16le";
            // The BOM decides (at-charset-043's sheet declares "UTF-8" and at-charset-045's
            // declares "UTF-16BE" — both payloads are UTF-16LE and both must apply).
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        }
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            usedCharset = "utf-16be";
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        }

        // A NUL-interleaved @charset pattern (CSS 2.1 §4.4's UTF-16 rows) does NOT match CSS
        // Syntax 3 §3.2's ASCII byte pattern, so no @charset is found: the sheet falls through
        // to the link/referrer/UTF-8 chain below, whose UTF-8 read drops every non-ASCII rule —
        // what the utf-16-named sheets on both suites rely on. (The old branch decoded the
        // pattern's own endianness per the CSS 2.1 table; no case on either suite needs it.)

        // 2. @charset at the very start of the sheet. Its own name has to be readable as ASCII,
        //    which it is in every encoding CSS 2.1 allows here.
        var probe = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 128));
        if (probe.StartsWith("@charset \"", StringComparison.Ordinal))
        {
            var end = probe.IndexOf("\";", 10, StringComparison.Ordinal);
            if (end > 10)
            {
                if (TryGetEncoding(probe[10..end]) is { } declared)
                {
                    usedCharset = declared.WebName;
                    return declared.GetString(bytes);
                }
                // The @charset names an encoding this UA cannot decode: there is no honoring it
                // and no fallback the declaration permits — the style sheet is ignored
                // (character-encoding-018's unknown-encoding declaration).
                return string.Empty;
            }
        }

        // 3. Linking metadata, 4. referring sheet/document, 5. UTF-8.
        foreach (var candidate in new[] { linkCharset, referrerCharset })
            if (TryGetEncoding(candidate) is { } enc)
            {
                usedCharset = enc.WebName;
                return enc.GetString(bytes);
            }
        return Encoding.UTF8.GetString(bytes);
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
    /// Maps an HTML <c>width</c>/<c>height</c> content attribute onto the node: a plain number is
    /// the replaced element's intrinsic size in px, a percentage is a CSS length that resolves
    /// against the containing block. Presentational hints lose to any author declaration, so they
    /// are only applied where the element does not already carry one.
    /// </summary>
    /// <summary>HTML's presentational hints (the 2014 rendering section, §10.3.x): legacy
    /// attributes such as table width, bgcolor, align and valign map to CSS declarations with
    /// the lowest author precedence — any author rule for the property wins. None were mapped,
    /// so a &lt;table width="300"&gt; shrank to its content (floats-wrap-bfc-001-*).</summary>
    private static void ApplyPresentationalHints(IElement element, LayoutNode node, string tag)
    {
        if (element.NamespaceUri is { } ns && ns != "http://www.w3.org/1999/xhtml") return;
        ICssStyleDeclaration? computed = null;
        void Hint(string property, string value)
        {
            computed ??= ComputeCurrentStyle(element);
            var declared = computed.GetPropertyValueSafe(property)?.Trim();
            if ((string.IsNullOrEmpty(declared) || declared == "auto") && !node.StyleOverrides.ContainsKey(property))
            {
                node.StyleOverrides[property] = value;
                node.HintAppliedProps.Add(property);
            }
        }
        static string? Length(string? raw)
        {
            raw = raw?.Trim();
            if (string.IsNullOrEmpty(raw)) return null;
            var digits = raw.TrimEnd('%');
            if (!double.TryParse(digits, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var n) || n < 0) return null;
            return raw.EndsWith('%') ? $"{digits}%" : $"{digits}px";
        }
        string? Attr(string name) => element.GetAttribute(name);

        if (tag is "TABLE" or "TD" or "TH" or "COL" or "COLGROUP" or "HR")
            if (Length(Attr("width")) is { } width) Hint("width", width);
        if (tag is "TABLE" or "TD" or "TH" or "TR")
            if (Length(Attr("height")) is { } height) Hint("height", height);
        if (tag is "BODY" or "TABLE" or "TR" or "TD" or "TH" && Attr("bgcolor") is { Length: > 0 } bgcolor)
            Hint("background-color", bgcolor.Trim());
        if (tag == "BODY")
        {
            if (Attr("text") is { Length: > 0 } text) Hint("color", text.Trim());
            // The link/vlink/alink attributes paint anchors: visited/unvisited distinction
            // needs history state the headless harness does not model, so the unvisited color
            // wins (a:visited styling is outside the headless scope).
            if (Attr("link") is { Length: > 0 } link) Hint("__link-color", link.Trim());
        }

        var align = Attr("align")?.Trim().ToLowerInvariant();
        if (tag is "TD" or "TH" or "TR" or "DIV" or "P" or "H1" or "H2" or "H3" or "H4" or "H5" or "H6" or "CAPTION" or "THEAD" or "TBODY" or "TFOOT"
            && align is "left" or "right" or "center" or "justify")
            Hint("text-align", align);
        var valign = Attr("valign")?.Trim().ToLowerInvariant();
        if (tag is "TD" or "TH" or "TR" or "THEAD" or "TBODY" or "TFOOT" && valign is "top" or "middle" or "bottom" or "baseline")
            Hint("vertical-align", valign);
        if (tag is "TD" or "TH" && element.HasAttribute("nowrap")) Hint("white-space", "nowrap");
        if (tag == "TABLE" && Attr("align")?.Trim().ToLowerInvariant() is { } tableAlign)
        {
            if (tableAlign is "left" or "right") Hint("float", tableAlign);
            else if (tableAlign == "center") { Hint("margin-left", "auto"); Hint("margin-right", "auto"); }
        }
        if (tag == "FONT")
        {
            if (Attr("color") is { Length: > 0 } color) Hint("color", color.Trim());
            if (Attr("face") is { Length: > 0 } face) Hint("font-family", face.Trim());
        }
    }

    private static void ApplyDimensionAttribute(IElement element, LayoutNode node, string attribute, string property)
    {
        var raw = element.GetAttribute(attribute)?.Trim();
        if (string.IsNullOrEmpty(raw)) return;

        if (raw.EndsWith("%", StringComparison.Ordinal) &&
            float.TryParse(raw[..^1], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var pct))
        {
            var declared = ComputeCurrentStyle(element).GetPropertyValueSafe(property)?.Trim();
            if (string.IsNullOrEmpty(declared) || declared == "auto")
                node.StyleOverrides[property] = $"{pct.ToString(System.Globalization.CultureInfo.InvariantCulture)}%";
            return;
        }
        if (int.TryParse(raw, out var px))
        {
            var declared = ComputeCurrentStyle(element).GetPropertyValueSafe(property)?.Trim();
            if (string.IsNullOrEmpty(declared) || declared == "auto")
                node.StyleOverrides[property] = $"{px}px";
            // With no bitmap to measure, the attribute is all the intrinsic size there is.
            if (node.Image is null)
            {
                if (property == "width") node.IntrinsicWidth = px;
                else node.IntrinsicHeight = px;
            }
        }
    }

    /// <summary>
    /// Splits a 'background' shorthand into the longhands the painter reads (§14.2). AngleSharp
    /// drops the whole declaration when any component is one it will not parse — `background:
    /// bottom green` loses the colour as well as the position — and the shorthand also has to
    /// reset the components it does not mention, which is what makes `background: green` clear an
    /// inherited-looking image. Tokens are classified by shape, so their order does not matter.
    /// </summary>
    private static void ExpandBackgroundShorthand(LayoutNode node, string value)
    {
        var longhands = SplitBackgroundShorthand(value);
        if (longhands is null) return;
        foreach (var (prop, val) in longhands)
        {
            if (val is null) node.StyleOverrides.Remove(prop);
            else node.StyleOverrides[prop] = val;
        }
    }

    /// <summary>Decomposes a `background` shorthand (§14.2) into its longhands. A null value in the
    /// result means "no declaration" (only ever background-color, which the shorthand leaves to
    /// whatever the cascade already had when it names no colour). Returns null for 'inherit',
    /// which the cascade resolves on its own, and for an empty value.</summary>
    private static List<(string Prop, string? Val)>? SplitBackgroundShorthand(string value)
    {
        var v = value.Trim();
        if (v.Length == 0) return null;
        if (v is "initial" or "unset" or "none")
            return
            [
                ("background-image", "none"),
                ("background-repeat", "repeat"),
                ("background-position", "0% 0%"),
                ("background-color", "transparent"),
            ];
        if (v == "inherit") return null;   // leave the cascade to it

        string? image = null, repeat = null, attachment = null, color = null;
        var position = new List<string>();

        foreach (var token in SplitBackgroundTokens(v))
        {
            var t = token.Trim();
            if (t.Length == 0) continue;
            var lower = t.ToLowerInvariant();

            if (lower.StartsWith("url(", StringComparison.Ordinal) || lower == "none") image = t;
            else if (lower is "repeat" or "repeat-x" or "repeat-y" or "no-repeat") repeat = lower;
            else if (lower is "scroll" or "fixed" or "local") attachment = lower;
            else if (lower is "left" or "right" or "top" or "bottom" or "center"
                     || lower.EndsWith("%", StringComparison.Ordinal)
                     || char.IsAsciiDigit(lower[0]) || lower[0] == '.' || lower[0] == '-')
                position.Add(lower);
            else color = t;   // a colour keyword or function
        }

        // The shorthand resets everything it does not name to its initial value.
        return
        [
            ("background-image", image ?? "none"),
            ("background-repeat", repeat ?? "repeat"),
            ("background-attachment", attachment ?? "scroll"),
            ("background-position", position.Count switch
            {
                0 => "0% 0%",
                1 => position[0],
                _ => $"{position[0]} {position[1]}",
            }),
            ("background-color", color),
        ];
    }

    /// <summary>Splits a shorthand value on whitespace while keeping bracketed functions
    /// (<c>url(…)</c>, <c>rgba(…)</c>) in one piece.</summary>
    private static List<string> SplitBackgroundTokens(string value)
    {
        var tokens = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c == '(') depth++;
            else if (c == ')') depth = Math.Max(0, depth - 1);
            else if (char.IsWhiteSpace(c) && depth == 0)
            {
                if (i > start) tokens.Add(value[start..i]);
                start = i + 1;
            }
        }
        if (start < value.Length) tokens.Add(value[start..]);
        return tokens;
    }

    /// <summary>
    /// Applies the <c>cellspacing</c> and <c>cellpadding</c> content attributes (HTML 4 §11.2.1):
    /// the first is 'border-spacing' on the table, the second 'padding' on each of its cells.
    /// Presentational hints lose to an author declaration, so a cell that sets its own padding
    /// keeps it. Called after the subtree is built, since it has to reach the cells.
    /// </summary>
    /// <summary>Re-runs the presentational-hint pass after a hint attribute changed: the
    /// previously stamped properties are retracted first so the new attribute value replaces
    /// the old one (body bgcolor yellow → green, body-bgcolor-attribute-change).</summary>
    internal static void RefreshPresentationalHints(LayoutNode node)
    {
        if (node.DomNode is not IElement element) return;
        foreach (var property in node.HintAppliedProps) node.StyleOverrides.Remove(property);
        node.HintAppliedProps.Clear();
        ApplyPresentationalHints(element, node, node.TagName);
    }

    private static void ApplyTableSpacingAttributes(IElement element, LayoutNode node)
    {
        if (element.GetAttribute("cellspacing")?.Trim() is { Length: > 0 } spacing &&
            float.TryParse(spacing.TrimEnd('%'), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var sp))
        {
            // An author declaration for 'border-spacing' is already in StyleOverrides (it is one of
            // the properties the engine cascades itself), so its absence there means the attribute
            // is free to apply. AngleSharp's computed value always reports something, so asking it
            // would suppress the hint every time.
            if (!node.StyleOverrides.ContainsKey("border-spacing"))
                node.StyleOverrides["border-spacing"] = $"{sp.ToString(System.Globalization.CultureInfo.InvariantCulture)}px";
        }

        if (element.GetAttribute("cellpadding")?.Trim() is not { Length: > 0 } padding ||
            !float.TryParse(padding.TrimEnd('%'), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var pad))
            return;

        var value = $"{pad.ToString(System.Globalization.CultureInfo.InvariantCulture)}px";
        void ApplyToCells(LayoutNode n)
        {
            foreach (var child in n.Children)
            {
                if (child.TagName is "TD" or "TH")
                    foreach (var side in new[] { "top", "right", "bottom", "left" })
                    {
                        // A cell that declares its own padding keeps it.
                        var own = child.Style.GetPropertyValueSafe($"padding-{side}")?.Trim();
                        if (string.IsNullOrEmpty(own) || own == "1px") child.StyleOverrides[$"padding-{side}"] = value;
                    }
                // A nested table has its own cellpadding; do not reach into it.
                if (child.TagName != "TABLE") ApplyToCells(child);
            }
        }
        ApplyToCells(node);
    }

    /// <summary>The initial font size — the value the root element inherits.</summary>
    internal const float DefaultFontSizePx = 16f;

    /// <summary>
    /// The used font size of <paramref name="element"/> in px: its OWN cascaded 'font-size'
    /// declaration resolved against <paramref name="parentPx"/>, or the inherited
    /// <paramref name="parentPx"/> when it declares none. Only a declaration on the element
    /// itself may re-scale a relative unit — an inherited 'font-size' is already a computed
    /// length and must not be applied a second time.
    /// </summary>
    private static float ResolveOwnFontSize(IElement element, float parentPx)
    {
        var declared = OwnFontSizeDeclaration(element);
        return declared is null ? parentPx : ResolveFontSizeValue(declared, parentPx);
    }

    /// <summary>The line-height component of the winning 'font' shorthand (§15.8's optional
    /// <c>/<line-height></c>), or null. The declaration block keeps the shorthand as one value
    /// and nothing expanded it, so <c>font: 20px/1 Ahem</c> left line-height at 'normal' — every
    /// Ahem vertical-alignment/leading reftest then drew its boxes one half-leading off. A direct
    /// 'line-height' longhand participates in the same cascade and wins when it outranks the
    /// shorthand.</summary>
    private static string? OwnFontLineHeightDeclaration(IElement element)
    {
        string? best = null;
        var bestKey = (Important: false, Specificity: -1, Order: -1);

        foreach (var rule in CssRules)
        {
            // A 'font' shorthand without an explicit /<line-height> component RESETS
            // line-height to 'normal' (§15.8: the shorthand sets every font longhand) — the
            // span of font-044 inherited its parent's line-height: 1 and its message-box
            // content area stopped covering the inline-block's red box. The shorthand's
            // line-height value is its /<line-height> component, or 'normal' when unstated.
            var isFont = rule.Properties.TryGetValue("font", out var font) &&
                         !string.IsNullOrWhiteSpace(font);
            var direct = rule.Properties.TryGetValue("line-height", out var lh) &&
                         !string.IsNullOrWhiteSpace(lh);
            if (!isFont && !direct) continue;
            try { if (!element.Matches(rule.Selector)) continue; }
            catch { continue; }
            var key = (rule.ImportantProps.Contains("line-height") || rule.ImportantProps.Contains("font"),
                       rule.Specificity, rule.Order);
            if (best is null || key.CompareTo(bestKey) > 0)
            {
                best = direct ? lh : (LineHeightComponentOf(font!) ?? "normal");
                bestKey = key;
            }
        }

        // An inline declaration outranks every non-important rule (CSS 2.1 §6.4.3).
        if (element.GetAttribute("style") is { Length: > 0 } inline && !bestKey.Important)
        {
            var (props, _) = ParseDeclarations(inline);
            if (props.TryGetValue("line-height", out var direct) && !string.IsNullOrWhiteSpace(direct))
                return direct;
            if (props.TryGetValue("font", out var font) && !string.IsNullOrWhiteSpace(font))
                return LineHeightComponentOf(font) ?? "normal";
        }
        return best;
    }

    /// <summary>The value of the 'font' declaration in a rule's raw CSS text, or null. Splits on
    /// top-level semicolons only (strings and parens are respected), so a quoted family containing
    /// ';' cannot split the declaration.</summary>
    private static string? FontDeclarationValue(string cssText)
    {
        foreach (var decl in SplitTopLevelDeclarations(cssText))
        {
            var colon = decl.IndexOf(':');
            if (colon <= 0) continue;
            if (!decl[..colon].Trim().Equals("font", StringComparison.OrdinalIgnoreCase)) continue;
            var value = decl[(colon + 1)..].Trim();
            // Strip a trailing !important (the cascade already tracks importance separately).
            var bang = value.LastIndexOf('!');
            if (bang > 0 && value[bang..].Trim().StartsWith("!important", StringComparison.OrdinalIgnoreCase))
                value = value[..bang].Trim();
            return value.Length == 0 ? null : value;
        }
        return null;
    }

    /// <summary>Splits a declaration block body on semicolons that are not inside strings,
    /// comments or parentheses.</summary>
    private static IEnumerable<string> SplitTopLevelDeclarations(string css)
    {
        var depth = 0;
        var start = 0;
        char quote = '\0';
        for (var i = 0; i < css.Length; i++)
        {
            var ch = css[i];
            if (quote != '\0')
            {
                if (ch == '\\') i++;
                else if (ch == quote) quote = '\0';
                continue;
            }
            switch (ch)
            {
                case '"' or '\'': quote = ch; break;
                case '(': depth++; break;
                case ')': depth = Math.Max(0, depth - 1); break;
                case ';' when depth == 0:
                    yield return css[start..i];
                    start = i + 1;
                    break;
            }
        }
        if (start < css.Length) yield return css[start..];
    }

    /// <summary>Extracts the <c>/<line-height></c> component of a 'font' shorthand value
    /// (§15.8): a unitless multiplier, a length or a percentage; negative is invalid. The slash
    /// may carry whitespace on either side — the CSSOM serializes the shorthand as
    /// <c>font: 20px / 1 Ahem</c> — so the component is the next token AFTER the slash, not the
    /// remainder of the slash's own whitespace token.</summary>
    private static string? LineHeightComponentOf(string shorthand)
    {
        var slash = shorthand.IndexOf('/');
        if (slash < 0 || slash == shorthand.Length - 1) return null;
        var rest = shorthand[(slash + 1)..].TrimStart();
        if (rest.Length == 0) return null;
        var end = rest.IndexOfAny(new[] { ' ', '\t' });
        var lh = (end < 0 ? rest : rest[..end]).Trim();
        if (lh.Length == 0) return null;
        var numeric = lh.TrimEnd('%');
        if (float.TryParse(numeric, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var v) && v >= 0f)
            return lh;
        return null;
    }

    /// <summary>The winning 'font-size' declaration for the element itself (inline style, then
    /// author/UA rules ordered by !important, specificity and source order), or null when none
    /// of them names the property.</summary>
    private static string? OwnFontSizeDeclaration(IElement element)
    {
        string? best = null;
        var bestKey = (Important: false, Specificity: -1, Order: -1);

        foreach (var rule in CssRules)
        {
            if (FontSizeOf(rule.Properties) is not { } val) continue;
            try { if (!element.Matches(rule.Selector)) continue; }
            catch { continue; }
            var key = (rule.ImportantProps.Contains("font-size") || rule.ImportantProps.Contains("font"),
                       rule.Specificity, rule.Order);
            if (best is null || key.CompareTo(bestKey) > 0) { best = val; bestKey = key; }
        }

        // An inline declaration outranks every non-important rule (CSS 2.1 §6.4.3).
        if (element.GetAttribute("style") is { Length: > 0 } inline && !bestKey.Important)
        {
            var (props, _) = ParseDeclarations(inline);
            if (FontSizeOf(props) is { } iv) return iv;
        }
        return best;
    }

    /// <summary>The font-size a declaration block sets, either directly or through the 'font'
    /// shorthand (§15.8) — <c>font: 1in Ahem</c> is how most of the CSS 2.1 suite sizes text, and
    /// missing it would leave those elements at the inherited size.</summary>
    private static string? FontSizeOf(Dictionary<string, string> props)
    {
        if (props.TryGetValue("font-size", out var direct) && !string.IsNullOrWhiteSpace(direct))
            return direct;
        if (!props.TryGetValue("font", out var shorthand) || string.IsNullOrWhiteSpace(shorthand))
            return null;
        // <style> <variant> <weight> <size>[/<line-height>] <family>: the size is the last token
        // before the family list, so scan for the first token that parses as a length/percentage.
        foreach (var token in shorthand.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var t = token.Split('/')[0].Trim();
            if (t.Length == 0 || t.EndsWith(",", StringComparison.Ordinal)) continue;
            if (t.EndsWith("%", StringComparison.Ordinal)) return t;
            if (char.IsAsciiDigit(t[0]) || t[0] == '.') return t;
            if (t.ToLowerInvariant() is "xx-small" or "x-small" or "small" or "medium" or "large"
                or "x-large" or "xx-large" or "larger" or "smaller") return t;
        }
        return null;
    }

    /// <summary>Resolves one 'font-size' value against the parent's computed size, including the
    /// absolute/relative keywords (§15.7).</summary>
    private static float ResolveFontSizeValue(string value, float parentPx)
    {
        value = value.Trim();
        switch (value.ToLowerInvariant())
        {
            case "xx-small": return 9f;
            case "x-small": return 10f;
            case "small": return 13f;
            case "medium": return 16f;
            case "large": return 18f;
            case "x-large": return 24f;
            case "xx-large": return 32f;
            case "larger": return parentPx * 1.2f;
            case "smaller": return parentPx / 1.2f;
            case "inherit": case "unset": return parentPx;
            case "initial": return DefaultFontSizePx;
        }
        if (value.EndsWith("%", StringComparison.Ordinal) &&
            float.TryParse(value[..^1], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var pct))
            return parentPx * pct / 100f;
        // em/ex resolve against the PARENT size for this property alone; rem against the root.
        // A used size of 0 is legitimate ('font-size: 0' hides text) — only an unparseable value
        // falls back to the inherited size, and a negative one is invalid, so it clamps to 0.
        return CssUnits.TryParse(value, parentPx, parentPx, 0, 0, out var px) ? Math.Max(0f, px) : parentPx;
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
        var host = FindFirstTextHost(node);
        if (host is null) return;

        var text = host.DisplayText;
        var len = FirstLetterLength(text);
        if (len <= 0) return;

        var letter = new LayoutNode(null, "#pseudo-first-letter", text[..len], host.Style);
        letter.ResetNonInheritedStyles();
        letter.StyleOverrides["display"] = "inline";
        foreach (var (p, v) in styles)
            if (p != "content" && p != "display") letter.StyleOverrides[p] = v;

        var rest = new LayoutNode(null, "#text", text[len..], host.Style);
        rest.ResetNonInheritedStyles();
        rest.StyleOverrides["display"] = "inline";

        // The host keeps its box (and its own styles) but hands its text to the two new children,
        // which flow inside it as ordinary inline content.
        host.TextOverride = "";
        letter.Parent = host;
        rest.Parent = host;
        host.Children.Insert(0, rest);
        host.Children.Insert(0, letter);
    }

    /// <summary>The nearest node in document order whose own text would start
    /// <paramref name="node"/>'s first line: the node itself, or its first inline descendant with
    /// text. Stops at anything that is not inline-level — a block child starts its own first line
    /// and gets its own ::first-letter.</summary>
    private static LayoutNode? FindFirstTextHost(LayoutNode node)
    {
        if (!string.IsNullOrEmpty(node.DisplayText)) return node;
        foreach (var child in node.Children)
        {
            // Floats and absolutely positioned boxes are not on the first line; an atomic inline
            // (inline-block/-table) or a block ends the search — ::first-letter never reaches into
            // them (§5.12.2; first-letter-selector-017's red inline-block p).
            if (child.TagName != "#text" && (child.GetFloat() != FloatType.None ||
                child.GetPosition() is PositionType.Absolute or PositionType.Fixed))
                continue;
            // Replaced content and a forced break are CONTENT on the line: the first letter
            // matches only when nothing precedes it (§5.12.2 — an <img> or <br> before the text
            // stops the match entirely; first-letter-selector-002/005/016's red first letter).
            if (child.TagName is "BR" || BoxEngine.IsReplacedImage(child)) return null;
            if (child.TagName != "#text" && child.GetDisplay() != DisplayType.Inline)
                return null;
            if (!string.IsNullOrWhiteSpace(child.DisplayText)) return child;
            if (child.Children.Count > 0 && FindFirstTextHost(child) is { } inner) return inner;
        }
        return null;
    }

    /// <summary>Length of the ::first-letter run at the start of <paramref name="text"/>: any
    /// leading Ps/Pe/Pi/Pf/Po punctuation, the letter itself, and any punctuation directly after
    /// it (CSS 2.1 §5.12.1). Zero when there is no letter at all. The walk is per CODE POINT:
    /// astral punctuation (first-letter-punctuation-334's U+10100 word separators) is a
    /// surrogate pair, and a code-unit walk split half a pair, corrupting the text.</summary>
    internal static int FirstLetterLength(string text)
    {
        static bool IsFirstLetterPunctuation(int codePoint) =>
            System.Globalization.CharUnicodeInfo.GetUnicodeCategory(codePoint) is
                System.Globalization.UnicodeCategory.OpenPunctuation or
                System.Globalization.UnicodeCategory.ClosePunctuation or
                System.Globalization.UnicodeCategory.InitialQuotePunctuation or
                System.Globalization.UnicodeCategory.FinalQuotePunctuation or
                System.Globalization.UnicodeCategory.OtherPunctuation;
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
                // lockstep), then rescan from the cut point.
                var start = match.Groups[1].Length > 0 ? match.Groups[1].Index : match.Groups[2].Index;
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

    /// <summary>Parses a CSS content property value, stripping quotes and handling basic values.
    /// Supports concatenated tokens like: "Chapter " counter(section) ". "</summary>
    private static string? ParseContentValue(string value, LayoutNode? node = null, QuoteState? quotes = null)
    {
        quotes ??= new QuoteState(DefaultQuotes, 0);
        value = value.Trim();
        if (value is "none" or "normal" or "") return null;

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
            return node?.Attributes.GetValueOrDefault(attrName) ?? "";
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
                var counterVal = 0;
                if (args.Count > 0) node?.CounterValues?.TryGetValue(args[0], out counterVal);
                sb.Append(FormatCounter(counterVal, args.Count > 1 ? args[1] : "decimal"));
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
                var counterName = args.Count > 0 ? args[0] : "";
                var sep = args.Count > 1 ? args[1] : "";
                var style = args.Count > 2 ? args[2] : "decimal";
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
                if (node?.Attributes.TryGetValue(attrName, out var av) == true) sb.Append(av);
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

    private static void CollectScript(IElement scriptEl, LayoutNode scriptNode)
    {
        if (Current.IsFragment) return;
        // K1 slice 1: an inline script that already executed live during the parse (the fork's
        // pause path ran it in position, with document.write splicing the token stream) never
        // re-runs from the post-parse pump.
        if (Current.LiveExecutedScripts.Contains(scriptEl)) return;
        // K1 sync flush: a WRITTEN script's code already ran during the write (WPT script_002)
        // and the service skipped its tokenizer-built element; the collector releases the mark
        // here — one decrement per written occurrence — so the pump never re-runs it.
        var writtenCode = scriptEl.TextContent ?? "";
        if (Current.SyncExecutedScriptTexts.TryGetValue(writtenCode, out var pending) && pending > 0)
        {
            Current.SyncExecutedScriptTexts[writtenCode] = pending - 1;
            return;
        }
        var continuation = ScriptContinuation(scriptEl);
        var type = scriptEl.GetAttribute("type");
        bool isModule = string.Equals(type, "module", StringComparison.OrdinalIgnoreCase);
        var src = scriptEl.GetAttribute("src");
        // defer/async only apply to external (src) scripts; they are ignored on inline scripts.
        bool hasSrc = !string.IsNullOrEmpty(src);
        bool isAsync = (hasSrc || isModule) && scriptEl.HasAttribute("async");
        bool isDefer = hasSrc && scriptEl.HasAttribute("defer");
        // crossorigin only matters where a fetch carries it; empty string means "anonymous".
        var crossOrigin = scriptEl.GetAttribute("crossorigin");

        if (src != null)
        {
            // Handle data: URIs inline (HttpClient doesn't support them)
            if (src.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                var code = DecodeDataUri(src);
                if (string.IsNullOrWhiteSpace(code)) return;
                if (isModule) (isAsync ? _asyncScripts : _deferredScripts).Add(new(code, src, true,
                    Node: scriptNode, Continuation: continuation));
                else BucketClassic(code, src, isAsync, isDefer, scriptNode, continuation);
                return;
            }

            var scriptUrl = ResolveUrl(src);
            if (scriptUrl != null)
            {
                if (isModule)
                {
                    // Let the module loader fetch it on import (so its own imports resolve).
                    (isAsync ? _asyncScripts : _deferredScripts).Add(new(null, scriptUrl, true,
                        CrossOrigin: crossOrigin, Node: scriptNode, Continuation: continuation));
                    return;
                }
                try
                {
                    // Follow the fetch to its final response: after a redirect the script's own
                    // URL (and therefore the base for its dynamic imports) is the response URL,
                    // while the request URL stays the script element's src for currentScript.
                    using var response = Session.Client.GetAsync(scriptUrl).Result;
                    var code = response.Content.ReadAsStringAsync().Result;
                    var responseUrl = response.RequestMessage?.RequestUri?.AbsoluteUri ?? scriptUrl;
                    if (!string.IsNullOrWhiteSpace(code))
                        BucketClassic(code, responseUrl, isAsync, isDefer, scriptNode, continuation, scriptUrl);
                }
                catch (Exception ex)
                {
                    Session.Diagnostics.Enqueue($"script {scriptUrl}: {ex.Message}");
                    Console.WriteLine($"[Script load error] {scriptUrl}: {ex.Message}");
                }
            }
        }
        else if (!string.IsNullOrWhiteSpace(scriptEl.TextContent))
        {
            // Inline scripts always run in document position (defer/async do not apply).
            var inlineCode = StripCdata(scriptEl.TextContent);
            if (isModule) (isAsync ? _asyncScripts : _deferredScripts).Add(new(inlineCode, NextInlineModuleSpecifier(), true, true,
                Node: scriptNode, Continuation: continuation));
            else _pendingScripts.Add(new(inlineCode, _documentBaseUrl ?? _baseUrl ?? "about:blank", Inline: true,
                Node: scriptNode, Continuation: continuation));
        }
    }

    /// <summary>The raw source between a script element's end tag and the next script start:
    /// a parse-time document.write splices into the tokenizer at this exact point, so the
    /// words that follow the writing script complete a tag/attribute/entity/rawtext run the
    /// script left open (document-write/019-031, 042-043, 050-051).</summary>
    private static string? ScriptContinuation(IElement scriptEl)
    {
        var source = Current.Source;
        if (source is null) return null;
        var start = IndexOfStartTag(source, "<script", Math.Clamp(Current.SourceCursor, 0, source.Length));
        if (start < 0 || start >= source.Length) return null;
        var endTag = source.IndexOf("</script", start, StringComparison.OrdinalIgnoreCase);
        if (endTag < 0) return null;
        var close = source.IndexOf('>', endTag + 8);
        var end = close < 0 ? source.Length : close + 1;
        Current.SourceCursor = end;
        var next = IndexOfStartTag(source, "<script", end);
        return source[end..(next < 0 ? source.Length : next)];
    }

    private static int IndexOfStartTag(string source, string name, int from)
    {
        for (var i = source.IndexOf(name, from, StringComparison.OrdinalIgnoreCase); i >= 0;
             i = source.IndexOf(name, i + 1, StringComparison.OrdinalIgnoreCase))
        {
            var after = i + name.Length;
            if (after >= source.Length || char.IsWhiteSpace(source[after]) || source[after] is '>' or '/')
                return i;
        }
        return -1;
    }

    /// <summary>
    /// Unwraps the <c>&lt;![CDATA[ … ]]&gt;</c> section XHTML documents wrap inline scripts in, so
    /// the markup stays well-formed XML. The characters are not JavaScript: left in place the whole
    /// script fails to parse on its first token, and any function it defines never exists. Most of
    /// the CSS 2.1 suite's scripted tests are XHTML and written this way.
    /// </summary>
    private static string StripCdata(string code)
    {
        var trimmed = code.Trim();
        if (!trimmed.StartsWith("<![CDATA[", StringComparison.Ordinal)) return code;
        var end = trimmed.LastIndexOf("]]>", StringComparison.Ordinal);
        return end < 9 ? trimmed[9..] : trimmed[9..end];
    }

    /// <summary>Routes an external classic script's code into the in-position, deferred, or async
    /// execution bucket (HTML §"prepare the script element").</summary>
    private static void BucketClassic(string code, string url, bool isAsync, bool isDefer,
        LayoutNode? node = null, string? continuation = null, string? requestedUrl = null)
    {
        var script = new ScriptRecord(code, url, RequestedUrl: requestedUrl, Node: node, Continuation: continuation);
        if (isAsync) _asyncScripts.Add(script);
        else if (isDefer) _deferredScripts.Add(script);
        else _pendingScripts.Add(script);
    }

    /// <summary>Builds a unique absolute specifier for an inline module so its relative
    /// imports resolve against the page's base URL.</summary>
    private static string NextInlineModuleSpecifier()
    {
        var name = $"__inline_module_{_inlineModuleCounter++}.js";
        if (_baseUrl is not null && Uri.TryCreate(new Uri(_baseUrl), name, out var uri))
            return uri.AbsoluteUri;
        return name;
    }

    /// <summary>Decodes a data: URI and returns the text content.</summary>
    private static string DecodeDataUri(string dataUri)
    {
        // data:[<mediatype>][;base64],<data>
        var afterScheme = dataUri.AsSpan(5); // skip "data:"
        var commaIdx = afterScheme.IndexOf(',');
        if (commaIdx < 0) return string.Empty;

        var meta = afterScheme[..commaIdx].ToString();
        var data = afterScheme[(commaIdx + 1)..].ToString();

        if (meta.Contains("base64", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                // URL-decode first, then base64-decode, stripping whitespace
                var urlDecoded = Uri.UnescapeDataString(data);
                var cleaned = System.Text.RegularExpressions.Regex.Replace(urlDecoded, @"\s+", "");
                var bytes = Convert.FromBase64String(cleaned);
                return System.Text.Encoding.UTF8.GetString(bytes);
            }
            catch { return string.Empty; }
        }
        else
        {
            return Uri.UnescapeDataString(data);
        }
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
        // CSS2 vertical-align
        "vertical-align",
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
        _staticMatches.Clear();
        _pendingLinkOverrides.Clear();
        foreach (var sheet in element.Owner.StyleSheets.OfType<ICssStyleSheet>())
        {
            ProcessRules(sheet.Rules, element, node, mediaText: null);
        }
        ApplyCascadeToExtractedRules(element, node);

        // Pseudo-element rules were lifted out of the sheets before the cascade ran (see
        // NeutralizePseudoElementRules), so they are applied here from the recorded originals.
        foreach (var (selector, style) in _pseudoElementRules)
            TryExtractPseudoElementRule(element, node, selector, style);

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
    [ThreadStatic] private static List<PendingOverride>? _pendingLinkOverrideList;
    private static List<CascadeEntry> _staticMatches => _staticMatchList ??= [];
    private static List<PendingOverride> _pendingLinkOverrides => _pendingLinkOverrideList ??= [];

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
            foreach (var decl in (style.CssText ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
                if (decl.IndexOf(':') is var colon and > 0) names.Add(decl[..colon].Trim());
        }
        catch { /* an unreadable block declares nothing */ }
        return names;
    }

    /// <summary>The dynamic (:hover/:active/:focus) and :link/:lang rules leave AngleSharp's
    /// cascade and reach the style through Lite's own channels, which outrank every rule
    /// AngleSharp cascades. So each declaration is checked against the static rules that
    /// match the element, and against its style attribute: one that loses the §6.4.1 cascade
    /// to them is dropped (c21-pseu-cls-000: 'a:hover { color: red }' loses to the later
    /// 'a.test { color: green }' of equal specificity, so hovering leaves the link green).
    /// The surviving dynamic rules are kept in cascade order for the live merge.</summary>
    private static void ApplyCascadeToExtractedRules(IElement element, LayoutNode node)
    {
        if (node.DynamicRules is not { Count: > 0 } && _pendingLinkOverrides.Count == 0) return;
        var statics = _staticMatches.Select(entry => (Entry: entry, Names: DeclaredNames(entry.Style))).ToList();
        ICssStyleDeclaration? inline = null;
        try { if (element.HasAttribute("style")) inline = element.GetStyle(); }
        catch { inline = null; }
        var inlineNames = inline is null ? null : DeclaredNames(inline);

        bool Shadowed(string property, CascadeEntry entry)
        {
            var important = IsImportant(entry.Style, property);
            // A shorthand is shadowed when any of its longhands is ('background' by a later
            // 'background-color'): its unshadowed longhands are carried separately.
            bool Declares(HashSet<string> names) => names.Contains(property) ||
                names.Any(n => n.StartsWith(property + "-", StringComparison.OrdinalIgnoreCase));
            foreach (var (other, names) in statics)
                if (Declares(names) && Outranks(other, IsImportant(other.Style, property), entry, important))
                    return true;
            // The style attribute outranks every normal rule declaration (§6.4.3: specificity
            // 1,0,0,0); an !important rule declaration loses only to an !important attribute one.
            return inline is not null && Declares(inlineNames!) && (!important || IsImportant(inline, property));
        }

        if (node.DynamicRules is { Count: > 0 } rules)
        {
            var kept = new List<DynamicRule>(rules.Count);
            foreach (var rule in rules)
            {
                var entry = new CascadeEntry(rule.Style, rule.Specificity, rule.Order, rule.Origin);
                foreach (var property in rule.Properties.Keys.ToList())
                    if (Shadowed(property, entry)) rule.Properties.Remove(property);
                if (rule.Properties.Count > 0) kept.Add(rule);
            }
            kept.Sort((a, b) => a.Specificity.CompareTo(b.Specificity) is var c and not 0 ? c : a.Order.CompareTo(b.Order));
            node.DynamicRules = kept.Count > 0 ? kept : null;
        }
        foreach (var pending in _pendingLinkOverrides
                     .OrderBy(p => p.Entry.Specificity).ThenBy(p => p.Entry.Order))
            foreach (var (property, value) in pending.Properties)
                if (!Shadowed(property, pending.Entry))
                    node.StyleOverrides[property] = value;
        _pendingLinkOverrides.Clear();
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
            // In XML documents type selectors are case-sensitive (§5.2, via §4.1.3's
            // document-language rule): 'DIV' does not match <div> (case-sensitive-007).
            if (Current.IsXmlDocument && !XmlTypeSelectorMatches(element, selectorText)) continue;
            try { if (!element.Matches(selectorText)) continue; }
            catch { continue; } // malformed selector

            if (mediaText is null)
            {
                // A matching static rule may outrank a dynamic/:link rule's declarations
                // (later at equal specificity, more specific, or !important) — recorded for
                // the cascade post-pass in ExtractMatchedCssProperties.
                _staticMatches.Add(new(styleRule.Style, SpecificityFor(styleRule, element), _ruleOrder, OriginOf(styleRule)));
                // Regular rule — apply directly to overrides
                var style = styleRule.Style;
                foreach (var prop in s_extraProps)
                {
                    var val = style.GetPropertyValueSafe(prop);
                    if (!string.IsNullOrEmpty(val))
                        StoreProp(node, prop, val);
                }
                ParseCssTextForFlexProps(styleRule.Style.CssText, node);
                // AngleSharp's list-style shorthand getter drops the position longhand when the
                // source puts it first ('list-style: inside square' loses 'inside'), so the
                // shorthand is re-decomposed from the rule's own text.
                ParseCssTextForListStyle(styleRule.Style.CssText, node);
                // Same rescue as the cascade path: re-apply the shorthand from the source when
                // AngleSharp dropped it, after the CssText pass so the source wins.
                if (RescuedBackgroundFor(styleRule) is { } rawBg)
                    ExpandBackgroundShorthand(node, rawBg);
                if (RescuedListStyleFor(styleRule) is { } rawLs)
                    DecomposeListStyle(node, rawLs);
                ExtractTransitionAndAnimation(styleRule.Style.CssText, node);
            }
            else
            {
                // Media-conditional rule — store for deferred evaluation and apply if currently matches
                StoreMediaProps(node, mediaText, styleRule.Style.CssText, styleRule.Style, target: "override");
            }
        }
    }

    /// <summary>
    /// Stores all properties from a media-conditional style rule on the node.
    /// Each property is saved into MediaConditionalStyles so it can be re-evaluated on resize,
    /// and applied immediately if the media query currently matches.
    /// </summary>
    private static void StoreMediaProps(LayoutNode node, string mediaText, string cssText,
        ICssStyleDeclaration style, string target)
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
            foreach (var decl in cssText.Split(';', StringSplitOptions.RemoveEmptyEntries))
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
    /// reads (§12.5): [type | position | image], in any order. The position and type tokens
    /// are stored even when AngleSharp's own expansion of the shorthand dropped them.</summary>
    private static void DecomposeListStyle(LayoutNode node, string val)
    {
        foreach (var p in SplitBackgroundTokens(val))
        {
            var lower = p.ToLowerInvariant();
            if (lower is "inside" or "outside")
                node.StyleOverrides["list-style-position"] = lower;
            else if (lower.StartsWith("url(", StringComparison.Ordinal) || lower == "none")
                node.StyleOverrides["list-style-image"] = lower;
            else if (Layout.CssCounterStyles.Known.Contains(lower))
                node.StyleOverrides["list-style-type"] = lower;
        }
    }

    /// <summary>Re-applies 'list-style' declarations from the rule's own text: AngleSharp's
    /// shorthand getter drops the position longhand when the source puts it first
    /// ('list-style: inside square'), which left inside markers painting outside.</summary>
    private static void ParseCssTextForListStyle(string cssText, LayoutNode node)
    {
        if (string.IsNullOrEmpty(cssText)) return;
        foreach (var declaration in cssText.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var colonIdx = declaration.IndexOf(':');
            if (colonIdx < 0) continue;
            if (!declaration[..colonIdx].Trim().Equals("list-style", StringComparison.OrdinalIgnoreCase)) continue;
            var val = declaration[(colonIdx + 1)..].Trim();
            if (val.Length == 0 || val is "inherit" or "initial" or "unset") continue;
            DecomposeListStyle(node, val);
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
    private static void ParseCssTextForFlexProps(string cssText, LayoutNode node)
    {
        if (string.IsNullOrEmpty(cssText)) return;

        foreach (var declaration in cssText.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var colonIdx = declaration.IndexOf(':');
            if (colonIdx < 0) continue;

            var prop = declaration[..colonIdx].Trim().ToLowerInvariant();
            var val = declaration[(colonIdx + 1)..].Trim();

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

            // Only extract our target properties. 'background' is handled from the DECLARED text
            // only — never from AngleSharp's synthesized shorthand, which every rule reports a
            // value for and would reset the longhands of rules that never mentioned it.
            if (prop == "background" || Array.IndexOf(s_extraProps, prop) >= 0)
                StoreProp(node, prop, val);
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
        foreach (var rawPart in selector.Split(','))
        {
            var part = rawPart.Trim();
            var lower = part.ToLowerInvariant();
            bool isBefore = lower.Contains("::before") || lower.Contains(":before");
            bool isAfter = lower.Contains("::after") || lower.Contains(":after");
            bool isFirstLetter = lower.Contains("::first-letter") || lower.Contains(":first-letter");
            bool isFirstLine = lower.Contains("::first-line") || lower.Contains(":first-line");
            if (!isBefore && !isAfter && !isFirstLetter && !isFirstLine) continue;

            // Strip the pseudo-element to get the part's base selector.
            var baseSelector = PseudoElementRegex.Replace(part, "").Trim();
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
        var baseSelector = DynamicPseudoRegex.Replace(LangPseudoRegex.Replace(selector, ""), "").Trim();

        // ':link' is Lite's own matching (all links unvisited): AngleSharp's cascade skips
        // rules carrying dynamic pseudo-classes entirely and its Matches never reports the
        // link state, so a rule like ':LinK, :viSiTed { color: green }' would vanish and the
        // injected UA sheet's `a { color: blue }` would win the cascade (case-sensitive-003).
        // An unvisited link is an a/area/link element with an href attribute; a rule naming
        // only :visited stays unapplied (privacy, §5.11.3's specified-permission).
        var hasLinkPseudo = selector.Contains(":link", StringComparison.OrdinalIgnoreCase);
        if (hasLinkPseudo)
        {
            var isUnvisitedLink = element.LocalName is "a" or "area" or "link"
                && element.GetAttribute("href") is not null; // an empty href is a same-document link
            if (!isUnvisitedLink) return true;
        }
        else if (selector.Contains(":visited", StringComparison.OrdinalIgnoreCase) && baseSelector.Length == 0)
        {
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
        else if (!hasLinkPseudo && baseSelector.Length == 0 && !LangPseudoRegex.IsMatch(selector))
        {
            // A bare dynamic pseudo-class rule ('X:link', ':lAnG(en)', ':AcTiVe') that Lite does
            // not evaluate itself: AngleSharp's matching decides — with :hover/:active/:focus
            // assumed to hold, since the live state is re-matched at style resolution (at
            // parse time nothing is hovered, so pseudo-010's ':AcTiVe' never reached it).
            using (DynamicStateRegex.IsMatch(selector) ? AngleSharp.Dom.DynamicPseudoState.AssumingAll() : null)
            {
                try { if (!element.Matches(selector)) return true; }
                catch { /* apply universally when the engine cannot evaluate it */ }
            }
        }

        // Extract all CSS properties from this rule
        var cssText = rule.Style.CssText;
        if (string.IsNullOrEmpty(cssText)) return true;

        var props = new Dictionary<string, string>();

        // Parse from CssText to get all properties
        foreach (var decl in cssText.Split(';', StringSplitOptions.RemoveEmptyEntries))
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
                .Where(part => !part.Contains(":visited", StringComparison.OrdinalIgnoreCase))
                .Select(part => DynamicStripRegex.Replace(LangPseudoRegex.Replace(part, ""), "").Trim())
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
                    .Where(part => !part.Contains(":visited", StringComparison.OrdinalIgnoreCase))
                    .Select(part => DynamicStripRegex.Replace(LangPseudoRegex.Replace(part, ""), "").Trim())
                    .Select(part => part.Length > 0 ? part : "*"));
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
            var part = rawPart.Trim();
            if (part.Length == 0) continue;
            var compound = part.Split([' ', '>', '+', '~'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            if (compound is null) continue;
            var i = 0;
            while (i < compound.Length && (char.IsAsciiLetterOrDigit(compound[i]) || compound[i] is '-' or '_')) i++;
            var type = compound[..i];
            if (type.Length == 0 || type == "*") return true;
            if (element.LocalName.Equals(type, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    /// <summary>Whether <paramref name="element"/>'s inherited document language matches a
    /// ':lang(...)' selector fragment (§5.11.4): the nearest lang/xml:lang attribute on the
    /// element or an ancestor, compared case-insensitively with hyphen-prefix semantics
    /// (':lang(en)' matches lang="en-US"). The argument may be a quoted string or a wildcard.</summary>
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
            // XML documents carry the namespaced spelling; HTML uses the bare attribute. In an
            // HTML document a literal 'xml:lang' attribute sits in no namespace and sets no
            // language (HTML §3.2.6.2) — only the XML-namespaced one, which the HTML parser
            // gives foreign (SVG/MathML) elements, counts (xml-lang-selectors-002).
            var lang = node.GetAttribute("lang");
            if (string.IsNullOrEmpty(lang))
            {
                var htmlDocument = node.Owner is AngleSharp.Html.Dom.IHtmlDocument;
                var xmlLang = node.Attributes.FirstOrDefault(a =>
                    !htmlDocument && a.Name.Equals("xml:lang", StringComparison.OrdinalIgnoreCase) ||
                    a.NamespaceUri == "http://www.w3.org/XML/1998/namespace" && a.LocalName == "lang");
                lang = xmlLang?.Value;
            }
            if (!string.IsNullOrEmpty(lang)) { inherited = lang.Trim(); break; }
        }
        if (inherited is null) return false;
        return inherited.Split(['-', '_'], 2)[0].Equals(wanted.Split(['-', '_'], 2)[0],
            StringComparison.OrdinalIgnoreCase);
    }

    // ── Transition / Animation parsing ───────────────────────────────────────

    /// <summary>
    /// Parses `transition` and `animation` declarations from a rule's CssText
    /// and stores them on the node so <see cref="AnimationEngine"/> can use them.
    /// </summary>
    private static void ExtractTransitionAndAnimation(string cssText, LayoutNode node)
    {
        if (string.IsNullOrEmpty(cssText)) return;

        var props = ParseCssTextToDict(cssText);

        if (props.TryGetValue("transition", out var transVal))
            node.TransitionSpecs.AddRange(ParseTransitionValue(transVal));

        if (props.TryGetValue("animation", out var animVal))
            node.AnimationSpecs.AddRange(ParseAnimationValue(animVal));
    }

    /// <summary>
    /// Parses a `transition` value (possibly comma-separated) into <see cref="TransitionSpec"/> entries.
    /// Format per entry: property duration timing-function delay
    /// </summary>
    private static IEnumerable<TransitionSpec> ParseTransitionValue(string value)
    {
        // Split on commas that are NOT inside parentheses
        foreach (var segment in SplitOutsideParens(value, ','))
        {
            var tokens = segment.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0) continue;

            var property = tokens[0].ToLowerInvariant();
            var duration = tokens.Length > 1 ? ParseSeconds(tokens[1]) : 0f;
            var timingFunc = tokens.Length > 2 ? tokens[2] : "ease";
            var delay = tokens.Length > 3 ? ParseSeconds(tokens[3]) : 0f;

            if (duration > 0 || delay > 0)
                yield return new TransitionSpec(property, duration, delay, timingFunc);
        }
    }

    /// <summary>
    /// Parses an `animation` value (possibly comma-separated) into <see cref="AnimationSpec"/> entries.
    /// Format per entry: name duration timing-function delay iteration-count direction fill-mode
    /// </summary>
    private static IEnumerable<AnimationSpec> ParseAnimationValue(string value)
    {
        foreach (var segment in SplitOutsideParens(value, ','))
        {
            var tokens = segment.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0) continue;

            // Heuristic token assignment — browsers are flexible about order.
            // We scan tokens to identify each role.
            string name = "none";
            float duration = 0f;
            float delay = 0f;
            string timingFunc = "ease";
            int iterations = 1;
            bool alternate = false;
            bool fillForwards = false;

            var timesSeen = 0; // first time-value = duration, second = delay
            foreach (var tok in tokens)
            {
                var t = tok.ToLowerInvariant();
                if (t == "none") continue;
                if (t == "infinite") { iterations = -1; continue; }
                if (t == "alternate" || t == "alternate-reverse") { alternate = true; continue; }
                if (t == "reverse") continue;
                if (t == "forwards" || t == "both") { fillForwards = true; continue; }
                if (t is "backwards" or "normal") continue;
                if (t is "ease" or "linear" or "ease-in" or "ease-out" or "ease-in-out" or
                    "step-start" or "step-end" || t.StartsWith("cubic-bezier("))
                {
                    timingFunc = t;
                    continue;
                }
                if (IsTimeValue(tok))
                {
                    var secs = ParseSeconds(tok);
                    if (timesSeen == 0) duration = secs;
                    else delay = secs;
                    timesSeen++;
                    continue;
                }
                if (int.TryParse(t, System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture, out var n) && n >= 0)
                {
                    iterations = n;
                    continue;
                }
                // Anything else is the animation name
                name = tok;
            }

            if (name != "none" && duration > 0)
                yield return new AnimationSpec(name, duration, delay, timingFunc,
                    iterations, alternate, fillForwards);
        }
    }

    private static bool IsTimeValue(string tok)
    {
        var t = tok.ToLowerInvariant();
        return t.EndsWith("ms") || t.EndsWith('s');
    }

    private static float ParseSeconds(string tok)
    {
        tok = tok.Trim().ToLowerInvariant();
        if (tok.EndsWith("ms") &&
            float.TryParse(tok[..^2], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var ms))
            return ms / 1000f;
        if (tok.EndsWith('s') &&
            float.TryParse(tok[..^1], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var s))
            return s;
        return 0f;
    }

    /// <summary>Parses a CSS declaration block string into a property→value dictionary.</summary>
    internal static Dictionary<string, string> ParseCssTextToDict(string cssText)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(cssText)) return dict;

        foreach (var decl in cssText.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = decl.IndexOf(':');
            if (colon < 0) continue;
            var prop = decl[..colon].Trim().ToLowerInvariant();
            var val = decl[(colon + 1)..].Trim().Replace("!important", "").Trim();
            if (!string.IsNullOrEmpty(val))
                dict[prop] = val;
        }
        return dict;
    }

    /// <summary>
    /// Splits a CSS value string on a delimiter character, ignoring occurrences inside parentheses.
    /// </summary>
    private static IEnumerable<string> SplitOutsideParens(string value, char delimiter)
    {
        var depth = 0;
        var start = 0;
        for (int i = 0; i < value.Length; i++)
        {
            if (value[i] == '(') depth++;
            else if (value[i] == ')') depth--;
            else if (value[i] == delimiter && depth == 0)
            {
                yield return value[start..i];
                start = i + 1;
            }
        }
        if (start < value.Length)
            yield return value[start..];
    }

    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Collapses runs of whitespace to a single space but does NOT trim boundary spaces.
    /// Boundary spaces are significant in inline content (e.g. " and " between two inline elements).
    /// </summary>
    /// <summary>Generated text goes through §16.6 white-space processing like any other text,
    /// under the pseudo-element's own 'white-space' (content-white-space-001: a pre-line
    /// string's runs of spaces collapse and its "\A" stays a forced break).</summary>
    private static void NormalizeGeneratedWhitespace(LayoutNode pseudo)
    {
        var text = pseudo.DisplayText;
        if (string.IsNullOrEmpty(text)) return;
        var normalized = NormalizeTextWhitespace(text, pseudo.GetWhiteSpace() switch
        {
            WhiteSpace.Pre => "pre",
            WhiteSpace.PreWrap => "pre-wrap",
            WhiteSpace.PreLine => "pre-line",
            _ => "normal",
        });
        if (normalized != text) pseudo.TextOverride = normalized;
    }

    /// <summary>§16.6.1 removes collapsible spaces only at the start and end of a LINE. A leaf's
    /// own text was trimmed as if it stood at a line edge, so "&lt;span&gt;x &lt;/span&gt;&lt;span&gt;y&lt;/span&gt;"
    /// lost the space between the words (word-spacing-007's first line came out 16px short).
    /// Put one back where an inline neighbour continues the line and brings no space itself.</summary>
    private static void RestoreInlineBoundarySpaces(LayoutNode parent)
    {
        static bool InlineLevel(LayoutNode n) => n.TagName == "#text" ||
            n.GetDisplay() is DisplayType.Inline or DisplayType.InlineBlock or DisplayType.InlineTable or DisplayType.InlineFlex;
        static bool StartsWithSpace(LayoutNode n) => n.TagName == "#text"
            ? n.DisplayText.Length > 0 && Array.IndexOf(CssWhiteSpace, n.DisplayText[0]) >= 0
            : n.TrimmedLeadingSpace;
        // What the previous sibling RENDERS: a trailing space it deferred to this node is not there.
        static bool EndsWithSpace(LayoutNode n) =>
            n.DisplayText.Length > 0 && Array.IndexOf(CssWhiteSpace, n.DisplayText[^1]) >= 0;
        var kids = parent.Children;
        for (var i = 0; i < kids.Count; i++)
        {
            var child = kids[i];
            if (child.TagName.StartsWith('#') || child.Children.Count > 0 || child.DisplayText.Length == 0 ||
                child.GetDisplay() != DisplayType.Inline)
                continue;
            if (child.TrimmedTrailingSpace && i + 1 < kids.Count && InlineLevel(kids[i + 1]) && !StartsWithSpace(kids[i + 1]))
                child.TextOverride = child.DisplayText + " ";
            if (child.TrimmedLeadingSpace && i > 0 && InlineLevel(kids[i - 1]) && !EndsWithSpace(kids[i - 1]))
                child.TextOverride = " " + child.DisplayText;
        }
    }

    /// <summary>
    /// Applies CSS 2.1 §16.6 white-space processing to an element's own text.
    /// <c>pre</c>/<c>pre-wrap</c> preserve everything; <c>pre-line</c> collapses spaces and tabs
    /// but keeps newlines as forced breaks; anything else collapses all runs to a single space.
    /// </summary>
    private static string NormalizeTextWhitespace(string text, string? whiteSpace)
    {
        if (whiteSpace is "pre" or "pre-wrap") return text;
        if (whiteSpace is not "pre-line") return CollapseWhitespace(text);

        // pre-line: collapse horizontal whitespace only, keeping '\n'.
        var sb = new System.Text.StringBuilder(text.Length);
        var lastWasSpace = false;
        foreach (var ch in text)
        {
            if (ch == '\n')
            {
                // §16.6.1: a space immediately before or after a line feed is removed — drop the
                // collapsed space already emitted, and let lastWasSpace swallow the ones after.
                if (lastWasSpace && sb.Length > 0 && sb[^1] == ' ') sb.Length--;
                sb.Append('\n');
                lastWasSpace = true;
                continue;
            }
            if (ch == '\r') continue;
            if (IsCollapsibleSpace(ch))
            {
                if (!lastWasSpace) { sb.Append(' '); lastWasSpace = true; }
            }
            else { sb.Append(ch); lastWasSpace = false; }
        }
        return sb.ToString();
    }

    /// <summary>The characters §16.6.1 processes: space, tab and the line breaks (plus form
    /// feed, white space to the tokenizer). Everything else char.IsWhiteSpace accepts is an
    /// ordinary character that must survive as authored: U+00A0 must never collapse or become
    /// a break opportunity, and neither may U+2000..U+200A or U+3000
    /// (white-space-processing-054: three EN QUADs between "XX" and "XX").</summary>
    private static bool IsCollapsibleSpace(char ch) => ch is ' ' or '\t' or '\n' or '\r' or '\f';

    /// <summary>The characters a line-edge trim may remove — never U+00A0, which a cell's
    /// leading "&amp;nbsp;Text" relies on (color-applies-to-006 lost its space to string.Trim()).</summary>
    private static readonly char[] CssWhiteSpace = [' ', '\t', '\n', '\r', '\f'];

    private static string CollapseWhitespace(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new System.Text.StringBuilder(text.Length);
        var lastWasSpace = false;
        foreach (var ch in text)
        {
            if (IsCollapsibleSpace(ch))
            {
                if (!lastWasSpace) { sb.Append(' '); lastWasSpace = true; }
            }
            else
            {
                sb.Append(ch);
                lastWasSpace = false;
            }
        }
        return sb.ToString();
    }

    private static readonly HashSet<string> SvgTags =
        ["SVG", "RECT", "CIRCLE", "ELLIPSE", "LINE", "POLYLINE", "POLYGON", "PATH", "G", "TEXT", "TSPAN", "DEFS", "USE", "CLIPPATH", "MASK", "PATTERN", "LINEARGRADIENT", "RADIALGRADIENT", "STOP"];

    private static bool IsSvgElement(string tagName) => SvgTags.Contains(tagName);

    /// <summary>
    /// Parses an HTML fragment string into a list of <see cref="LayoutNode"/>s, cascaded
    /// against the current page's stylesheets. Used by Element.innerHTML / insertAdjacentHTML.
    /// Per HTML semantics, &lt;script&gt; elements in the fragment are parsed but not executed.
    /// </summary>
    internal static List<LayoutNode> ParseFragment(string html, string contextTag = "DIV", DocumentState? owner = null,
        bool includeScripts = false)
    {
        var previous = Current;
        if (owner is not null)
        {
            Current = owner.ParserContext ?? new ParseState
            {
                Document = owner.Document,
                BaseUrl = owner.Address,
                DocumentBaseUrl = owner.BaseUrl,
                Session = owner.Session
            };
            if (owner.ParserContext is null) Current.CssRules.AddRange(owner.StyleRules);
        }
        var wasFragment = Current.IsFragment;
        Current.IsFragment = true;
        try
        {
            var nodes = ParseFragmentCore(html, contextTag, includeScripts);
            if (owner is not null) foreach (var node in nodes)
            {
                owner.Bind(node);
                if (owner.Engine is { } engine) QueueParsedDetailsNotifications(node, engine);
            }
            return nodes;
        }
        finally { Current.IsFragment = wasFragment; Current = previous; }
    }

    /// <summary>Projects existing DOM children into rendering objects after an HTML mutation.
    /// This never reparses markup: wrappers retain the original AngleSharp node identities.</summary>
    internal static List<LayoutNode> ProjectChildren(IElement context, DocumentState owner)
    {
        var previous = Current;
        Current = owner.ParserContext ?? new ParseState
        {
            Document = owner.Document,
            BaseUrl = owner.Address,
            DocumentBaseUrl = owner.BaseUrl,
            Session = owner.Session
        };
        if (owner.ParserContext is null) Current.CssRules.AddRange(owner.StyleRules);
        // Projecting DOM children is a fragment operation: scripts found in the subtree must be
        // parsed but never queued for execution (ParseFragment sets the same flag). Without it,
        // CollectScript would append to _pendingScripts while ParseOpenedDocument is still
        // enumerating that queue — "Collection was modified" — and would run markup-authored
        // script text that innerHTML must not execute.
        var wasFragment = Current.IsFragment;
        Current.IsFragment = true;
        var savedCounters = _counters.ToDictionary(kv => kv.Key, kv => new List<int>(kv.Value));
        var savedVerbose = _verbose;
        _verbose = false;
        var result = new List<LayoutNode>();
        try
        {
            var children = context is AngleSharp.Html.Dom.IHtmlTemplateElement template
                ? template.Content.ChildNodes : context.ChildNodes;
            foreach (var child in children)
            {
                if (child is IText text)
                {
                    var rendered = CollapseWhitespace(text.Data);
                    if (rendered.Length == 0) continue;
                    var projection = new LayoutNode(null, "#text", rendered, ComputeCurrentStyle(context))
                    {
                        DomNode = text
                    };
                    projection.StyleOverrides["display"] = "inline";
                    result.Add(projection);
                }
                else if (child is IElement element)
                    result.Add(Traverse(element, 0));
            }
            foreach (var node in result) owner.Bind(node);
            return result;
        }
        finally
        {
            Current.IsFragment = wasFragment;
            _verbose = savedVerbose;
            _counters.Clear();
            foreach (var kv in savedCounters) _counters[kv.Key] = kv.Value;
            Current = previous;
        }
    }

    /// <summary>
    /// Re-projects an already-rendered element's DOM children onto its LayoutNode after a DOM
    /// mutation (appendChild/insertBefore/…). Unlike <see cref="ProjectChildren"/> — a full
    /// rebuild for never-rendered markup — this reuses the LayoutNode already bound to each DOM
    /// child (first-bind-wins, <see cref="DocumentState.FindBound"/>) and rebuilds the child
    /// list in DOM order. That is what repairs the stale topology the layout normalizers leave
    /// behind: the block-in-inline splitter (§9.2.1.1) detaches the original inline element node
    /// in favour of anonymous pieces, and the anonymous-table wrappers splice children into
    /// <c>#anon-*</c> boxes, so a direct LayoutNode splice can no longer find its reference node
    /// (it lives inside a piece) and falls off the end of the list. Re-projection restores DOM
    /// order after every mutation; the normalizers then regenerate their anonymous boxes from
    /// the repaired tree on the next layout pass.
    /// </summary>
    internal static void ReProjectChildren(IElement context, DocumentState owner)
    {
        var layout = owner.FindBound(context);
        if (layout is null) return; // never rendered — nothing to re-project

        var previous = Current;
        Current = owner.ParserContext ?? new ParseState
        {
            Document = owner.Document,
            BaseUrl = owner.Address,
            DocumentBaseUrl = owner.BaseUrl,
            Session = owner.Session
        };
        if (owner.ParserContext is null) Current.CssRules.AddRange(owner.StyleRules);
        // Same fragment discipline as ProjectChildren: scripts in the subtree are parsed but
        // never queued — the JS insertion hooks own execution for programmatically-inserted nodes.
        var wasFragment = Current.IsFragment;
        Current.IsFragment = true;
        var savedCounters = _counters.ToDictionary(kv => kv.Key, kv => new List<int>(kv.Value));
        var savedVerbose = _verbose;
        _verbose = false;
        try
        {
            ReProjectInto(layout, context, owner);
            // Programmatically-created projections carry NeedsStyleResolution; reused nodes
            // resolved long ago. ApplyTree applies only where the flag is still set, so this is
            // a no-op walk for the common reuse case.
            StyleResolver.ApplyTree(layout);
        }
        finally
        {
            Current.IsFragment = wasFragment;
            _verbose = savedVerbose;
            _counters.Clear();
            foreach (var kv in savedCounters) _counters[kv.Key] = kv.Value;
            Current = previous;
        }
    }

    /// <summary>True for an element child that turns a parent into mixed content (the
    /// <see cref="Traverse"/> hasMixedChildren test): anything but script and the projected-
    /// but-never-rendered tags. When no such child exists, the parent keeps Traverse's folded
    /// representation — its own text carries the content, and no #text children exist.</summary>
    private static bool CountsAsMixedChild(IElement element)
    {
        var tag = TagOf(element);
        return tag != "SCRIPT" && !SkipTags.Contains(tag);
    }

    private static void ReProjectInto(LayoutNode layout, IElement dom, DocumentState owner)
    {
        if (!dom.ChildNodes.OfType<IElement>().Any(CountsAsMixedChild))
        {
            SyncFoldedText(layout, dom, owner);
            return;
        }

        // Synthetic parse-time children (::before/::after/::first-letter, DomNode-less) have no
        // DOM node to project from; keep them, anchored where CreatePseudoElementChildren put
        // them. A previous normalize pass may have spliced them INSIDE #anon-* wrappers (a
        // table-cell ::after is wrapped with the real cells), so harvest them back out to
        // direct-child position — the normalizers will re-wrap them identically. Split pieces
        // and wrapper husks themselves are functions of the current tree (the normalizers
        // rebuild them next layout), so they are dropped.
        var leading = new List<LayoutNode>();
        var trailing = new List<LayoutNode>();
        HarvestSyntheticPseudos(layout, leading, trailing);

        var rebuilt = new List<LayoutNode>(leading);
        foreach (var child in dom.ChildNodes)
        {
            switch (child)
            {
                case IText text:
                {
                    var rendered = CollapseWhitespace(text.Data);
                    if (rendered.Length == 0) break;
                    if (owner.FindBound(text) is { } bound && bound.TagName == "#text"
                        && ReferenceEquals(bound.DomNode, text))
                    {
                        // Pick up .data mutations; the bound node keeps its identity and style.
                        if (bound.DisplayText != rendered) bound.TextOverride = rendered;
                        rebuilt.Add(bound);
                    }
                    else
                    {
                        var projection = new LayoutNode(null, "#text", rendered, ComputeCurrentStyle(dom))
                        {
                            DomNode = text
                        };
                        projection.ResetNonInheritedStyles();
                        projection.StyleOverrides[AngleSharp.Css.PropertyNames.Display] = "inline";
                        owner.Bind(projection);
                        rebuilt.Add(projection);
                    }
                    break;
                }
                case IElement element:
                {
                    var tag = TagOf(element);
                    if (SkipTags.Contains(tag))
                    {
                        // Projected but never rendered (style/link/…): keep the parse-time box.
                        if (owner.FindBound(element) is { } skip) rebuilt.Add(skip);
                        break;
                    }
                    if (owner.FindBound(element) is { } bound && ReferenceEquals(bound.DomNode, element))
                    {
                        // Recurse: the reused subtree's child lists are the thing that went
                        // stale (splits hoisted its children into anonymous pieces).
                        ReProjectInto(bound, element, owner);
                        rebuilt.Add(bound);
                    }
                    else
                    {
                        var fresh = Traverse(element, 0);
                        owner.Bind(fresh);
                        rebuilt.Add(fresh);
                    }
                    break;
                }
                case IComment comment:
                {
                    // Comments never render but must stay in the projected tree: CharacterData
                    // anchors (before/after/replaceWith) resolve through the wrapper's bound
                    // node, and the projection must not orphan them on re-projection.
                    var data = comment.Data ?? string.Empty;
                    if (owner.FindBound(comment) is { } bound && bound.TagName == "#comment"
                        && ReferenceEquals(bound.DomNode, comment))
                    {
                        if (bound.DisplayText != data) bound.TextOverride = data;
                        rebuilt.Add(bound);
                    }
                    else
                    {
                        var fresh = new LayoutNode(null, "#comment", data, ComputeCurrentStyle(dom))
                        {
                            DomNode = comment
                        };
                        fresh.ResetNonInheritedStyles();
                        fresh.StyleOverrides[AngleSharp.Css.PropertyNames.Display] = "none";
                        owner.Bind(fresh);
                        rebuilt.Add(fresh);
                    }
                    break;
                }
                case IProcessingInstruction instruction:
                {
                    var data = instruction.Data ?? string.Empty;
                    if (owner.FindBound(instruction) is { } bound && bound.TagName == "#pi"
                        && ReferenceEquals(bound.DomNode, instruction))
                    {
                        if (bound.DisplayText != data) bound.TextOverride = data;
                        rebuilt.Add(bound);
                    }
                    else
                    {
                        var fresh = new LayoutNode(null, "#pi", data, ComputeCurrentStyle(dom))
                        {
                            DomNode = instruction
                        };
                        fresh.Attributes["_pi_target"] = instruction.Target;
                        fresh.ResetNonInheritedStyles();
                        fresh.StyleOverrides[AngleSharp.Css.PropertyNames.Display] = "none";
                        owner.Bind(fresh);
                        rebuilt.Add(fresh);
                    }
                    break;
                }
            }
        }
        rebuilt.AddRange(trailing);

        layout.Children.Clear();
        foreach (var c in rebuilt)
        {
            c.Parent = layout;
            layout.Children.Add(c);
        }
    }

    /// <summary>Syncs the folded-text representation of a parent whose DOM children are all
    /// text (or empty): Traverse stores such content as the node's own text, not as #text
    /// children. The exception is the pseudo-element fixup, which materializes the own text as
    /// an unbound #text child (keeping boundary spaces around ::before/::after) — that carrier
    /// is updated in place rather than the element's own text.</summary>
    /// <summary>Pulls DomNode-less generated-content nodes (#pseudo-before/::after/first-letter)
    /// out of <paramref name="layout"/>'s child list — and out of any DomNode-less anonymous
    /// wrappers they were spliced into by a previous normalize pass — collecting them into the
    /// leading (::before, ::first-letter) and trailing (::after) buckets for re-anchoring.</summary>
    private static void HarvestSyntheticPseudos(LayoutNode layout, List<LayoutNode> leading, List<LayoutNode> trailing)
    {
        foreach (var child in layout.Children.ToList())
        {
            if (child.DomNode is null && child.TagName.StartsWith("#pseudo", StringComparison.Ordinal))
            {
                layout.Children.Remove(child);
                (child.TagName == "#pseudo-after" ? trailing : leading).Add(child);
            }
            else if (child.DomNode is null)
            {
                HarvestSyntheticPseudos(child, leading, trailing);
            }
        }
    }

    /// <summary>Materializes the element's DOM text children as bound #text layout children
    /// (the mixed-content representation Traverse builds), inserted between the preserved
    /// leading/trailing synthetic children. Used when the folded own-text representation cannot
    /// carry the content: generated-content pseudos sit in the child list, or the own text was
    /// already migrated into the anonymous-table structure. <paramref name="covered"/> is the
    /// already-represented collapsed text (the migrated own text) — DOM text nodes composing it
    /// are skipped so the content is not duplicated.</summary>
    private static void MaterializeTextChildren(LayoutNode layout, IElement dom, DocumentState owner,
        List<LayoutNode> leading, List<LayoutNode> trailing, string covered = "")
    {
        var created = new List<LayoutNode>();
        var accumulated = "";
        foreach (var t in dom.ChildNodes.OfType<IText>())
        {
            var rendered = CollapseWhitespace(t.Data);
            if (rendered.Length == 0) continue;
            accumulated += rendered;
            if (covered.Length > 0 && accumulated.Length <= covered.Length
                && covered.StartsWith(accumulated, StringComparison.Ordinal)) continue;
            var textChild = new LayoutNode(null, "#text", rendered, layout.Style) { DomNode = t };
            textChild.ResetNonInheritedStyles();
            textChild.StyleOverrides[AngleSharp.Css.PropertyNames.Display] = "inline";
            owner.Bind(textChild);
            created.Add(textChild);
        }
        if (created.Count == 0) return;
        layout.SetOwnText(""); // the folded form must not double-paint beside the children
        layout.Children.Clear();
        foreach (var c in leading.Concat(created).Concat(trailing)) layout.Children.Add(c);
    }

    private static void SyncFoldedText(LayoutNode layout, IElement dom, DocumentState owner)
    {
        // Children whose DOM node no longer belongs to this element were removed or moved by
        // script; the textContent setter replaces element children with a single text node.
        layout.Children.RemoveAll(c => c.DomNode is { } d && !ReferenceEquals(d.Parent, dom));

        // CharacterData children never render but must exist in the projected tree with a live
        // Parent pointer: a wrapper anchoring before/after/replaceWith resolves through
        // Node.Parent, and an orphaned comment silently no-ops the whole insertion. The folded
        // representation cannot interleave them with own text, so new ones join at the end in
        // DOM order; kept ones get the invariant restored.
        foreach (var child in dom.ChildNodes)
        {
            var (tag, data, target) = child switch
            {
                IComment comment => ("#comment", comment.Data ?? string.Empty, null),
                IProcessingInstruction instruction => ("#pi", instruction.Data ?? string.Empty, instruction.Target),
                _ => default,
            };
            if (tag is null) continue;
            var bound = owner.FindBound(child);
            if (bound is not null && bound.TagName == tag
                && ReferenceEquals(bound.DomNode, child) && bound.Parent == layout)
            {
                if (bound.DisplayText != data) bound.TextOverride = data;
                continue;
            }
            if (bound is not null)
            {
                bound.Parent?.Children.Remove(bound);
                bound.Parent = null;
                if (bound.DisplayText != data) bound.TextOverride = data;
                layout.Children.Add(bound);
                continue;
            }
            var fresh = new LayoutNode(null, tag, data, layout.Style) { DomNode = child };
            if (target is not null) fresh.Attributes["_pi_target"] = target;
            owner.Bind(fresh);
            layout.Children.Add(fresh);
        }

        var raw = string.Concat(dom.ChildNodes.OfType<IText>().Select(t => t.Data));
        var ws = layout.Style.GetPropertyValueSafe("white-space")?.Trim().ToLowerInvariant();
        var preserves = ws is "pre" or "pre-wrap";
        var collapsed = NormalizeTextWhitespace(raw, ws);
        var boundaryKept = preserves ? collapsed : collapsed.Trim();

        var textChildren = layout.Children.Where(c => c.TagName == "#text").ToList();
        if (textChildren.Count > 0)
        {
            // One text carrier suffices; the collapsed form keeps the boundary spaces (a line's
            // leading/trailing spaces are stripped by the §16.6.1 line assembly, not here).
            var first = textChildren[0];
            if (first.DisplayText != collapsed) first.TextOverride = collapsed;
            foreach (var extra in textChildren.Skip(1)) layout.Children.Remove(extra);
        }
        else if (layout.Children.Any(c => c.DomNode is null && c.TagName.StartsWith("#pseudo", StringComparison.Ordinal))
                 && layout.Children.All(c => c.DomNode is not null
                     || c.TagName.StartsWith("#pseudo", StringComparison.Ordinal)))
        {
            MaterializeTextChildren(layout, dom, owner,
                leading: layout.Children.Where(c => c.TagName != "#pseudo-after").ToList(),
                trailing: layout.Children.Where(c => c.TagName == "#pseudo-after").ToList());
        }
        else if (layout.OwnTextMigratedToChild)
        {
            // The anonymous-table migration already turned this node's own text into a #text
            // child (now living inside #anon-* wrappers). Writing the folded text back would
            // double-represent content the unwrap/rewrap cycle can no longer heal — materialize
            // only the NEW DOM text as children; the next normalize pass re-wraps them into
            // the same anonymous cell.
            MaterializeTextChildren(layout, dom, owner,
                leading: [.. layout.Children], trailing: [], covered: layout.DisplayText);
        }
        else if (layout.DisplayText != boundaryKept)
        {
            // The folded representation: write the node's OWN text (as a fresh parse of the
            // same markup would), so every consumer — the anonymous-table migration, the
            // painter, textContent — sees the mutation. Clear any stale override first.
            // Text-node anchors whose wrapper needs a tree position are resolved through the
            // authoritative DOM by the ChildNode operations instead (see JsElement).
            layout.TextOverride = null;
            layout.SetOwnText(boundaryKept);
        }

        // Restate the "child in Children ⇒ child.Parent == layout" invariant: re-projection
        // rebuilt the child list here, and an anchor resolves through Node.Parent.
        foreach (var kept in layout.Children)
            if (kept.Parent != layout)
                kept.Parent = layout;
    }

    private static void QueueParsedDetailsNotifications(LayoutNode node, JsEngine engine)
    {
        if (node.TagName == "DETAILS" && node.Attributes.ContainsKey("open"))
            Scripting.Dom.JsElement.QueueDetailsToggle(node, engine);
        // Template contents are inert; child frame documents own their task queues.
        foreach (var child in node.Children) QueueParsedDetailsNotifications(child, engine);
    }

    private static List<LayoutNode> ParseFragmentCore(string html, string contextTag, bool includeScripts = false)
    {
        var result = new List<LayoutNode>();
        if (string.IsNullOrEmpty(html)) return result;

        var doc = Document;
        if (doc is null)
        {
            // Include the render device so absolute units (in/pt/cm/…) resolve at 96 DPI,
            // matching TraverseHtml — otherwise a fragment parsed before any page load
            // computes 1in as 64px instead of 96px. The scripting flag matters here too:
            // fragments must parse with the same noscript semantics as documents.
            var cfg = ParseConfiguration();
            doc = BrowsingContext.New(cfg).OpenNewAsync().Result;
            Document = doc;
        }

        var container = doc.CreateElement(string.IsNullOrEmpty(contextTag) ? "div" : contextTag.ToLowerInvariant());
        // Attach under <body> so contextual selectors (e.g. "body .foo") cascade correctly,
        // then detach again so the live document is left untouched.
        var attached = doc.Body;
        attached?.AppendChild(container);

        // Preserve the document-global counter state — fragment parsing must not corrupt it.
        var savedCounters = _counters.ToDictionary(kv => kv.Key, kv => new List<int>(kv.Value));
        var savedVerbose = _verbose;
        _verbose = false;
        try
        {
            container.InnerHtml = html;
            foreach (var childNode in container.ChildNodes)
            {
                if (childNode is IText textNode)
                {
                    var text = CollapseWhitespace(textNode.Data);
                    if (text.Length == 0) continue;
                    var tn = new LayoutNode(null, "#text", text, ComputeCurrentStyle(container)) { DomNode = textNode };
                    tn.StyleOverrides["display"] = "inline";
                    result.Add(tn);
                }
                else if (childNode is IElement childEl)
                {
                    var ct = TagOf(childEl);
                    // innerHTML never runs scripts, but a document.write stream must keep the
                    // script elements so the write path can execute them at the insertion point.
                    if (ct == "SCRIPT" && !includeScripts) continue;
                    result.Add(Traverse(childEl, 0));
                }
                else if (childNode is IComment commentNode)
                {
                    var cn = new LayoutNode(null, "#comment", commentNode.Data ?? string.Empty, ComputeCurrentStyle(container))
                    {
                        DomNode = commentNode
                    };
                    cn.ResetNonInheritedStyles();
                    cn.StyleOverrides[AngleSharp.Css.PropertyNames.Display] = "none";
                    result.Add(cn);
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[innerHTML parse error] {ex.Message}");
        }
        finally
        {
            container.Remove();
            _verbose = savedVerbose;
            _counters.Clear();
            foreach (var kv in savedCounters) _counters[kv.Key] = kv.Value;
        }
        return result;
    }

    /// <summary>Builds the inert <c>#document-fragment</c> for a &lt;template&gt; from its
    /// <c>HTMLTemplateElement.content</c> (a separate AngleSharp fragment, not the element's own
    /// child nodes). Global counter state is preserved — template content must not perturb it.</summary>
    private static LayoutNode BuildTemplateContent(IElement templateEl)
    {
        var fragStyle = ComputeCurrentStyle(templateEl);
        var frag = new LayoutNode(null, "#document-fragment", string.Empty, fragStyle);
        if (templateEl is not AngleSharp.Html.Dom.IHtmlTemplateElement tmpl) return frag;
        frag.DomNode = tmpl.Content;

        var savedCounters = _counters.ToDictionary(kv => kv.Key, kv => new List<int>(kv.Value));
        try
        {
            foreach (var childNode in tmpl.Content.ChildNodes)
            {
                if (childNode is IText textNode)
                {
                    var text = CollapseWhitespace(textNode.Data);
                    if (text.Length == 0) continue;
                    var tn = new LayoutNode(null, "#text", text, fragStyle) { DomNode = textNode };
                    tn.StyleOverrides[AngleSharp.Css.PropertyNames.Display] = "inline";
                    frag.AddChild(tn);
                }
                else if (childNode is IElement childEl)
                {
                    if (childEl.TagName.Equals("script", StringComparison.OrdinalIgnoreCase)) continue;
                    frag.AddChild(Traverse(childEl, 0));
                }
            }
        }
        finally
        {
            _counters.Clear();
            foreach (var kv in savedCounters) _counters[kv.Key] = kv.Value;
        }
        return frag;
    }

    /// <summary>Implements the &lt;picture&gt; source-selection algorithm (simplified): the first
    /// &lt;source&gt; whose <c>media</c> matches the viewport and whose <c>type</c> is a supported
    /// image type (or absent) wins; its first <c>srcset</c> URL becomes the &lt;img&gt;'s resource.
    /// If no source matches, the &lt;img&gt;'s own <c>src</c> is kept. The chosen URL is recorded as
    /// <c>_currentSrc</c> (exposed via <c>img.currentSrc</c>). Density/width descriptors are ignored.</summary>
    private static void SelectPictureSource(IElement pictureEl, LayoutNode pictureNode)
    {
        var imgNode = pictureNode.Children.FirstOrDefault(c => c.TagName == "IMG");
        if (imgNode is null) return;

        foreach (var source in pictureEl.QuerySelectorAll("source"))
        {
            var srcset = source.GetAttribute("srcset");
            if (string.IsNullOrWhiteSpace(srcset)) continue;

            var type = source.GetAttribute("type");
            if (!string.IsNullOrEmpty(type) && !type.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                continue;

            var media = source.GetAttribute("media");
            if (!string.IsNullOrEmpty(media) && !MediaQueryEvaluator.Matches(media, ViewportWidth, ViewportHeight))
                continue;

            var url = FirstSrcsetUrl(srcset);
            if (string.IsNullOrEmpty(url)) continue;

            // Selection changes the current request, not the author's src attribute.
            imgNode.Attributes["_currentSrc"] = ResolveAgainstBase(url);
            imgNode.Image = ResourceLoader.FetchImage(url, _documentBaseUrl ?? _baseUrl, Session);
            return;
        }

        // No source matched: the chosen resource is the <img>'s own src.
        if (imgNode.Attributes.TryGetValue("src", out var imgSrc) && !string.IsNullOrEmpty(imgSrc))
            imgNode.Attributes["_currentSrc"] = ResolveAgainstBase(imgSrc);
    }

    /// <summary>Returns the first URL in a <c>srcset</c> value (the token before any whitespace/descriptor
    /// in the first comma-separated candidate).</summary>
    private static string? FirstSrcsetUrl(string srcset)
    {
        var first = srcset.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        return first?.Split(' ', '\t', '\n')[0];
    }

    /// <summary>Resolves a possibly-relative URL against the document base; returns it unchanged when
    /// there is no usable base (e.g. fragments parsed before any page load).</summary>
    private static string ResolveAgainstBase(string url)
    {
        return Uri.TryCreate(_documentBaseUrl ?? _baseUrl, UriKind.Absolute, out var basis) &&
            Uri.TryCreate(basis, url, out var absolute) ? absolute.AbsoluteUri : url;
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

    /// <summary>
    /// Collects all CSS style rules from the document's stylesheets for the runtime cascade
    /// (StyleResolver) used by dynamically created elements and className changes.
    /// </summary>
    private static void CollectCssRules(AngleSharp.Dom.IDocument document)
    {
        CssRules.Clear();
        CollectRawBackgrounds(document);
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

    private static void CollectRawBackgrounds(AngleSharp.Dom.IDocument document)
    {
        s_rawBackgrounds.Clear();
        s_rawListStyles.Clear();
        foreach (var styleEl in document.QuerySelectorAll("style"))
            ScanRawBackgrounds(StripCssComments(styleEl.TextContent ?? string.Empty));
    }

    private static void ScanRawBackgrounds(string css)
    {
        var i = 0;
        while (i < css.Length)
        {
            var open = IndexOfSignificant(css, i, '{');
            if (open < 0) break;
            var close = MatchingBrace(css, open);
            if (close < 0) break;

            var prelude = css[i..open].Trim();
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
            }
            i = close + 1;
        }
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
        var depth = 0;
        var quote = '\0';
        for (var i = open; i < s.Length; i++)
        {
            var c = s[i];
            if (c == '\\') { i++; continue; }
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '"' or '\'') { quote = c; continue; }
            if (c == '{') depth++;
            else if (c == '}' && --depth == 0) return i;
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
            if (!decl[..colon].Trim().Equals("background", StringComparison.OrdinalIgnoreCase)) continue;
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

    private static string? RescuedBackgroundFor(ICssStyleRule styleRule)
    {
        if (string.IsNullOrEmpty(styleRule.SelectorText)) return null;
        if (!s_rawBackgrounds.TryGetValue(CanonicalSelectorList(styleRule.SelectorText), out var raw))
            return null;
        if (raw.Count != 1) return null;
        var cssText = styleRule.Style?.CssText;
        if (!string.IsNullOrEmpty(cssText) &&
            cssText.Contains("background", StringComparison.OrdinalIgnoreCase)) return null;
        return raw.Value;
    }

    private static void CollectRulesFromSheet(ICssRuleList rules, RuleOrigin origin = RuleOrigin.Author)
    {
        foreach (var rule in rules)
        {
            if (rule is ICssMediaRule mediaRule)
            {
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
            var selector = styleRule.SelectorText;
            if (string.IsNullOrEmpty(selector) || !IsPseudoElementSelector(selector)) continue;

            _pseudoElementRules.Add((selector, styleRule.Style));
            // A tag name that cannot occur in an HTML document, so the cascade never matches it.
            try { styleRule.SelectorText = "lite-neutralized-pseudo-element"; }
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
        if (string.IsNullOrEmpty(cssText)) return (props, important);

        foreach (var decl in cssText.Split(';', StringSplitOptions.RemoveEmptyEntries))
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
                foreach (var longhand in longhands)
                {
                    props[longhand] = raw;
                    if (importantCandidate) important.Add(longhand);
                }
                continue;
            }
            props[prop] = raw;
            if (importantCandidate) important.Add(prop);
        }
        return (props, important);
    }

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

    /// <summary>Computes a CSS specificity score (a*100 + b*10 + c) for a compound/complex selector.</summary>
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
                if (i < selector.Length && selector[i] == ':') { c++; i++; SkipIdent(selector, ref i); } // ::pseudo-element
                else { b++; SkipIdent(selector, ref i); if (i < selector.Length && selector[i] == '(') SkipTo(selector, ref i, ')'); }
            }
            else if (char.IsLetter(ch)) { c++; SkipIdent(selector, ref i); } // type selector
            else i++; // combinators, '*', whitespace
        }
        return a * 100 + b * 10 + c;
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

    // ---- tree helper for LayoutNode trees ----
    private static LayoutNode? FindFirst(LayoutNode node, Func<LayoutNode, bool> predicate)
    {
        if (predicate(node)) return node;
        foreach (var child in node.Children)
        {
            var result = FindFirst(child, predicate);
            if (result is not null) return result;
        }
        return null;
    }
}
