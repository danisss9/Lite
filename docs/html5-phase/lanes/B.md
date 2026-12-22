# Lane B — environment: browsing contexts, navigation, forms, editing/selection, dependency floor

Batch: **HB8 (dependency floor)** — classification before code.
Branch: `vibe/dependency-floor-hb8-review`, cut from `main` at `9147e6a5`.

## 0. Custody and queue order

Exclusive edits: `Lite/BrowserWindow.cs`, `Lite/Interaction/**`, `Lite/Network/**`,
`Lite/Models/{DocumentState,Page,HitRegion}.cs`, and in `Lite/Scripting/Dom/`: `JsWindow`,
`JsWindowProxy`, `JsHistory`, `SessionHistory`, `JsLocation`, `JsNavigator`, `JsWorker`,
`JsXmlHttpRequest`, `JsFetch`, `JsUrl`, `JsUrlSearchParams`, `JsStorage`, `JsMessageChannel`,
`JsPluginArray`, `JsBlob`, `JsFormData`, `JsFileList`, `JsSelection`, `EditingCommands`,
`JsStyle`, `JsStyleSheet`. Shared files change only through a patch request recorded here (§7).

Queue order for this lane, per the batch plan's HB8 row (a batch that depends on nothing and runs
from HB0 in parallel):

1. **HB8 classification** — `^fetch/|^cors/|^url/|^cookies/|^FileAPI/|^mimesniff/|^uievents/`
   (769 manifest entries). Review each against the 2014 dependency snapshot; confirm it or
   reclassify it `post-target`. **Done in this batch (§2).**
2. HB8 engine work on what remains (K3 `window.open`, joint session history, frame document
   identity, form submission and constraint validation, fetch/CORS/cookies/File API, focus and hit
   testing) — §4 for what this batch took, §5 for what it parked.
3. Then this lane's HB5/HB6 material (browsing contexts, interaction, editing) once HB8's floor is
   measured.

### Documentation gap found at kickoff (recorded, not silently worked around)

Three of the four kickoff documents do not exist in the repository on any branch:
`docs/html5-phase/README.md`, `docs/html5-three-lane-plan.md` and `docs/html5-phase/lanes/B.md`.
Only `docs/html5-batch-plan.md` exists, and only on `vibe/html5-hb1-encoding` (read via
`git show`; it governs batch order). This file is the lane doc that was missing. The lane plan's
custody table and truth rules are therefore taken from this batch's own task statement and from
the batch plan's §3 and §6 until the plan document lands.

## 1. Measurement

The cluster is **769 manifest entries**: 437 `included`, 327 `post-target`, 5 `profile-excluded` at
kickoff, and **392 / 372 / 5** after this batch (manifest total unchanged at 12,575).

### 1.1 The harness had to be provisioned before any number meant anything

`Lite.Conformance/vendor/**` and `Lite.Conformance/artifacts/**` are both gitignored, so this
worktree started with **no vendored tests and no WPT case-kind manifest**. I copied the pinned
corpus (`vendor/wpt` at `4fea7806`, the revision in `test-suites.lock.json`) in, but the first two
cluster runs here were still **unprovisioned**: `WptCatalog.ManifestPath` is
`artifacts/wpt-manifest.json`, and without it `CatalogCase(path)` returns null, so every page is
executed as a testharness page. The measured effect on this cluster: manual-kind cases burned their
whole budget and reported `timeout` (18 of them), the two reftest pages ran as testharness, and the
crashtests ran as ordinary pages.

The manifest now in place came from the sibling worktree `b9-row1d` and is verified, not assumed:
`sha256 = 3545ab86…` equals its own `meta.json` `manifestSha256`, its `suiteLockSha256` equals this
worktree's `test-suites.lock.json`, and its `revision` equals the pin. With it, the runner routes
kinds properly and the same cluster reports 18 `unsupported` (the manual cases) where it used to
report timeouts.

Every count below is **anchored-prefix filtered** (see §7.2) and comes from the provisioned run.

### 1.2 Counts, before → after

| root | kickoff | after the classification pass |
| --- | --- | --- |
| `fetch/` | 526 entries | 180 cases: 3 pass / 165 fail / 10 empty / 2 timeout |
| `uievents/` | 70 entries | 73 cases: 6 pass / 48 fail / 6 empty / 7 timeout / 6 unsupported |
| `FileAPI/` | 67 entries | 63 cases: 0 pass / 48 fail / 2 empty / 1 timeout / 12 unsupported |
| `cookies/` | 70 entries | 33 cases: 1 pass / 31 fail / 1 empty |
| `url/` | 25 entries | 38 cases: 4 pass / 34 fail |
| `cors/` | 27 entries | 22 cases: 1 pass / 3 fail / 18 empty |
| `mimesniff/` | 6 entries | 4 cases: 1 pass / 3 fail |
| **total** | **769 entries** | **413 cases: 16 pass / 332 fail / 37 empty / 18 unsupported / 10 timeout** |

Unprovisioned, the same cluster read 478 cases / 17 pass / 393 fail / 43 empty / 25 timeout. The
difference is harness, not engine: the manual cases moved from timeout to `unsupported`, the two
crashtests came out green, and the 13 `tentative` entries left the queue (§2.3).

The dependency floor is **3.9% green over a mostly absent engine** — no `Request`/`Response`/
`Headers` constructor (`fetch/` 165 failures), no `FileReader`, `new File(…)` an illegal
constructor, eighteen `cors/` pages `empty` because the CORS harness cannot initialise, and `url/`
34 failures dominated by the missing URLUtils surface on elements (§4.2). That is the honest shape
of the floor, and it is what the 45 reclassifications and 392 confirmations were made against.

### 1.3 The gate

`--baseline` against this lane's own list (`artifacts/lanes/html5/B-pass.txt`, 16 paths banked from
the provisioned run):

```
html5: 16/468 reviewed tests passed; this is not a profile-readiness claim.
html5: baseline 16/16 in-scope passing paths held (0 regressed, 0 missing).
exit 0
```

Evidence identity: revision `711d3841`, source `3a2261f2`, engine `af6306b8`, harness `8ef3b0ac`,
suite inputs `f77e9ff1`, native build `fcccda0f`, `completed: true`.

### 1.4 Batch HB9: what the pointer fix and the triage measured

- **Pointer movement events did not exist.** `OnMouseMove` only updated `:hover`; no dispatch site
  for `mousemove`/`mouseover`/`mouseout`/`mouseenter`/`mouseleave` existed anywhere in `Lite/`. Six
  `uievents` pages had therefore been recorded as `timeout` (they `setup({explicit_timeout: true})`
  and wait for events that never come). Implemented per UI Events §3.5; **four of them now pass** in
  0.7–2.7 s: `mouseevents-mousemove.htm`, `mousemove-across.html`, `mousemove-between.html`,
  `mouseover-out.html`.
- **Banked list promoted 16 → 20 → 22**, each step re-run with `--baseline` (`20/20`, then `22/22`,
  0 regressed, 0 missing). `B-pass.txt` lives under gitignored `artifacts/`, so the paths are also
  recorded here — that is the durable copy: the four pointer paths above, plus
  `wheel-basic.html` and `wheel-scrolling.html`, which pass once the bridge has a `wheel` op **and**
  the wheel event targets the element under the cursor rather than the scroll container.
- **The Fetch surface (custody granted for two files, this batch only).** `JsHeaders` and
  `JsResponse` live in `Lite/Scripting/Dom/JsFetch.cs` (this lane); the globals are registered in
  `Lite/Scripting/JsEngine.cs` and the interface rows are in `WebIdlInterfaces.cs`, in the same
  commit. **Two of the four blocked cases pass:** `fetch/api/headers/headers-structure.any.js`
  (8 subtests) and `fetch/api/response/response-init-001.any.js` (9 subtests) — banked list
  22 → 24, gate `24/24 held, 0 regressed, 0 missing`. The other two
  (`request-clone.sub.html`, `request-init-003.sub.html`) moved off `'Headers' is not defined` and
  now report `'Request' is not defined`; **`Request` is deliberately not shipped**, because both
  pages assert `referrer: "http://{{host}}:{{ports[http][0]}}/"` and are therefore blocked on the
  harness's template substitution before a `Request` could be measured — inventing the interface to
  chase an unmeasurable delta is exactly what this lane does not do. One line-item beyond the
  literal custody grant, named so it can be reverted: `Headers: null, Response: null` added to the
  *non-element* interface table inside `InterfaceBootstrap` (JsEngine.cs), because `__lite_brand`
  only rewrites a prototype when the interface has a `protos` entry — without it
  `new Headers() instanceof Headers` is false, which is the thing the grant asked to get right. No
  element-interface row was touched and nothing was reordered.
