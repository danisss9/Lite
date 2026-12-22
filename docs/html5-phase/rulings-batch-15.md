# Rulings — batch 15 (S4: win.onload macrotask deferral — S3 co-signed, integrator approved)

Date: 2026-12-22 (program clock). Agent: **S4 Window & navigation**.
Branch: `vibe/you-are-s4-window-navigation-history`, re-based (fast-forward) on post-
Integration-Window-1 main `7a4d2583`.
Scope: the win.onload deferral proposal from rulings-batch-13 §R3, co-signed by S3 with
four conditions (their rulings-batch-s3-5.md §3) and approved by the integrator.

## 1. Ruling (restated, with the co-sign conditions)

**engine** defect: the auxiliary window's load dispatched synchronously inside
`Parser.ParseChildPage` (FinishLoad → DispatchLoad), i.e. inside `window.open()` itself —
before the opener's next statement could set `win.onload`. HTML §5.2/§8.1: navigation is a
task; the load fires after the opener's current script. Fixed in S4 custody only
(`JsWindow.cs`, `JsWindowProxy.cs`, `AuxiliaryBrowsingContexts.cs`); no Parser.cs or
JsEngine.cs edits.

Co-sign conditions and how each is met:

1. **Explicit engine carry** — every deferred closure captures the record / engine / URL
   explicitly (`auxEngine.EnqueueMacrotask(() => NavigateAux(record, resolvedUrl))`;
   `chosenRecord.Engine.EnqueueMacrotask(...)`). NavigateAux re-reads `record.Engine` at
   run time. No `JsEngine.Instance` ambient reads in any deferred path.
2. **Exactly one load dispatch** — a new `LoadDispatchMode` (Inline/Defer/Suppress) armed
   through the existing pending-init seam and honored in `JsWindow.DispatchEvent` (the
   only entry DispatchLoad uses for load/pageshow):
   - `open('')` → **Defer**: the initial about:blank's load+pageshow are re-queued as
     engine macrotasks, in order; pinned by `Open_EmptyUrlDefersLoadToAMacrotask`
     (0 calls in-line during the opener script, exactly 1 after drain).
   - `open(url)` → **Suppress** for the initial about:blank (it is replaced by the queued
     navigation first), **Inline** for the navigation parse (which already runs inside the
     navigation macrotask, so its in-line dispatch is post-script); pinned by
     `Open_UrlDefersNavigationAndCarriesHandler` (initial load suppressed, location reads
     about:blank until the task runs, exactly 1 load after drain).
3. **Macrotask-queue enqueue** — all deferrals use `JsEngine.EnqueueMacrotask` (the same
   `_macrotasks` queue timers use), on the auxiliary engine itself, so
   `HasPendingTreeTasks` (recursing through NestedEngines → OpenEnginesOfTopLevel, P-S4-1)
   observes them and the pump drains them.
4. **Full baseline before/after** — section 3; flips enumerated explicitly.

## 2. Design notes (engineering judgement, recorded with the code)

- **Handler carry across the navigation.** A handler set through the WindowProxy after
  `open(url)` lands on the initial engine's `onload` global; the navigation re-parse
  creates a new engine, so the handler would be lost. `JsWindowProxy.TrySetMember` now
  stashes the handler *name* on the auxiliary record; `NavigateAux` passes the names +
  the old engine through `BeginInit`, and the registry's `OnCreated` consumer re-applies
  them to the new engine (marshalling old-realm → new-realm) before any script and before
  the parse's load dispatch. Cleared (null/non-callable) sets remove the name.
- **Record re-point at creation time.** The parse's load dispatch fires at parse end,
  *before* NavigateAux's post-parse `Rebind` — so the record's `Engine` is re-pointed at
  the new engine in the same `OnCreated` consumer (key adds guarded/idempotent; the
  post-parse Rebind still updates `Page`). Without this, a load handler reading
  `win.location.href` would still see the old document.
- **Proxies follow the record.** `JsWindowProxy` resolves its target dynamically
  (`RecordFor(_target)?.Engine ?? _target`; Rebind keeps the original engine's registry
  key, so the chain works across multiple navigations). This retires the documented
  frame-document-identity residual *for auxiliary contexts* — required for
  creating_browsing_context_test_01 subtest 1 (`win.location.href` inside the handler must
  read the navigated URL). Iframe/top-level proxies have no record and are unchanged.
