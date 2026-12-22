Ruling paragraph (no diff — design decision needed from the owner): two harness-level
gaps surfaced by the K3 window.open batch, both in shared/S3 custody, both recorded in
docs/html5-phase/rulings-batch-12.md:

1. **Window indexed access on the global** (`window[0]`, needed by
   the-window-object/window-open-defaults.window.js and
   open-close/closed-after-close.html): the shim aliases `window === globalThis` and
   exposes `frames` through a getter, but `globalThis[0]` has no indexed route to the
   child browsing contexts. JsWindowProxy.GetMember answers indexed access for PROXY
   reads (w[0]) since this batch; the global itself needs the same route — likely through
   the existing __lite_addWindowName/__lite_removeWindowName named-property sync
   (JsEngine.SyncWindowNamedProperties), extended to index keys, or a defined indexed
   getter per live child index.

2. **No default navigation handler in the HeadlessPage.Load path**
   (Lite.Conformance/Harness/HeadlessPage.cs + JsEngine.OnNavigate): most WPT pages load
   through Parser.TraversePage directly, where nothing wires OnNavigate, so cross-document
   navigations requested from page scripts (location.assign, history traversal
   re-requests, window.open target navigation of a top-level context) are silently
   dropped. BrowserWindow-hosted pages wire it; the headless load path should too —
   either a default in-place re-parse handler or an explicit harness-owned handler, with
   the report-keying consequence (WptRunner waits on reports[originalEngine]) thought
   through, because an engine-replacing navigation mid-test orphans the report wait.