- **`Request` closed the Fetch surface.** With the template pass landed, the two cases that were
  blocked on it became measurable and both pass: `request-clone.sub.html` (2 subtests) and
  `request-init-003.sub.html` (4 subtests) — banked list 24 → 26, gate `26/26 held, 0 regressed, 0
  missing`. Registration used the extended custody definition: `SetValue` + `WebIdlInterfaces` row +
  non-element `protos` entry, one commit.
- **An unresolvable host is now a prompt network error.** `.headers`-served tokens made
  `www1.127.0.0.1` a real name that does not resolve, and the failure had been left to the socket
  handler's connect budget — long enough that `cors/status-async.htm` reported *nothing* instead of
  17 verdicts. `Lite/Network/HostResolution.cs` (new) fronts both request paths (cached, IP-literal
  fast path), XHR fires `error` at `readyState 4`/`status 0`, fetch rejects, and the session's
  handler is `SocketsHttpHandler` with a 2 s `ConnectTimeout` for every other request. Measured:
  `status-async.htm` back to 17/24 reporting; `credentials-flag.htm` 11 subtests green and 3 still
  timing out. **The 11 are deliberately not credited** — they are green because the name does not
  resolve, not because a CORS decision was made. Banked list stays 26/26.
- **What the template pass did to the triage.** This lane's 26 template-blocked paths were re-run:
  23 went from `empty` to honest `fail` with real assertions (`cors/*` now fails on the missing
  python handlers, `uievents/textInput/*` on the never-dispatched `textInput` event), and 3 stayed
  empty for three named reasons — `www2.` host mapping, an IDN host, and one `.any.js` page that
  still shows raw `{{host}}`, which suggests the substitution does not reach `.any.js` sources.
  Cluster counts shift for that reason, not from a regression.
- **`relatedTarget` is set** on the boundary events (both the bubbling pair and the enter/leave
  chain) — the gap named in the previous batch's patch request 8 is closed in this lane's own
  dispatch, and a point outside the viewport now has no hit target, so a pointer leaving the window
  reports `relatedTarget === null`.
- **Triage of this lane's non-pass set** (47 of the 413-case cluster: 37 `empty`, 10 `timeout`, plus
  the 18 `manual` cases), re-run alone so the buckets are reproduced rather than inherited: 26 of the
  37 `empty` are the harness (no WPT template substitution: 24 parse-time `invalid property name`,
  2 garbage URLs), 6 are engine hang-in-worker, 4 are this lane's missing `Headers`/`Response`, 1 is
  Lane A's `new File`. Of the 10 `timeout`: 4 fixed here, 2 are the missing `wheel` bridge op, 1
  `reftest-wait` that depends on a blob-URL image, 1 that needs the python handler + userinfo URLs,
  1 crashtest undetermined under the 10 s budget. Verdicts and evidence: `rulings-batch-9.md` §2–§3.
- **The "584" encoder family is not measurable yet, and is not in `B.terms`.** It is
  `encoding/legacy-mb-*-encode-form` (46 paths expanding to `?1-1000`… chunks of 1000 subtests). A
  five-family sample on the merged tree (Lane C's encoders in) shows every chunk-case failing with
  `harness status 2` and per-subtest `status 3` — the pages do not finish their own loop, so the
  encoder is never reached. **No delta claimed.** Needs budget headroom (`Wpt/test-timeouts.txt`,
  shared) before any attribution. Details: `rulings-batch-9.md` §7.

### 1.5 Batch HB10: hit-region geometry and event-target identity

Two defects, both in this lane's custody, both found by reading `click-on-body.html` instead of the
outcome. The case had been `fail` for three batches with the right *node* and the wrong *answer*.

- **A block's margins took the pointer.** `Lite/Drawer.Text.cs:54` registered the hit region of every
  P/H1–H6/LABEL from `box.MarginBox`. A margin is not part of the element for hit testing (CSS 2.1
  §8.1 makes it transparent and outside the border edge; the pointer over a margin belongs to
  whatever is painted behind), so `#guineapig`'s 100px bottom margin swallowed the click that the
  page deliberately exposes as `<body>`'s blue strip, and the region answered for *every* path that
  reads a topmost region: mousedown, mouseup, click, the hover target and the `InputAction`
  dispatch. The refusal now lives where the region is consumed, in this lane's own file:
  `BrowserWindow.RegionClaimsPoint` refuses exactly one claim shape — inside the node's margin box
  and outside its border box — so widget sub-rects, inline fragments and the frame overlay answer as
  before. `HitRegion.CursorAt` took an optional `claims` filter so the cursor is honest over the same
  gaps (CSS 2.1 §18.1). The registration itself is still `MarginBox` and stays open as **patch
  request 9**.
- **A trusted event carried a target that was not the element's wrapper.** The click and keydown
  paths built `new Scripting.Dom.JsElement(engine, node)`, bypassing `JsElement.For` and its
  per-realm identity cache, so `event.target === document.body` was **false** for every
  user-agent-generated click even when the node was right, and expandos set from script were
  invisible on the event target. Measured directly: a DOM `document.body.click()` gave `same=true`
  and a visible marker; the testdriver click on the same page gave `same=false` and no marker. Both
  sites (`DispatchClickWithCoords`, `DispatchKeyEvent`) now go through `JsElement.For`.
- **Measured**, `--filter "@…/B-hit.terms"` (`^uievents/`, 73 cases), fixes stashed and restored:
  **pass 13 → 16, fail 53 → 50, unsupported 6 → 6, timeout 1 → 1** — three flips, all
  `fail → pass`, no path regressed, no path left the queue: `click-on-body.html`, `click-on-div.html`,
  `click-on-html.html`. Banked list **26 → 29**, gate `29/29 held, 0 regressed, 0 missing`.
- **Pinned by** `Lite.Tests/HitRegionTargetTests.cs` (5 tests). With both fixes stashed, 4 of the 5
  fail (`guineapig@84` instead of `BODY@84`, `same=false` on click and on keydown, `Pointer` cursor in
  the margin); the fifth — a click *inside* the paragraph still targeting the paragraph — passes
  either way by design, which is the point of keeping it.
- **Next in the queue, diagnosed not taken:** the click target of a *crossed* press is wrong. UI
  Events §3.5 makes `click` target the nearest common inclusive ancestor of the mousedown and
  mouseup targets; this engine dispatches it to the mouseup target, and for sibling pairs it does not
  dispatch at all (the region loop `break`s after the first claimed region). Evidence from the same
  run: `uievents/click/click_event_target_siblings.html` expects `click@div_container`, got
  `click@blue_div` then nothing for the button and link pairs;
  `click_event_target_child_parent.html` expects `click@link_container2`, got no click. That is
  `OnMouseUp` in this lane's file and the next batch's first item.

### 1.6 Batch HB11: a crossed press clicks the common ancestor

- **The rule** (UI Events §3.5): `click` is targeted at the nearest common inclusive ancestor of the
  `mousedown` and `mouseup` targets, and the activation behaviour that follows belongs to that
  retargeted target. The engine targeted the release node and ran *its* activation, which is why
  `click_event_target_siblings.html` showed `click@blue_div` instead of `click@div_container` and
  then truncated: the link pair's "click" followed `link2`'s hyperlink mid-test.
- **Implementation** (`Lite/BrowserWindow.cs`, this lane): `OnMouseDown` holds `_pressTarget`;
  `ResolveClickTarget` walks from it to the nearest ancestor that is also an inclusive ancestor of
  the release node *and* has a DOM identity — anonymous block/line boxes stand in for their element,
  so a press on one child of a block-level link and a release on its sibling clicks the link, not the
  box between them. Activation then runs on that target's own hit region (so "press one button,
  release its sibling" clicks the container and submits nothing, while a crossed press whose shared
  ancestor *is* a link still follows it). Press and release on one element is untouched: same target,
  same region index, same single `click`.
