# Rulings — batch 12 (S4 batch 1: K3 `window.open` core)

Date: 2026-12-21 (program clock). Agent: **S4 Window & navigation** (derives from lane B).
Branch: `vibe/you-are-s4-window-navigation-history`, cut from `main` at `290630a5`.
Scope: `window.open` (HTML §5.2 "APIs for creating and navigating browsing contexts by
name" in the 2014 REC numbering used by the manifest review of 2026-11-02; REC §6.1 Window
object for the open/close surface). Joint session history for frames and frame document
identity are the next items in this lane's queue, not this batch.

Baseline cluster run: `--suite html5 --filter "^html/browsers/"` on the provisioned
worktree (WPT pin `4fea7806`, manifest `3545ab86…`, identity recorded in the run report
`Lite.Conformance/artifacts/s4-browsers-before.json`).

## 1. Family rulings (before any code)

All classifications below are the **binding manifest classifications** (reviewed
2026-11-02); this batch rules on the *engine/harness* judgement per family, not on
reclassification. No manifest entry is edited in this batch.

| Family (included paths) | Judgement | Clause / evidence |
| --- | --- | --- |
| `the-window-object/window-open-invalid-url.html` | **engine** — `window.open` exists but always returns null; no URL validation, no SyntaxError | REC §6.1 Window object `open()`; WebIDL USVString/DOMString conversion + URL parse failure → SyntaxError DOMException |
| `the-window-object/window-open-defaults.window.js` | **engine** — named target lookup absent; `window.open(undefined, "foo")` must answer the iframe named `foo` (identity with `window[0]`) and must not navigate on an empty URL | REC §5.2 rules for choosing a browsing context; §6.1 `open()` url default |
| `the-window-object/open-close/creating_browsing_context_test_01.html` | **engine** — no auxiliary context exists at all | REC §5.2 auxiliary browsing contexts; §6.1 `open()` |
| `the-window-object/open-close/closed-after-close.html` | **engine** — `close()`/`closed` are no-ops; `w[0]` indexed access absent on the proxy | REC §6.1 `close()`/"script-closable"; §6.1 indexed access on Window |
| `the-window-object/open-close/script-closable.html`, `self-close.html` | **engine** (script/open path) + **harness** (form/link `target=_blank` submission paths need the navigation pipeline; BroadcastChannel) | REC §6.1 script-closable; split: the `Actions.script` rows are this batch's close semantics, the form/link rows wait on targeted navigation |
| `the-window-object/window-open-noopener.html`, `window-open-noreferrer.html` | **engine** — feature tokenization absent (manifest ruled these included 2026-11-02; not reclassified here) | REC §5.2 as reviewed; feature string tokenization |
| `the-window-object/open-close/open-features-tokenization-*.html` | **engine** for tokenization; the popup-geometry assertions (innerWidth/innerHeight/screenX…) are **post-target-shaped harness limits** in a headless engine with no popup surface — recorded, not chased | REC §6.1 feature parsing; headless has no window geometry to size |
| `the-window-object/window-open-popup-behavior.html`, `window-open-windowfeatures-values.html`, `open-features-*` (geometry) | **harness/engine split** — feature *parsing* is engine; *popup window geometry* has no headless surface. Not taken this batch | recorded for the batch sheet |
| `windows/auxiliary-browsing-contexts/opener.html` | **engine** — `window.opener` undefined everywhere; no auxiliary context | REC §5.2 opener relationship |
| `windows/auxiliary-browsing-contexts/opener-noopener.html`, `opener-noreferrer.html`, `opener-multiple.html`, `opener-closed.html`, `opener-setter*.html` | **engine** — same root cause; `opener-setter` additionally needs the opener IDL setter (deferred) | REC §5.2 |
| `windows/auxiliary-browsing-contexts/named-lookup-*.html`, `no-proactive-swap-*.html` | **engine** (named lookup scoping) + **harness** (agent-cluster/BrowsingContextGroup swap semantics have no headless analog) | REC §5.2 "familiar to" / unit of related browsing contexts |
| `windows/browsing-context-names/choose-*.html` | **engine** — target keyword resolution (`_self`/`_parent`/`_top`/`_blank`/name) absent; navigating an *existing* iframe context needs the frame re-parse path | REC §5.2/§5.3 valid browsing context name or keyword |
| `windows/browsing-context-names/duplicate-name-order.html` | **engine** — same | REC §5.2 |
| `windows/noreferrer-null-opener.html`, `noreferrer-window-name.html`, `opener-string.window.js` | **engine** — noreferrer/opener surface | REC §5.2 as reviewed |
| `windows/nested-browsing-contexts/*` (parent/top/frameElement/name) | **engine** residuals independent of `window.open` (frameElement, parent-null cases) — not this batch | queue |
| `windows/clear-window-name.https.html`, `dangling-markup-window-name.html`, `restore-window-name-manual.https.html` | **harness** (HTTPS/manual) + **engine** (window.name clearing on cross-origin navigation) — not this batch | queue |
| `windows/document-domain-*.window.js`, `document-domain-removed-iframe.html` | **engine** — `document.domain` surface (S2/S6 adjacent), not `window.open` | queue, routed |
| `windows/embedded-opener*.html`, `targeting-*.html`, `*-manual*` | **harness** (multi-origin serving, manual procedures) + **engine** (targeted navigation) | queue |
| `windows/iframe-*print*.html` | **harness** (print media) | not engine |
| `the-window-object/window-opener-unconfigurable.window.js` | **engine** — `opener` property attributes on the global | small; taken if the global lands this batch |
| `browsing-the-web/*`, `history/*`, `sandboxing/*`, `offline/*`, `origin/*` | out of this batch's scope (joint session history, navigation pipeline, applicationCache) | later items in this lane's queue |