- **Scope of deferral.** Only the open()-algorithm paths gained new deferral:
  CreateAuxiliary's initial URL navigation and the named-reuse navigation. Script-driven
  navigations were already task-deferred by the engine (`RequestNavigation` enqueues
  `OnNavigate`), so NavigateAux keeps its synchronous core and every caller is now
  task-context. readystatechange still fires at parse end (in-line) while load/pageshow
  may be deferred — recorded ordering deviation, not chased this batch.
- **False-green enumeration (condition 4).** Tests that asserted *synchronous*
  post-open(url) state were spec-incorrect timing and are updated/enumerated in §3.

## 3. Verification (condition 4: baseline before/after on integrated main)

Units (net10.0): WindowOpen **25/25** (incl. the two new co-sign pins and the activated
JS-level P-S4-2 pin ported from the verification tree), Sandbox 8/8, DomAuthority 37/37,
DocumentWrite 14/14, WindowObsoleteApi 1/1, S3 interop 8/8, S3 batch-5 8/8.

Conformance slices (after-reports `Lite.Conformance/artifacts/s4-b15-after-*.json`; before-state from the completed verify-tree reports cross-checked against post-merge partials):

| Slice | Before | After | Flips |
| --- | --- | --- | --- |
| `^html/browsers/the-window-object/open-close/` | §3.1 | §3.1 | enumerated below |
| `^html/browsers/windows/` | §3.1 | §3.1 | enumerated below |
| `^html/browsers/the-window-object/window-open` | §3.1 | §3.1 | enumerated below |
| canary `@canary.txt` | 155/155 (post-merge) | §3.1 | — |

### 3.1 Results (measured; all after-runs `completed: true`)

| Slice | Before | After | Delta |
| --- | --- | --- | --- |
| `^html/browsers/the-window-object/open-close/` (33 tests) | 8 pass | **9 pass** | **+1 flip, 0 losses** |
| `^html/browsers/windows/` (58 tests) | 3 pass | 3 pass | 0 flips, 0 losses |
| `^html/browsers/the-window-object/window-open` (10 tests) | 1 pass | 1 pass | 0 flips, 0 losses |
| canary `@canary.txt` (155 paths) | 155/155 (post-merge) | **155/155** | 0 losses |

**The single flip is the headline:** `html/browsers/the-window-object/open-close/creating_browsing_context_test_01.html`
fail (2/4 subtests, subtest 1 `first argument: absolute url` timing out at 60 s) →
**pass (4/4 subtests, 1390 ms)**. All eight previously passing open-close tests held
(closed-after-close, 4× open-features-negative-*, 2× open-features-tokenization-*,
open_initial_size), as did the 3 windows passes (choose-_blank-001, choose-_self-001,
choose-default-001) and the window-open pass (window-open-invalid-url).

Before-state sources: the completed pre-integration verification-tree reports
(`s4-verify-*.json`, combined tree) cross-checked against post-merge partial runs on
integrated main (identical pass lists: 8/3/1). After-state: `s4-b15-after-*.json` on
integrated main + this batch. Two before-runs were stopped by ID after repeated
mid-flight kills (the program-wide broad-kill hazard); the completed verify-tree reports
plus the consistent partials cover the same paths, and every after-run completed.

**False-green enumeration (condition 4):** no currently-passing WPT test asserted
synchronous post-open(url) state, so no WPT test needed updating; the one affected test
was the unit `WindowOpenParseTimeTests.Open_AuxPageScriptSeesNameAndOpenerDuringParse`
(§3.2), which asserted synchronous navigation timing that was never spec-correct.

### 3.2 Updated tests (false-green enumeration)

- `WindowOpenParseTimeTests.Open_AuxPageScriptSeesNameAndOpenerDuringParse` — asserted the
  blob navigation's script effects synchronously after `open(url)`; now pumps
  (`DrainAll`) before reading and re-resolves the context (the navigation rebind swaps
  its engine). What it pins is unchanged: the page script still sees name/opener during
  its parse.
- New pins: `Open_EmptyUrlDefersLoadToAMacrotask`, `Open_UrlDefersNavigationAndCarriesHandler`,
  `Proxy_OnloadSetThroughProxyFiresInTarget` (JS-level P-S4-2 pin activated at integration).

## 4. Residuals (unchanged unless noted)

- Iframe (non-aux) load timing is untouched — Inline everywhere outside aux parses.
- Engine-replacing navigation still applies to aux contexts; proxies now follow the
  record, but wrappers captured against the old *document's* nodes stay stale (DOM
  identity, not window identity).
- readystatechange fires at parse end even when load is deferred (ordering deviation).
- Handler re-apply covers names set through `TrySetMember` (proxy sets); handlers set
  directly on the aux engine's own globals by same-realm scripts are not stashed.