- **The four ways it goes wrong, all closed:** no double dispatch (the ordinary path keeps the
  region index it always used); activation keys off the retargeted target only; the held target is
  cleared on a new press, on a pointer outside the frame, on `mouseup` with no prior press and on any
  navigation; and when the two targets share no element the answer is *no click at all*, not a click
  at the root. A press target removed between press and release is resolved over its remaining chain,
  which is the DOM's own answer.
- **Measured**, `^uievents/` (73 cases). Provenance for the "before": base commit **`d5822993`**
  (content identical to merge `1e9acc23`), produced by **`git stash push Lite/BrowserWindow.cs`**,
  rebuild, run, `git stash pop` — one source file, named here because a click/activation change
  touches the input path. After is the same tree with the change.

  | | pass | fail | unsupported | timeout |
  |---|---|---|---|---|
  | before (`d5822993`, `BrowserWindow.cs` stashed) | 16 | 50 | 6 | 1 |
  | after (this batch) | **18** | 48 | 6 | 1 |

  Two flips, both `fail → pass`: `uievents/click/click_event_target_siblings.html`,
  `uievents/click/click_event_target_child_parent.html`. The 16 paths green before are green after —
  `click-on-{body,div,html}.html`, `click_events_on_input.html`, `mouseover-out.html`, the four
  `mousemove*` cases, the wheel pair and the rest. Banked list 29 → 31, gate
  `31/31 held, 0 regressed, 0 missing`.
- **Pinned by** `Lite.Tests/ClickTargetTests.cs` (7 tests). Three fail on the pre-change tree
  (`mousedown@red,mouseup@blue,click@blue`; the link pair truncating; no navigation for a press that
  crosses inside a link). The other four are guards for the new mechanism — abandonment outside the
  frame, removal between press and release, and the two preservation cases — and they pass either
  way by design, which is the point of keeping them.
- **Found while pinning it, queued:** a same-document **link activation dispatches no `click` event**
  at all — the `Href` branch navigates and breaks before the click dispatch. So an `<a>` click is a
  bare navigation here; `uievents/click/*` cases that listen for the click on a link cannot pass
  until that is fixed. That is the click path in this lane's file and the next item after this one.

## 2. Classification rulings (applied by script, never by hand)

Only writer: **`scripts/review-hb8-dependency-floor.py`** — dated, idempotent by an `HB8` marker,
structural invariants checked before it writes, and byte-shape preserving (a no-op round trip of
the manifest is byte-identical, verified before the first real run).

`scripts/propose-html5-applicability.py --apply` **cannot perform this pass**: it only *appends*
paths the manifest does not already hold ("Existing entries always win") and it refuses to write
`included`, so a reclassification of an existing entry has no route through it. That is a tooling
gap, recorded as a patch request in §7.1; the precedent the batch plan cites for this exact work
(`scripts/review-phase1b-post-target-cleanup.py`) is the pattern followed instead.

Totals: **45 entries reclassified `post-target`** (32 read against their 2014 snapshot, 13 by the
`.tentative` rule of §2.3), **193 letter-keyed `post-target` reasons re-cited**, **392 applicable
entries confirmed in place**. Manifest effects: `included` 5,500 → 5,455; `post-target` 5,629 →
5,674.

### 2.1 The 32 snapshot reclassifications, by feature (each a ledger reduction)