## 2. Design rulings (engineering judgement, recorded before coding)

1. **Auxiliary contexts are group-scoped, not process-static.** Named lookup must not see
   contexts opened by an unrelated page in the same worker process. The registry keys on
   the *unit of related browsing contexts*: the top-level engine plus every engine
   reachable from it (nested iframe engines found by live tree walk, auxiliary engines
   recorded at open time). A `ConditionalWeakTable` maps member engines to their group so
   the group dies with its engines.
2. **Synchronous creation, honest limits.** `open()` parses the auxiliary document
   synchronously (the same `Parser.ParseChildPage` pipeline iframes use). Consequence,
   recorded not hidden: the auxiliary window's `load` fires inside `open()` for simple
   pages, where a browser fires it as a task — `win.onload = …` set after `open()` returns
   cannot fire until the pumping patch (below) lands. Tests needing that are expected to
   stay red this batch; no false green is claimed.
3. **Two patch requests to S3 file with this batch** (custody: `JsEngine.cs`,
   `QuickJsInterop.cs` are S3's):
   - **P-S4-1 (pumping):** `JsEngine.NestedEngines()` should also yield the group's
     auxiliary engines (enumeration provided by S4's registry) so `DrainTree` reaches them.
   - **P-S4-2 (proxy sets):** the dynamic-members JS Proxy in `QuickJsInterop.WithDynamicMembers`
     has only a `get` trap; a `set` trap routing to an optional
     `IJsDynamicMembers.SetMember` would let `win.onload = fn` reach the target window
     (today it becomes a wrapper expando the target never sees — measured by probe).
4. **`close()` keeps the engine alive.** `closed` flips and the context leaves the named
   registry, but the engine is not disposed at close (property reads like `win.name`
   after close must keep working — `creating_browsing_context_test_01` subtest 3). Disposal
   happens with the group.
5. **Script-closable (REC §6.1):** auxiliary contexts created by `window.open` are
   script-closable; iframe and top contexts are not (this batch). `close()` on a
   non-script-closable context is a no-op.
6. **No cross-track edits; no manifest edits; no family flips.** This batch adds engine
   behavior and unit pins only. Whole-family flips wait for the cluster rerun and the
   co-sign rule.

## 3. Probe evidence (measured on the base tree, `290630a5`)

- `typeof window.opener` → `"undefined"` (tests asserting `opener === null` fail today).
- `window.open('', 'x', 'noopener')` → `null`; `window.open(url, '_blank')` → `null`
  (the always-null stub).
- `w.onload = fn` on a `JsWindowProxy` wrapper: set succeeds, `typeof w.onload` reads
  `function` back **from the wrapper expando**, but the target engine's `onload` global
  stays `undefined` — the handler never reaches the target window.
- `w.name = 'xyz'`: set succeeds as an expando; the declared getter still reads the
  target's global (unchanged) — a C# setter is required to route writes.
- `w.location.href` / `w.document.body.textContent` read through the proxy correctly
  (same-origin), so the proxy plumbing itself is sound.

## 4. Expected flips (hypotheses to verify, not claims)

- `window-open-invalid-url.html` → pass (SyntaxError before any context work).
- `window-open-defaults.window.js` → pass (named lookup identity with `window[0]`).
- `creating_browsing_context_test_01.html` → subtests 2–4 pass; subtest 1 (async
  `win.onload`) stays red until P-S4-1/P-S4-2 land.
- `closed-after-close.html` → pass if `w[0]` indexed access and close semantics land.
- `auxiliary-browsing-contexts/opener.html` window.open subtest → pass if the aux page's
  parse-time `opener.postMessage` reaches the opener's pumped queue.
- `browsing-context-names/choose-_self-*.html` etc. → pass only if the iframe re-parse
  navigation lands this batch; otherwise recorded as the next item.

Zero-loss rule: every path green on the base tree must stay green (`--baseline` against
`artifacts/lanes/html5/B-pass.txt` plus the S4 cluster's own before-list).

## 5. Measured results (after the batch)

Verification identity: worktree at `290630a5` + this batch's changes, WPT pin `4fea7806`,
manifest `3545ab86…`, .NET 10 runtime. All runs `--suite html5` with `--baseline`;
**every run exited 0 — zero losses on every gate**:

| Run | Filter | Result | Baseline gate |
| --- | --- | --- | --- |
| Canary (199-path stratified sample, all lanes) | `@canary.txt` | 155/155 pass | 155/155 held, 0 regressed, 0 missing (vs combined A+B+C pass lists, 1,610 paths) |
| Sandboxing cluster | `^html/browsers/sandboxing/` | 5/20 pass | 3/3 held, 0 regressed |
| Main cluster shard 0/2 | `^html/browsers/the-window-object/\|^html/browsers/windows/` | 8/77 pass | 3/3 held, 0 regressed |
| Main cluster shard 1/2 | same | 8/76 pass | held, 0 regressed (exit 0) |

**Confirmed flips (fail → pass, measured in the after reports and post-fix bisects):**

1. `the-window-object/window-open-invalid-url.html` — SyntaxError on invalid URL.
2. `the-window-object/open-close/closed-after-close.html` — aux creation + `w.document` +
   `w.close()`/`w.closed` + `w[0]` indexed access.
3. `the-window-object/open-close/open-features-tokenization-noopener.html` — the full WPT
   boolean-feature tokenization file.
4. `the-window-object/open-close/open-features-tokenization-noreferrer.html` — same for
   noreferrer.
5. `windows/browsing-context-names/choose-_blank-001.html` — `_blank` creates an auxiliary
   context from an iframe caller.
6. `windows/browsing-context-names/choose-default-001.html` — default target resolution.
7. `windows/browsing-context-names/choose-_self-001.html` — `_self` re-navigates the
   calling iframe with the script-set `window.name` carried across (parse-time fix).

`creating_browsing_context_test_01.html` improved 0/4 → 2/4 subtests (the synchronous
empty-url/name subtests pass; the absolute-URL subtest still needs async load — P-S4-1/
P-S4-2). `closed-attribute.window.js` improved: the same-origin auxiliary subtest flipped
to pass (before: "cannot read property 'closed' of null").

**Parse-time globals fix (added after the first verification round):** the first after-
reports showed `opener.html` and `choose-_self-001.html` still red because auxiliary-page
scripts run *during* the parse while name/opener were set after it. The fix arms both
globals through `JsEngine.OnCreated` (registry `BeginInit`/`EndInit`, first engine on the
thread consumes) before `ParseChildPage`, and carries a script-set `window.name` across
iframe re-parses by transiently swapping the frame element's name attribute (SetParentContext
reads it before the script loop). `JsWindowProxy.GetOpener` gained a fallback that reads
the target's opener global when no auxiliary record exists (contexts navigated by
window.open carry the opener there). `ResolveOpenUrl` passes `blob:` URLs through to the
in-process registry untouched.

**Post-fix verification (all green):**

- Units: `WindowOpenTests` + `WindowOpenParseTimeTests` **21/21** (incl. a blob:-URL
  end-to-end test where the auxiliary page's parse-time script observes
  `window.name`/`window.opener`/`window.top`), `HistoryTests` 5/5, `SandboxTests` 8/8,
  `ClickTargetTests` 7/7, `HitRegionTargetTests` 5/5, `TestDriverTests` 3/3,
  `DocumentWriteTests` 14/14.
- Canary re-run **after** the fix (the OnCreated handler is process-global, so this was
  mandatory): **155/155 pass, baseline 155/155 held, 0 regressed, 0 missing** — identical
  to the pre-fix canary.
- Post-fix WPT bisects (each prefix run standalone to completion): `open-close/` (8 paths;
  `closed-after-close` still pass), `window-open*` (10 paths; `window-open-invalid-url`
  still pass), `browsing-context-names/` (16 paths; **`choose-_self-001.html` NEW PASS** —
  the name carry works; `choose-_blank-001`/`choose-default-001` still pass),
  `auxiliary-browsing-contexts/` (10 paths, all expected residuals), and the remaining
  small prefixes (`noreferrer-*`, `opener-string`, `browsing-context-window`,
  `browsing-context.html`, `window-opener` — all expected residuals: opener IDL setter/
  descriptors, hyperlink `rel=noreferrer` targeting, `document.referrer`/compatMode gaps).
- Runner note for the integrator: the `@file`+`--shard` filter combination stalled in this
  environment (parent processes frozen while workers churned; every `^prefix` run, with or
  without `--shard`, completed normally). The focused re-verification was therefore done
  as standalone `^prefix` bisects instead; the stalled runs were stopped and their orphan
  child processes cleaned up. Worth a look in `Lite.Conformance` (shared custody).

**Remaining red, classified (not regressions — all were red before, most blocked on
recorded gaps):**

- **P-S4-1/P-S4-2 gated** (aux pumping, proxy set trap): `creating_browsing_context_test_01`
  subtest 1, `close-method.window.js`, `closed-attribute` cross-origin rows,
  `navigate-to-about-blank-while-initial-load-pending.html`, the `close_*` handler files
  (beforeunload/pagehide/unload/defer on close — discard-task semantics).
- **P-S4-3 gated**: `window-open-defaults.window.js` (`window[0]` on the global itself).
- **BroadcastChannel absent** (S6 custody): `window-open-noopener.html` variants,
  `noopener-noreferrer-BarProp/sizing`, `close_noopener_beforeunload`, `script-closable`.
- **Python-handler harness gap** (stash-put/take.py): `sandbox-disallow-popups.html` (the
  window.open-null assertion itself passes; the stash check cannot run).
- **RemoteContextHelper/dispatcher harness**: `named-lookup-noopener.html`,
  `named-lookup-scoped-to-browsing-context-group.html`, `duplicate-name-order.html`,
  `no-proactive-swap-*.html`.
- **PrefixedLocalStorage cross-context signaling** (storage events across engines):
  `opener-noopener.html`, `opener-noreferrer.html`, `choose-_self-002.html`,
  `choose-_top-001.html` and other PrefixedLocalStorage-driven files.
- **Engine gaps outside this batch's scope**: term-nesting-level popup block
  (`no_window_open_when_term_nesting_level_nonzero`), popup geometry/BarProp
  (`open-features-*` geometry files, `window-open-popup-behavior`,
  `window-open-windowfeatures-values`, `open_initial_size`), javascript: URL execution,
  iframe-removed `closed` detection, `document.domain` files, frameElement files,
  parent/top cross-frame files, print files (harness), manual files (unsupported).
- **Lazy-iframe ordering**: `choose-existing-001.html` — the calling iframe's script runs
  during the top page's parse before the document-order-later sibling iframe exists
  (K1 live-script ordering, S1 territory); the named lookup cannot see a context that has
  not been parsed yet.
- **`embedded-opener.html`**: first assertion (opener on a context navigated by
  window.open) addressed by the parse-time fix; the file still needs the opener IDL
  setter + `getOwnPropertyDescriptor` on the proxy (P-S4-2 territory).