| # | N | Path(s) | Why it is not a 2014 obligation (REC clause → pinned dependency snapshot) |
| --- | --- | --- | --- |
| 1 | 1 | `url/urlsearchparams-size.any.js` | `URLSearchParams.size` added to the URL Standard in 2023 (whatwg/url#734). 2014 IDL: append/delete(name)/get/getAll/has(name)/set/stringifier. REC §2.5.2. |
| 2 | 1 | `url/urlsearchparams-sort.any.js` | `sort()` added 2018; no ordering step in the 2014 interface. REC §2.5.2. |
| 3 | 1 | `url/urlsearchparams-foreach.any.js` | iterable declarations (forEach/entries/keys/values) added 2016; the 2014 interface is a plain stringifier. REC §2.5.2. |
| 4 | 1 | `url/urlsearchparams-delete.any.js` | two-argument `delete(name, value)` is post-2014 (`params.delete('a','c')`, line 70). REC §2.5.2. |
| 5 | 1 | `url/urlsearchparams-has.any.js` | two-argument `has(name, value)` is post-2014 (`params.has('a','b')`). REC §2.5.2. |
| 6 | 1 | `url/url-statics-parse.any.js` | static `URL.parse()` added 2023 with `canParse()`; the 2014 IDL has neither. REC §2.5.2. |
| 7 | 2 | `url/IdnaTestV2.any.js`, `url/IdnaTestV2-removed.any.js` | `IdnaTestV2.txt` is the Unicode IDNA corpus first published with Unicode 10.0 (2017); drives UTS46 transitional/non-transitional processing the 2014 [URL] snapshot predates. REC §2.5.2. |
| 8 | 2 | `fetch/api/request/destination/fetch-destination.https.html`, `…-prefetch.https.html` | `Request.destination` (2016) **and** a Service Worker harness (`service_worker_test()` at initialisation, 2015+). The four sibling files of the same directory were already `post-target` from the 2026-11-05 review; these two were left `included` by an inventory batch that recorded only that they failed. REC §2.6.2. |
| 9 | 1 | `fetch/api/request/request-reset-attributes.https.html` | Runs only inside a service worker global (2015+); no worker-registration step in REC §2.6.2's fetch. |
| 10 | 1 | `fetch/api/request/request-init-priority.any.js` | `RequestInit.priority` post-2014 (reworked 2023). REC §2.6.2. |
| 11 | 1 | `fetch/api/headers/header-setcookie.any.js` | `Set-Cookie` visibility and `getSetCookie()` postdate 2014, when Set-Cookie was a forbidden response-header name with no `Headers` entry. REC §2.6.2. |
| 12 | 4 | `fetch/api/request/request-keepalive-quota.html`, `fetch/api/redirect/redirect-keepalive.any.js`, `…redirect-keepalive.https.any.js`, `fetch/api/cors/cors-keepalive.any.js` | `Request.keepalive` (2016); the 2014 fetch has no outliving-request queue. REC §2.6.2. |
| 13 | 1 | `fetch/api/request/request-structure.any.js` | Asserts the Request attribute inventory itself: `destination` (2016), `duplex` (2019), `priority`. REC §2.6.2. |
| 14 | 5 | `fetch/api/basic/stream-safe-creation.any.js`, `…/stream-response.any.js`, `…/error-after-response.any.js`, `fetch/api/crashtests/huge-fetch.any.js`, `fetch/api/response/response-cancel-stream.any.js` | ReadableStream bodies (2015); the 2014 Body mixin is arrayBuffer/blob/formData/json/text over a byte sequence. REC §2.6.2. |
| 15 | 3 | `fetch/api/cors/cors-preflight-referrer.any.js`, `fetch/api/redirect/redirect-referrer.any.js`, `…-referrer-override.any.js` | `RequestInit.referrerPolicy` and the per-response referrer policy were split into the Referrer Policy specification (2015+); the 2014 RequestInit carries `referrer` (a URL) only, and REC §2.6.2 fixes the referrer from the referring document. These three files assert nothing else. |
| 16 | 1 | `fetch/connection-pool/network-partition-key.html` | Network partition keys (2022; the file links `fetch.spec.whatwg.org#network-partition-keys`). REC §2.6.2 has one connection pool. |
| 17 | 1 | `cors/preflight-cache-partitioning.sub.window.js` | Preflight-cache partitioning by top-level site (2020+); the 2014 CORS protocol keys the cache by URL and credentials mode only. REC §2.6.7. Also needs `{{hosts[alt][]}}`. |
| 18 | 2 | `FileAPI/BlobURL/cross-partition-navigation.https.html`, `…-self-fetch.https.html` | Storage partitioning of Blob URL navigation; the files drive `cross-origin-embedder-policy/credentialless` and `anonymous-iframe` dispatchers (2020+). 2014 [FILEAPI] `createObjectURL` has a single URL store. REC §2.6.2, §4.10.5.1.14. |
| 19 | 1 | `FileAPI/url/url-lifetime.html` | Worker-termination Blob URL revocation and a per-environment Blob URL store are post-2014 (2014 revokes on document unload); its execution surface is a worker global, which the 2026-10-24 scope decision excludes. |
| 20 | 1 | `FileAPI/historical.https.html` | Service Worker harness (2015+) plus an assertion that `File.lastModifiedDate` is *absent* — a File API member removal after the 2014 snapshot, which still defines it. REC §4.10.5.1.14. |

Two of these (row 1 and row 12's `request-keepalive-quota.html`) were **passing** before the
reclassification. They were reclassified anyway: a 2023 `size` getter or a 2016 keepalive queue is
not 2014 evidence, and counting a green that binds later-than-pinned behaviour is the mirror image
of implementing later behaviour to earn one. Both were therefore dropped from this lane's passing
list (`artifacts/lanes/html5/B-pass.txt` names them explicitly).

Deliberately **not** reclassified, because the file mixes a later member with 2014-target
assertions and a whole-file reclassification would delete a real obligation:

- `fetch/api/basic/referrer.any.js` — four `referrerPolicy` subtests beside two `Request.referrer`
  subtests that assert REC §2.6.2's referrer determination.
- `cookies/name/name.html` — one cookie-prefix subtest (2015+) among 26 RFC 6265 name tests.
- `cookies/attributes/attributes-ctl.sub.html` — SameSite is the vehicle for RFC 6265 §5.2
  control-character parsing; the assertions are about the CTLs.
- `fetch/origin/assorted.window.js` — `Origin`-header behaviour (REC §2.6.2, §5.3) with
  referrer-policy as fixture.
- `uievents/**` — DOM Level 3 Events is the pinned snapshot; the blockers are harness (testdriver
  input automation, multi-frame procedures) and engine gaps, not classification.
- `fetch/api/request/request-init-001.sub.html`, `…-init-003.sub.html`, `…-clone.sub.html` — each
  asserts the whole `RequestInit` member set (method, referrer, mode, credentials, cache, redirect,
  integrity, headers, body — all 2014) *through* one table entry that reads `referrerPolicy`, and
  003 additionally expects `referrerPolicy: ""` in `expectedDefault`. They are de facto `mixed`:
  the 2014 obligation is real, and the file cannot go green without the 2015 member. Deleting the
  obligation to make the number move would be the wrong trade, and implementing the 2015 member to
  make it move would be later-than-target behaviour. Recorded here as the candidate set for the
  manifest's `mixed` + assertion-inventory instrument (which today has exactly one entry in the
  whole manifest), not reclassified. `fetch/api/basic/referrer.any.js` is in the same position and
  can be split the same way.

### 2.2 The 193 re-cited reasons

A 2026-11-05 static sweep classified 193 of this cluster's entries `post-target` with reasons keyed
on the file-name initial letter ("F — the directory's own feature postdates the 2014 REC"). The
verdict is right; the citation was empty. Each directory now carries its dependency clause:
`fetch/metadata` 70 (Fetch Metadata headers, 2017+), `fetch/fetch-later` 36 (fetchLater, 2023+),
`fetch/corb` 22 (CORB, 2018+), `fetch/orb` 13 (ORB, 2019+), `fetch/compression-dictionary` 11
(2023+), `cookies/samesite` 20 (RFC 6265bis, 2016+), `cookies/prefix` 11 (`__Host-`/`__Secure-`,
2015+), `cookies/partitioned-cookies` 6 (CHIPS, 2020+), `cookies/schemeful-same-site` 4 (2020+).
Entries that already carried a specific dated citation were left alone (30 of them).

### 2.3 The 13 `.tentative` entries (13 reclassifications, no engine work implied)

WPT suffixes a file `.tentative` when its assertions do **not** match any agreed specification —
the behaviour is a proposal under discussion, so there is nothing to conform to, and implementing
it would mean implementing a proposal. That makes a tentative case the one entry class the WPT
corpus itself certifies as not a 2014 obligation, whatever the feature area. 13 of this cluster's
applicable entries are tentative and are now `post-target` with that citation:

`fetch/api/redirect/redirect-location-escape`, `fetch/content-encoding/zstd/big-window-zstd-body`,
`fetch/h1-parsing/h1-parsing`, `fetch/http-cache/{credentials,no-vary-search}`,
`fetch/security/dangling-markup/dangling-markup-mitigation` (and its `-data-url` variant),
`mimesniff/sniffing/{html-comment,mislabeled-binary-resource}`,
`uievents/mouse/{mouse_boundary_events_after_reappending_last_over_target,
offset_and_page_after_dispatch, synthetic-mouse-enter-leave-over-out-button-state-after-target-removed}`,
`cors/simple-requests-ch`.

One of those, `uievents/mouse/offset_and_page_after_dispatch.tentative.html`, was **passing** before
this rule; it is reclassified anyway, on the same reasoning as the two passing snapshot
reclassifications in §2.1 — a green that binds an unspecified proposal is not 2014 evidence.

## 3. HB1 review (`vibe/html5-hb1-encoding`) — sound, with one open question

Read, not merged. Verdict and reservation in `docs/html5-phase/rulings-batch-8.md §3`.

## 4. Engine work taken in this batch

`Lite/Scripting/Dom/JsBlob.cs`: Web IDL's **convert to a USVString** for the Blob constructor's
DOMString parts (File API §5.1 step 2 — the Blob that REC §2.6 fetches). Lone surrogates become
U+FFFD; surrogate pairs and non-NFC code points pass through unchanged; `size` counts the converted
bytes.

Pinned by `Lite.Tests/BlobUsvStringTests.cs`, 6/6 green: the conversion directly on five inputs
(lone low, lone high, high followed by non-low, a pair, a non-NFC code point), and two end-to-end
cases where the page builds the string itself so the code unit crosses the JS boundary —
`new Blob(['abc\uDC00def\uD800ghi']).text()` reads back the two-replacement form and `size` is 15,
and an astral code point stays four UTF-8 bytes.

Measured at WPT subtest level on the gate run: `FileAPI/unicode.any.js` "Test that unpaired
surrogates are replaced by Blob constructor" flips from status 1 to status 0. The file stays red
because three of its four subtests need `new File(...)`, which is `JsFile`, not this file.

Custody was held to `JsBlob` deliberately: every other file this cluster needs (`JsUrl`,
`JsUrlSearchParams`, `JsLocation`, `JsNavigator`, `JsXmlHttpRequest`, `JsWindowProxy`) is exactly
the set `vibe/html5-hb1-encoding` rewrites unmerged.

### 4.2 The encoding block handed over mid-batch (investigated, not taken)

Lane C's encoding batch handed this lane two mechanisms worth more than any single `fetch` entry.
Both were investigated here; neither is taken in this batch, and one of them is **not in this
lane's custody**:

1. **URLUtils on `a` and `area` — not this lane's file.** Lane C measured `a.search` as
   `undefined`. It is worse than that: in this cluster's provisioned run every
   `url/a-element*.html` subtest fails the same way, including `href`
   (`assert_equals: href expected (string) "http://example.org/" but got (undefined) undefined`).
   There is no URLUtils mixin on elements at all — `grep -rn URLUtils Lite/` returns nothing, and
   `Lite/Scripting/Dom/JsElement.cs` exposes no `protocol`/`host`/`hostname`/`port`/`pathname`/
   `search`/`hash`/`origin` member. `JsUrl` already parses and serialises correctly, so the fix is a
   thin delegation from the element wrapper to `new JsUrl(hrefAttribute, documentBaseUrl)`, but the
   file that must grow those members is **`Lite/Scripting/Dom/JsElement.cs`, which is not in this
   lane's custody**. Custody request: hand `JsElement.cs`'s URLUtils members to this lane (they are
   browsing-context/URL surface, not element reflection), or have the element lane make the change
   against a `JsUrl` helper. Sized: 8 `url/a-element*` cases × ~200 subtests each.
2. **`accept-charset` form-data encoding — this lane's file, parked on a dependency.**
   `Lite/Interaction/FormSubmitter.cs` builds `application/x-www-form-urlencoded` with
   `Uri.EscapeDataString` (`Encode`, line 203): that is UTF-8 always, escapes `*` as `%2A` where
   REC §4.10.22.6 leaves `*` literal, leaves `~` raw where the serializer escapes it as `%7E`, and
   ignores the form's `accept-charset` and the document's encoding entirely (HTML §4.10.22.6 step
   4: convert names and values to the selected encoding, *then* percent-encode the bytes). The
   serializer half is a ten-line fix in this lane. The *encoding selection* half needs an encoder,
   and `Lite/Encoding/` currently has decoders only (`WhatwgLegacyDecoders`), so it waits on Lane C's
   WHATWG encoder. Sized: 584 expanded entries, all of them blocked on the same two steps.

### 4.3 Follow-up after the merge: the form-data serialiser half landed

On the coordinator's instruction the `accept-charset` work did not wait for the encoder:

- `Lite/Interaction/FormEncoding.cs` (new) carries the selection algorithm (§4.10.22.5) and the
  URL-encoded serialiser (§4.10.22.6) — `<c>*</c>` literal, `~` → `%7E`, space → `+`, bytes in the
  *form's* encoding — plus the multipart escaping and CRLF normalisation of §4.10.22.7.
- The seam is `FormEncoding.LabelResolver`: one function from an Encoding Standard label to an
  `IFormEncoding`. Lane C's encoder replaces that function and the 584 entries need no second
  rewrite; a replacement is additive, so it cannot make `utf-8` unsupported.
- Verified with a stand-in windows-1252 encoder through the real form path: `café` is `caf%E9` under
  `accept-charset="windows-1252"` and `caf%C3%A9` without it. 13 new tests, adjacent form suites
  green (19/5/4/1).
- Still open, and not this lane's alone: legacy-encoded **multipart** bytes need a byte body on
  `NavigationRequest` consumed by `Parser.cs:900` (which UTF-8-encodes the body today).

**The selection rule in that commit was wrong and is corrected here** (`88c7d20b`). §4.10.22.5 is
read against the REC text, not inferred: it splits `accept-charset` on **spaces only**, drops
non-ASCII-compatible encodings unless the (never-set) allow flag is on, falls back to UTF-8 when
nothing survives, and otherwise picks by **best fit over this submission's own names and values** —
not "first token this build can encode". The clause is silent about nothing, so the refusal of
`utf-16` lives in `FormEncoding.PickEncoding` (this lane's code), with Lane C's resolver returning
null as defence in depth. Also added from §4.10.22.6/§4.10.22.7: a file control submits the file's
**name**, and a hidden `_charset_` control submits the selected encoding's name. Tests 17/17 in
`Lite.Tests/FormEncodingTests.cs`; the full rationale is `rulings-batch-8.md` §5b. No delta claimed
on the 584 `accept-charset` entries — the seam still resolves UTF-8 only until Lane C lands.

### 4.4 Handoff to Lane A: `new File(...)` (`JsFile`)

Routed out of this lane as the coordinator asked. The file is
`Lite/Scripting/Dom/JsFileList.cs` (`JsFile`, line 7: a thin wrapper over `SelectedFile` with
`name`/`size`/`type`/`lastModified`/`text()` and **no constructor surface**, so
`new File([...], name, {type})` throws `TypeError: Illegal constructor: File`).

Live applicable cases that need it (from this cluster's applicable set):

- `FileAPI/file/File-constructor-endings.any.js` and `FileAPI/file/File-constructor-endings.html`
  — the `
`/`
`/`
` name-ending rules of File API §5.3;
- `FileAPI/unicode.any.js` — 2 of its 4 subtests (the File halves of the NFC and unpaired-surrogate
  cases; the Blob halves are green since this batch's `JsBlob` fix);
- the 12 `FileAPI/file/send-file-form*.html|any.js` cases are *form* submission of a File control
  and belong here (§4.10.22.6/§4.10.22.7 with the encoding seam of §4.3), not to `JsFile` — they
  need a `File` *instance* only as a fixture, so Lane A's constructor unblocks them too.

The File constructor is `new File(fileBits, fileName, options)` with the same USVString conversion
`Lite/Scripting/Dom/JsBlob.ToUsvString` already implements and this batch pinned with tests, so the
implementation is mostly delegating to `JsBlob` plus a `name`/`lastModified` pair.

### 4.5 `new FormData(form)` reads the entry list, not a serialised query

`Lite/Scripting/Dom/JsFormData.cs` built the entry list by running the submission serialiser and
decoding the query it produced. That is the wrong algorithm (entry-list construction, REC
§4.10.22.4, is a different step from submission, §4.10.22.6): every value took a
percent-encode/decode round trip, an `accept-charset` form had its strings re-interpreted as UTF-8
after being written in the legacy encoding, and a hidden `_charset_` control was overwritten with
the encoding name, although that substitution belongs to submission. It now reads
`FormSubmitter.CollectEntries` directly — the same single source of the form data set the
serialiser uses.

Tests: `Lite.Tests/FormDataEntryListTests.cs`, 4 tests — CR/LF/CRLF survive verbatim in names and
values (the WPT case), `%`/`+`/`&` are untouched, a windows-1252 `accept-charset` changes nothing,
and `_charset_` keeps its declared value. Verified to bite: with the old constructor restored,
`FromForm_DoesNotSubstituteTheCharsetControl` fails (`"declared"` → `"UTF-8"`). The other two
contract tests happen to hold under the old path as well — `Uri.UnescapeDataString` gives these
particular bytes back — so they pin the algorithm rather than witness the regression, and the doc
says so instead of overclaiming.

**Still blocked, and not by this lane's code:** the WPT page's remaining assertions need
`[...formData]` to be iterable, i.e. `Symbol.iterator` on the `FormData` prototype. Host objects get
that from the indexed-object paths in `Lite/Scripting/QuickJsInterop.cs`, and `FormData` is not an
indexed object, so there is no way to express it from `JsFormData` — patch request 4 in §7. The
four filename assertions additionally need a `File`-valued entry (XHR2 §5.1) plus `DataTransfer`,
which is Lane A's `JsFile` and a separate surface; not claimed here.

**No-regression evidence on the final tree** (after both engine commits, provisioned harness,
start-anchored filters): the full cluster — 413 cases, 16 pass — re-ran with
`--baseline artifacts/lanes/html5/B-pass.txt` at `16/16 held, 0 regressed, 0 missing`; and the 16
banked paths were re-run on their own with exact `^path` terms on the final tree, `16/16 reviewed
tests passed, 0 regressed, 0 missing`. None of the banked paths constructs a `FormData`, but the
exact-path run exists so that claim is measured rather than argued.

## 5. Parked, with reasons

`docs/html5-phase/rulings-batch-8.md §5` — the FileReader surface, `new File`, MSE, the uievents
blockers, and the non-fail triage of this lane's 496 cases with the K4 tool that depends on it.

## 6. Exact commands

`docs/html5-phase/rulings-batch-8.md §6`.

## 7. Patch requests for shared files

1. **`scripts/propose-html5-applicability.py`** — add a reclassification mode
   (`--reclassify <file> --batch <id> --clause "…"`) that rewrites existing entries under the same
   sanity gates and the same structural validation as `--apply`. Today the only script that can
   *rewrite* a classification is a bespoke one-shot per batch
   (`review-phase1b-post-target-cleanup.py`, `review-hb8-dependency-floor.py`), which is how a
   manifest accumulates N near-identical scripts.
2. **`Lite.Conformance/Wpt/WptRunner.RunHtml`** — `--filter` splits on `|` and matches
   *substrings*, while the lane program's filter grammar is anchored
   (`^fetch/|^cors/|…`). A lane that passes its cluster's grammar therefore also selects every path
   that merely *contains* the root: `cors/` selects
   `html/semantics/embedded-content/media-elements/track/track-element/cors/003.html`, and `url/`
   selects `html/infrastructure/urls/base-url/…`. With the `html` suite directory absent on this
   worktree that produced **55 phantom `crash` outcomes** (404 page loads) among 533, which reads
   as a crash-ridden cluster when the cluster has no crashes at all. Either support a leading `^`
   anchor, or document that a lane must post-filter by anchored prefix; this batch did the latter
   and reports anchored counts only (§1).
3. **`docs/html5-three-lane-plan.md` / `docs/html5-phase/README.md`** — missing from every branch
   (§0). The custody table and the Wave 0 triage numbers this batch was briefed with are not in the
   repository in any reviewable form.
4. **`Lite/Scripting/QuickJsInterop.cs` (shared scripting runtime)** — an iterable host object that
   is *not* an indexed collection. `Symbol.iterator` exists today only on the indexed paths
   (`_makeProxy`/`_makeLegacyProxy`, i.e. objects with `length` + an `item(i)` indexer), so an
   interface whose instances are iterable but not indexed cannot express it from its own class.
   `FormData` is the first that needs it: XHR2 §5.1 makes `FormData` iterable, and
   `html/semantics/forms/form-submission-0/newline-normalization.html` asserts `[...formData][0][0]`.
   Requested shape: a member convention the interop recognises (e.g. a `[SymbolIterator]`-named
   method or a small `IJsIterable` with `IEnumerable<object?>` entries) projected onto
   `Symbol.iterator` of the class prototype, so `JsFormData` stays in this lane and nothing else has
   to be special-cased. Adding an indexer to `FormData` instead would be a spec violation
   (`formData[0]` must be `undefined`) and is not proposed.
5. **`Lite.Conformance/Harness/ConformanceServer.cs`** — WPT template substitution. The server
   replaces nothing, so `{{host}}`, `{{ports[http][0]}}`, `{{token}}` and `{{GET[…]}}` reach the
   engine raw. In a `.sub.js` or `?pipe=sub` script the tokens sit in *syntax* positions and the
   script dies at parse time (`SyntaxError: invalid property name`) — that is 24 of this lane's 37
   `empty` cases in `cors/*` and `uievents/textInput/*`; in a `.sub.html` they survive as garbage
   URLs (2 more, `Invalid URI`/`Invalid URL`). One middleware pass keyed on `.sub.` in the path or
   `pipe=sub` in the query fixes all 26.
6. **`Lite.Conformance/Harness/ConformanceServer.cs`** — python-handler emulation for
   `cors/resources/{cors-makeheader,cors-cookie,preflight,status,304}.py` (16 cors paths) and
   `fetch/http-cache/resources/securedimage.py` (basic auth, 1 reftest). Today only
   `dom/nodes/encoding.py` is emulated inline. `cors/` additionally needs `www1.`/`www2.`
   host-only-different origins, which a loopback-only server cannot serve without a host-mapping
   decision — that part should be decided, not guessed.
7. **`Lite/TestDriverBridge.cs`** (not in this lane's custody list) — a `wheel {x, y, delta}` op.
   `BrowserWindow.OnWheel(x, y, delta)` already exists and already dispatches a cancelable `wheel`
   and scrolls, so the op is three lines; with the matching `source.type === "wheel"` branch in
   `overrides/resources/testdriver-vendor.js` it unblocks `wheel-basic.html` and `wheel-scrolling.html`
   (2 measured here, more across `uievents/**`). Also worth one decision: a click/dblclick protocol
   on the `IsMachineCheckedManual` route, since `uievents/interface/{click,dblclick}-event-manual.htm`
   state their action as "click in this box" and `test_driver.click` performs exactly that.
8. **`Lite/Scripting/Dom/JsEvent.cs`** (not in this lane's custody list) — `relatedTarget` on
   `MouseEvent`. The boundary events this batch added set every other field; a page asserting
   `mouseover.relatedTarget` still cannot pass.
9. **`Lite/Drawer.Text.cs:54`** (Lane C — `Lite/Drawer*.cs`) — the block hit region of P/H1–H6/LABEL
   is registered from `box.MarginBox`; it should be `box.BorderBox`, like every other registration in
   that file (`Drawer.cs:408`, `Drawer.Text.cs:111`, `Drawer.cs:1163`, `…:1852`). This lane made the
   *consumer* refuse a margin-only claim (`BrowserWindow.RegionClaimsPoint`), which fixes what the
   pointer does; the registration is still wrong for any future consumer, and the one path that
   deliberately skips the guard (`HandleFramePointer`, which routes a point into a child page) can
   still be reached through a frame element's margin. One-line change, no behaviour change once the
   consumer refusal is in place — which is why it is a patch request and not a blocker.

## 8. Batch handoff

- **Branch:** `vibe/dependency-floor-hb8-review`, five commits, not merged. Handed back for the
  HB8 merge window.
- **Merge order:** land `vibe/html5-hb1-encoding` first if it is accepted. Both branches touch
  `Lite/Scripting/Dom/` heavily; HB1 rewrites `JsUrl`, `JsUrlSearchParams`, `JsLocation`,
  `JsNavigator`, `JsXmlHttpRequest` and `JsWindowProxy`, and this branch deliberately does not.
  `Lite/Scripting/Dom/JsBlob.cs`, `Lite.Tests/BlobUsvStringTests.cs`, the review script, the
  manifest and `docs/html5-phase/` are disjoint from HB1's file set, so a conflict there would be
  a real surprise.
- **Integration record:** the batch plan asks a closing batch to write one into
  `docs/html5-batch-plan.md`, which exists only on `vibe/html5-hb1-encoding`. This branch does not
  create a second copy of that file; the record is owed by whoever lands the batch plan on `main`.
- **Not done by this batch, and deliberately:** the triage of the lane's 496 non-fail cases and the
  K4 manual-evidence capture tool (§5 of the rulings file says why), the FileReader/File packages
  and MSE scope ruling, and any engine work in the six files HB1 rewrites.

## Integrator verification and merge (17 December)

- Manifest recounted from the lane commit: **12,575 entries, included 5,500 → 5,455, post-target
  5,629 → 5,674**, 0 entries without a reason, 0 duplicate paths, `inventoryComplete` true. The
  45-entry reduction matches the batch's own count.
- The batch's `--filter` complaint is explained and closed: this branch is based on `9147e6a5`,
  before the anchored grammar (`29488ecc`), so `^prefix` matched nothing and plain terms such as
  `cors/` and `url/` selected `html/…/track-element/cors/*` and `html/infrastructure/urls/*`.
  Re-run any cluster count taken that way with `--filter "@Lite.Conformance/artifacts/lanes/html5/B.terms"`,
  which is start-anchored and generated from the manifest.
- Merged as a partial integration: the 45 reclassifications and the `JsBlob` USVString fix land;
  **no `html5.*` family flips**, and the 1,281-entry encoding block stays red until the encoder
  halves land (patch request P1).

Two custody facts recorded from this batch, both routed:

1. `href`/`search` are undefined on `<a>`/`<area>` — there is no URLUtils mixin on elements at all
   (`grep -rn URLUtils Lite/` is empty). `JsUrl` parses correctly; the missing members belong to
   `Lite/Scripting/Dom/JsElement.cs`, which is **Lane A's** custody. The whole `url/` element
   cluster (34 failing cases here, plus the 235 query-encoding entries) waits on it.
2. `FormSubmitter.Encode` is `Uri.EscapeDataString` — UTF-8 always, `*`→`%2A`, `~` raw, no
   `accept-charset` — against §4.10.22.6 step 4. The serializer half is ready in this lane; the
   encoding-selection half needs the WHATWG encoder in `Lite/Encoding/**` (Lane C).

---

## S4 agent section — Window & navigation (eight-agent program, from 2026-12-21)

S4 (this session tree: `vibe/you-are-s4-window-navigation-history`) holds the window /
navigation / history custody inside lane B: `Lite/BrowserWindow.cs`, `Lite/TestDriverBridge.cs`,
`Lite/Models/{DocumentState,Page,HitRegion}.cs`, and `Lite/Scripting/Dom/{JsWindow,JsWindowProxy,
JsHistory,SessionHistory,JsLocation}.cs`, plus new files in the same surface
(`AuxiliaryBrowsingContexts.cs`, added in batch 12 with the same custody reasoning as lane B's
`HostResolution.cs`/`FormEncoding.cs` precedent).

### Batch 12 (S4 batch 1): K3 `window.open` core — LANDED

Rulings: `docs/html5-phase/rulings-batch-12.md`. What landed:

- `JsWindow.open` is the real algorithm now (was an always-null stub): URL validation with
  SyntaxError DOMException, whatwg features tokenization (noopener/noreferrer with the full
  boolean-value rules — pinned against every vector of the WPT tokenization tests), target
  keyword resolution (`_self`/`_parent`/`_top`/`_blank`, case-insensitive) and named lookup
  scoped to the unit of related browsing contexts, auxiliary context creation through the
  child-page pipeline (about:blank inheriting the opener's origin), opener wiring, named
  reuse with proxy identity, and navigation of the chosen context (auxiliary re-parse,
  iframe re-parse through the parent + frame node, top-level through the host pipeline).
- Parse-time context globals: name/opener are armed through `JsEngine.OnCreated`
  (`AuxiliaryBrowsingContexts.BeginInit/EndInit`) so a new context's parse-time scripts see
  them — the same timing the engine uses for iframe parent wiring; a script-set
  `window.name` crosses iframe re-parses via a transient frame-element name-attribute swap.
- `AuxiliaryBrowsingContexts.cs` (new): the group-scoped registry — a
  `ConditionalWeakTable` keyed by member engines so unrelated pages in one worker never see
  each other's named contexts; noopener-severed and closed contexts are excluded from
  named lookup.
- `JsWindowProxy`: `opener` (same-realm answers the opener's live globalThis so
  `w.opener === window` holds; cross-realm answers the shared CLR proxy; falls back to the
  target's opener global for contexts navigated by window.open), `name` setter,
  `closed`/`close()` with the script-closable rule (auxiliary contexts close; everything
  else is a no-op), indexed child access (`w[0]`).
- `JsWindow` ctor: `window.opener` defaults to null on every context, `window.close` exists
  everywhere (no-op when not script-closable), `window.closed` is a live getter.
- Tests: `Lite.Tests/WindowOpenTests.cs` + `WindowOpenParseTimeTests` (21 tests, incl. the
  full 50-vector feature tokenization table and a blob:-URL end-to-end parse-time test);
  `SandboxTests.Sandbox_WindowOpenIsNullWithoutAllowPopups` re-pinned to exercise the real
  sandbox flag path (it previously pinned the always-null stub on an unsandboxed page).
- Measured: 7 WPT files flipped fail→pass (`window-open-invalid-url`,
  `open-close/closed-after-close`, both `open-features-tokenization-noopener/noreferrer`,
  `choose-_blank-001`, `choose-default-001`, `choose-_self-001`); canary 155/155 with zero
  losses pre- and post-fix; all baseline gates held (every verification run exit 0).

Recorded limits (deliberate, in the rulings doc): the auxiliary window's load fires inside
`open()` for simple pages where a browser fires it as a task, so `win.onload = …` assigned
after `open()` returns cannot fire yet; proxies captured before a navigation go stale (the
frame-document-identity residual); javascript: URL execution and popup geometry have no
headless surface; auxiliary engines are not disposed at case end until P-S4-1 lands.

### Patch requests filed with batch 12 (S3 custody)

- **P-S4-1** `docs/html5-phase/patches/s4-batch12-p1-auxiliary-pumping.diff` —
  `JsEngine.NestedEngines()` should also yield the group's auxiliary engines
  (`AuxiliaryBrowsingContexts.OpenEnginesOfTopLevel`) so `DrainTree` reaches a popup's task
  queue. Without it, popup timers/queued events never run and `win.onload`-style tests
  cannot pass.
- **P-S4-2** `docs/html5-phase/patches/s4-batch12-p2-proxy-set-trap.diff` — the
  dynamic-members JS Proxy needs a `set` trap routing to an optional
  `IJsDynamicMembers.TrySetMember`; today `win.onload = fn` becomes a wrapper expando the
  target window never sees (measured by probe).
- **P-S4-3** `docs/html5-phase/patches/s4-batch12-p3-global-indexed-and-default-navigation.md` —
  design decision needed: `window[0]` indexed access on the global itself, and a default
  OnNavigate handler in the HeadlessPage.Load path (cross-document navigations from page
  scripts are silently dropped there today).

### S4 queue (next items)

1. K3 joint session history for frames (frames sharing the context's session history list).
2. Frame document identity across open/close (proxy stability across navigations;
   `document.write-02` remaining subtest).
3. `html/browsers/history` (115), `the-window-object` residuals, `sandboxing` (17),
   `offline` (17 — no applicationCache exists), `html/interaction/focus` hit-test half (44).
4. Known issues carried from lane B: same-document link activation dispatches no `click`
   (the `Href` branch navigates and breaks before click dispatch); `TestDriverBridge` needs
   the `wheel {x, y, delta}` op (patch request 7 from lane B — `BrowserWindow.OnWheel`
   already exists).

### S4 batch 13 (2026-12-22) — §4.1 step-3 verification of S3 batch 4 (`7006d251`)

Verification tree `s4-verify-s3-batch4` (S4 HEAD + cherry-pick of S3's batch 4) measured:
P-S4-1 aux pumping works (new WPT passes: 4× `open-features-negative-*`,
`open_initial_size`, `choose-_self-001`); P-S4-2 set trap works end-to-end once the S4
half lands. Full record: `docs/html5-phase/rulings-batch-13.md`. Three outcomes:

1. **P-S4-2 S4 half implemented** — `JsWindowProxy.TrySetMember` (event-handler sets
   through a same-origin WindowProxy marshal into the target realm's own `on{type}`
   global; non-handler/cross-origin/third-realm sets keep the expando fallback). Dormant
   on S4 HEAD until the interop half integrates.
2. **Regression found + fixed (S4 custody)** — P-S4-1 makes `NestedEngines()` yield aux
   engines, which let `FindByName`'s subtree walks reach opener-severed (noopener)
   contexts without the familiarity skip; fixed with an `IsFamiliar` gate on every
   candidate path (no-op on S4 HEAD). **S3's verbatim copy of
   `AuxiliaryBrowsingContexts.cs` must be re-synced before integration.**
3. **win.onload timing NOT fixed by P-S4-1+P-S4-2** — the auxiliary load dispatches
   synchronously inside `Parser.ParseChildPage`, before the opener can set `win.onload`;
   `creating_browsing_context_test_01` subtest 1 still times out. Deferral proposal
   (queue the URL navigation as an aux-engine macrotask, S4 custody only) recorded in
   rulings-batch-13 §R3, awaiting integrator sequencing + co-sign.

Verification: units 23/23 WindowOpen + 8/8 S3 interop + 8/8 Sandbox (combined tree);
canary 155/155 outcome-identical to batch-12 post-fix; open-close 8/33 and windows 3/58
with **0 baseline losses**; no pass→fail transitions vs batch-12 post-fix.

### S4 batch 14 (2026-12-22) — PR-S2-2a window.captureEvents/releaseEvents

No-op obsolete window methods (REC §11.3.1) registered in the JsWindow constructor
alongside `close` (the window surface is globalThis, so registration is explicit).
nothing.html: window.captureEvents + window.releaseEvents subtests flip to pass;
the 3 document.* subtests wait on S2's document-level half (S2 branch, integration
window). Record: `docs/html5-phase/rulings-batch-14.md`.

### S4 batch 15 (2026-12-22, post-Window-1 main 7a4d2583) — win.onload macrotask deferral

S3 co-signed (4 conditions) + integrator approved the rulings-batch-13 §R3 proposal.
Implemented in S4 custody only: LoadDispatchMode (Inline/Defer/Suppress) armed through
the pending-init seam and honored in JsWindow.DispatchEvent; open('') defers its load to
an engine macrotask, open(url) suppresses the initial about:blank load and queues the
navigation as an aux-engine macrotask; handler names stashed on the aux record are
re-applied to the new engine at OnCreated; the record is re-pointed at creation time;
WindowProxies follow the record (aux frame-document-identity residual retired).
**Result: creating_browsing_context_test_01 flips fail(2/4, 60s timeout) → pass(4/4);
zero losses on open-close (9/33), windows (3/58), window-open (1/10), canary 155/155.**
Units 25/25 WindowOpen + all neighbor groups green. Also in this batch range: P1 fix
0c87a3f4 (dialog test counter collided with the batch-12 window.closed getter; Dom 101/101).
Full record: `docs/html5-phase/rulings-batch-15.md`.

### S4 batch 16 (2026-12-22) — P1 architectural fix: window.closed on Window.prototype

S3's bisect (rulings-batch-s3-6.md §5) corrected the P1 diagnosis: the dialog failure
was an engine deviation, not only a test bug — batch 12 registered `closed` as an own
getter-only globalThis accessor, which a top-level `var closed` cannot shadow (browsers
place it on Window.prototype, where var declarations shadow it). Fixed via a JsWindow
static-ctor OnCreated subscription defining `closed` on Window.prototype (every engine
fires OnCreated once; getter closes over its own engine). Audited all other S4
batch-12/14 globals (opener/name/close/captureEvents/releaseEvents are writable own
data properties — no silent-no-op class) and flagged the pre-existing same-class
getter-only own globals in S3 custody (frames, innerWidth/innerHeight, scrollX/Y,
pageX/YOffset — JsEngine.cs:382,1112-1117) for S3 to fix. Pin:
Window_ClosedLivesOnPrototypeAndVarDeclarationShadows. Units 26/26 WindowOpen, Dom
101/101; WPT open-close 9/33 identical pass set, canary 155/155 — zero losses.
Record: `docs/html5-phase/rulings-batch-16.md`.

### S4 batch 17 (2026-12-22, post-Window-2 main f4c48af1) — S5 focus PR review + keyboard input

Reviewed PR-S5-8/9/10 (response: `patches/s4-b17-s5-pr-s5-8-9-10-response.md`). Findings:
PR-S5-8 (tabIndex default) confirmed but JsElement.cs is S2 custody — routed with the
exact line; PR-S5-9 activeElement half already landed (JsDocument.cs:197), hasFocus half
accepted as `DocumentState.WindowFocused` (default true, headless single-window ruling;
S2 binds the IDL); PR-S5-10 mostly stale — send_keys/action_sequence/bridge ops/Tab
traversal already existed. Implemented the four genuine remainders, all S4 custody:
(1) WebDriver PUA key codes (U+E000–U+E05F, the numbering WPT uses: E004=Tab, E008=Shift)
mapped in ResolveVirtualKey + Map arms; (2) held-modifier tracking in SendKey so Shift+Tab
moves focus backward and modifier flags are correct; (3) `keypress` dispatched per UI
Events §9.3.1 (keydown → keypress → text input, charCode/keyCode/which set, cancelable);
(4) OnChar refuses the PUA key-code block as text. **Result: focus cluster 12/55 → 15/55
(+3: focus-tabindex-negative/positive/zero, all Tab-via-send_keys tests; 0 regressions,
baseline 11/11 held); open-close 9/33, windows 3/58, canary 155/155 — zero flips.**
Units: TestDriverTests 8/8 (5 new pins), WindowOpen 26/26, Dom 37/37. Also confirmed
post-Window-2 zero-loss (open-close/windows outcome-identical to batch-15/16 after-states).
Residuals filed outward: document-level `on*` IDL handlers missing on JsDocument → S2
(`patches/s4-b17-s2-document-on-handlers.md`, blocks focus-01.html); `<object>` not
sequentially focusable → queued in S4. Record: `docs/html5-phase/rulings-batch-17.md`.

### S4 batch 18 (2026-12-22) — dynamic document base URL from <base> (PR s2-b4-s4)

S2's patch request (ruled `target`, High priority — blocks ~698 url/a-element subtests
in S6-P5): `DocumentState.BaseUrl` was fixed at construction, never updated by `<base>`
elements. Implemented in DocumentState.cs only: `BaseUrl` is now computed on read —
first `base[href]` in tree order resolved against `Address` (the fallback base URL;
carries the embedder's base for srcdoc), falling back to the construction-time value
when absent or unparseable. Resolving against `Address` (not the construction value)
matches the parser's own parse-time resolution (Parser.cs:993-997) and avoids
double-resolving relative parse-time hrefs; base-less documents are byte-identical to
today. No mutation hooks needed, so no edits outside S4 custody —
`JsEngine.DocumentBaseUrl` → `JsElement.HyperlinkBaseUrl` already propagate it.
**Verification: units 9/9 TestDriverTests (new pin DocumentBaseUrl_FollowsDynamicBaseHref),
26/26 WindowOpen, 37/37 Dom; `^url/` 4/38 → 4/38, canary 155/155, open-close 9/33,
windows 3/58 — all zero flips.** The zero url flips are attributed precisely: the
a-element tests set the base via `<base>.href = …`, and main's JsElement href setter is
gated on IsHyperlink (A/AREA) — a silent no-op for `<base>`; that half is already fixed
on S2's branch `vibe/s2-batch4-s6p5`. Both halves compose; S2 re-measures `^url/` after
their merge. Response: `patches/s4-b18-s2-base-url-response.md` (also notes
`document.baseURI` still needs S2's IDL binding). Record:
`docs/html5-phase/rulings-batch-18.md`.

### S4 post-Window-3 (main 2bbe6d0f) — baseline re-run + batch 19/20 rulings

Re-based (fast-forward; branch merged clean as ab766746). **Baselines on merged main:
canary 154/154** (list dropped one S5-reclassified post-target dnd test; zero flips on
the rest), **open-close 9/33 and windows 3/58 zero flips** (one fail→timeout observation
on noreferrer-window-name, already failing pre-window, flagged for S3), **focus 15→18/55
(+3, 0 regressions: focus-01/02 via S2 actioning the batch-17 document-on* patch
request, composing with S4's keypress dispatch; focus-tabindex-default-value via S2
actioning PR-S5-8)**, **url 4→8/38 (+4 whole tests, 0 regressions; include=file subtest
failures 88→57, exclude 410→319) — the S4 BaseUrl half + S2 href-setter half compose on
main, confirming the Window 3 headline from the S4 side.** Units 9/9 TestDriverTests.

**Batch 19 (joint session history for frames) — evidence ruling, no engine code**
(rulings-batch-19.md): the-history-interface pushState/replaceState family largely
passes today; joint-session-history-iframe-state and remove-iframe PASS on isolated
lists; only-fully-active fails by timeout. Rulings: (R1) joint history requires
per-context document states inside each entry — a naive shared flat list would regress
the currently-passing iframe-state test (parent history.state would read the child's
pushed entry); (R2) only-fully-active's timeout is dominated by missing frame link
navigation — child engines have no OnNavigate subscriber (JsElement activation calls the
child engine's RequestNavigation, a no-op macrotask); (R3) child-engine
creation/adoption/wiring lives in Parser.cs (S1) and JsEngine.cs (S3), so the feature
cannot be completed within S4 custody alone. **Patch requests filed**: PR-S4-19a →
S1/S3 (subscribe child-frame OnNavigate to a frame-navigation handler; S4 offers the
generalized JsWindow.NavigateFrame), PR-S4-19b → S1/S3 (child parses adopt the joint
SessionHistory with a context key; S4 offers the additive per-context Entry model).
Sequencing: 19a → 19b + S4 model → traversal-across-contexts, each with the zero-loss
gate.

**Batch 20 (PR-S5-14 synthetic drag) — scope ruling, no engine code**
(rulings-batch-20.md + patches/s4-b20-s5-pr-s5-14-response.md): concur with S5's target
ruling (2014 REC DataTransfer/DragEvent have no script constructor; testdriver synthetic
input is the only era-valid path). Evidence: drag machinery is near-zero on main (only
JsEngine.cs:783 / JsDocument.cs:651 name-map entries). S4 accepts the BrowserWindow drag
state machine + TestDriverBridge ops; the feature needs four custodies agreed first —
S3 (DragEvent dataTransfer member, JsEvent.cs), new-file custody ruling for the
DataTransfer/DragEvent facades (S4 proposes owning them with S3 review), harness owner
(shim drag action), S2 (PR-S5-13 draggable IDL). Sequencing proposal in R4; S4 will not
implement post-target constructors or dispatch drag events without a UA-created
DataTransfer.
