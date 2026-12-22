# Rulings — batch S3-9 (S6-P6: fetch shim consumes the enriched FetchResult)

Date: 2026-12-22 (program clock). Agent: **S3 Script engine & events**.
Branch: `vibe/you-are-s3-script-engine-events` @ `b6f36861` (main `f4c48af1` + batch 8).
Scope: S6-P6 — the JS fetch shim (`JsEngine.cs`, S3 custody) must consume the
FetchResult fields S6's batch 5 enriched (`responseType`, `responseUrl`, `redirected`,
`headers[]`) and surface the Body-mixin/Response surface (~80+ fetch/api subtests).
S6's batch 5 (`30cbe01c` + `24b0045b` on `vibe/you-are-s6-network-fetch-url`) is
**not yet merged** — Window 3 will bring it.

## 1. Rulings (written before the fix)

### R1 — S6-P6 consumption — ruling: **target** (Fetch §5.2/§5.4/§6.1, 2014 snapshot), defensive both-eras implementation

S6's patch request (`docs/html5-phase/patches/S6-P6-fetch-shim-response-type-headers.md`
on their branch) lists seven shim changes with acceptance criteria. **Ruling: implement
all seven defensively** — every enriched field is read when present and degrades when
absent, so the shim is correct both on current main (pre-merge: fields absent) and
after Window 3 (post-merge: fields populated), with no second edit needed at the
merge. This matches the coordinator's go-ahead ("works both pre- and post-merge").

### R2 — design decisions within the ask

1. **Headers**: always build a real `Headers` (`new Headers(r.headers || [])`) instead
   of the batch-6 plain `{get, has}` shape; if construction throws, fall back to the
   old plain shape. The native `contentType` (blob:/data: URLs) is appended when the
   headers array does not already carry it — this preserves the batch-6 pin
   (`Fetch_BlobUrlExposesContentTypeThroughShimHeaders`) in BOTH eras (pre-merge the
   array is absent and contentType is the only source; post-merge the native array
   may or may not include it depending on the URL path).
2. **response.url**: `String(r.responseUrl || urlStr).split('#')[0]` — post-merge the
   native final URL wins; pre-merge the batch-8-extracted request URL is used. Either
   way the fragment is stripped (Fetch §5.4; S6's response-url.sub.any.js expects this).
   Side fix: Request inputs previously produced `url: "[object Request]"` (the shim
   read `String(url)` of the original argument); they now read the extracted URL.
3. **bodyUsed**: tracked property, flips on first body read, second read rejects with
   TypeError (Fetch §5.2 disturbance). A static `false` would fail both
   bodyUsed-after-read and second-read-rejection tests; tracking strictly dominates.
   `clone()` throws TypeError on a disturbed body and otherwise returns an independent
   copy (factory refactor: the response literal moves into `makeResponse()`).
4. **arrayBuffer()** via `new TextEncoder().encode(r.body).buffer` (TextEncoder global
   verified present on main); **blob()** via `new Blob([r.body], {type})` (Blob global
   verified; url-with-fetch already constructs Blobs from JS).
5. **json()** parse failures now reject the promise instead of throwing synchronously
   out of `json()` (readBody wraps the producer in try/catch) — spec-correct
   promise behavior, previously a sync throw.
6. **type/redirected defaults**: `r.responseType || 'basic'`, `!!r.redirected` —
   pre-merge every response reports basic/not-redirected (the native layer cannot
   know better yet); post-merge the native values flow through.

### R3 — verification strategy

- **Both-ways for the consumption logic without waiting for Window 3**: a pin
  overrides `globalThis.__nativeFetch` (via `Object.defineProperty`) with a mock that
  invokes the callback with an enriched result object (responseType/responseUrl/
  redirected/headers present) — simulating post-merge native behavior on current
  main. Pre-batch-9 the same pin fails (old shim ignores those fields).
- **Defensive-degradation pin**: real native path on current main (fields absent) —
  asserts the defaults (type "basic", redirected false, fragment-stripped url, real
  Headers with the blob contentType, bodyUsed flip, second-read rejection).
- **No-regression gates**: url-with-fetch must stay 16/16, canary 155/155, dom/events
  cluster per-path identical, all existing pins green, ES2020 green.
- **Post-merge confirmation**: at Window 3, re-run the fetch/api slice S6 named
  (mode-same-origin, scheme-data, scheme-blob, response-url, header-value-combining,
  cors-basic) — expected to light up without shim changes.

### R4 — out of scope

- S6's `JsFetch.cs`/`JsResponse`/`JsRequest` C# side (their custody; their batch 5
  already updated FetchSurfaceTests for the promise return — that merge may touch
  test files, watch for conflicts at Window 3).
- The ~120+ Python-handler 404s (integrator, S6-P2) and HTTPS/H2 harness gaps.
- P-S4-3 design position statement — drafted separately for the joint §4.6 review
  (coordinator scheduled it alongside prototype-projection).

## 2. Implementation (JsEngine.cs fetch shim — S3 custody, one function rewritten)

The `settle()` resolve block became a `makeResponse()` factory (needed for `clone()`):
real `Headers` built from `r.headers || []` with plain-shape fallback and contentType
append (R2.1); `url` from `r.responseUrl || urlStr`, fragment-stripped (R2.2);
`type`/`redirected` defaults (R2.6); `bodyUsed` tracking with second-read TypeError
rejection and clone-throws-on-disturbed (R2.3); `arrayBuffer()` via TextEncoder and
`blob()` via `new Blob([body], {type})` (R2.4); `json()` parse failures now reject
instead of sync-throwing (R2.5). The stale batch-6 S6-P4 comment block above the
blobRef routing was updated to reflect the completed routing.

## 3. Pins — `Html5BatchS3Batch9Tests` (5 tests, both-ways measured)

- `Fetch_ShimConsumesEnrichedFields` / `Fetch_ShimBodyUsedTrackingAndClone` /
  `Fetch_ShimArrayBufferAndBlob` — mock `__nativeFetch` (defineProperty override)
  carrying post-merge fields. **Pre-fix: all three failed** (old shim read
  `|undefined|http://example.test/start||text/plain|false|undefined` — no type,
  unstripped url, plain headers, no bodyUsed; the clone/arrayBuffer pins never
  settled). Post-fix pass.
- `Fetch_ShimDegradesDefensivelyPreMerge` — real native path, fields absent.
  **Pre-fix failed** (`|undefined|false|false|text/plain|hello|undefined` — no type,
  url not fragment-stripped, headers not a real Headers, no bodyUsed). Post-fix pass.
- `Fetch_ShimErrorPathUnchanged` — preservation, passes in both eras (measured).

Post-fix **5/5**; pre-fix **1/5** (only the error-path preservation pin passed).

## 4. Verification

- **Units**: batch-5 8/8, batch-6 10/10, batch-7 5/5, batch-8 6/6, batch-9 5/5,
  iterable 10/10, DomTests 37/37, WindowOpen 22/22, Iframe 22/22, FetchSurface 11/11,
  BlobUrlFetch 7/7, NetworkFailure 3/3, EventLoop 11/11, Sandbox 8/8. Full build
  0 errors.
- **url-with-fetch** (`artifacts/s3-urlwithfetch-b9.json`, completed:True): **16/16
  preserved** — the batch-8 completion holds.
- **fetch/api slice** (S6's named files, `artifacts/s3-fetchapi-b9.json`,
  completed:True): **no regressions; two improvements** — mode-same-origin 6→4
  failures, response-url 3→1 (the fragment strip fixed two subtests; the remaining one
  is trailing-slash URL serialization, S6's JsUrl territory — noted for S6).
  scheme-about 7/7 and scheme-others 16/16 pass. All remaining reds are native-side
  fields absent pre-merge (headers[], data: contentType, CORS/opaque filtering) or
  harness gaps (SSL, redirect.py 404s) — expected to light up at Window 3 without
  shim changes.
- **Canary** (`artifacts/s3-canary-b9.json`, completed:True): **155/155, baseline
  58/58 held** — 0 regressed, 0 missing.
- **dom/events cluster**: re-run was in flight when Integration Window 3 was
  scheduled; stopped by specific process ID per the window protocol. **Gate deferred:
  re-run on the post-Window-3 merged tree** (the change is fetch-shim-only; dom/events
  does not exercise fetch). The mid-flight report read showed completed:False with
  concurrent Window-3 activity in the shared vendor space — not used as evidence.
- **ES2020**: not re-run for this batch before the window; **re-run on the
  post-Window-3 merged tree** (quiet committed tree, matching DLLs).

---

## 5. Post-Window-3 verification addendum (main `2bbe6d0f`, all gates now run)

- **Re-base**: ff to `2bbe6d0f` (branch fully contained), full build 0 errors.
  All pins green on merged main: batch-5 8/8, batch-6 10/10, batch-7 5/5,
  batch-8 6/6, **batch-9 5/5 post-merge** (the defensive consumption works with
  S6's batch-5 native fields live), iterable 10/10, DomTests 37/37, WindowOpen
  22/22, Iframe 22/22, FetchSurface 11/11, BlobUrlFetch 7/7, NetworkFailure 3/3,
  EventLoop 11/11, Sandbox 8/8, plus merged-neighbor classes S7
  Html5S74HintBorderChildLayout 6/6 and JsUrlParsing 21/21.
- **S7 s7-4 custody exception reviewed** (commit `6e24272e`, JsEngine.cs
  `EnsureChildPageLayouts`): additive private static helper + one call line + one
  using; mirrors the paint path (PaintIframe), no ambient `JsEngine.Instance`
  reads, touches none of S3's regions (bootstrap strings, OnCreated subscription,
  fetch shim, prototype accessors, fetch registrations). **Accepted**; the
  child-window innerWidth/innerHeight sync question is correctly flagged to S2 by
  S7 rather than silently absorbed.
- **Deferred gate 1 — dom/events cluster** (`artifacts/s3-run-postw3.json`,
  completed:True): **51/138** (was 50/138 post-Window-2) — exactly **one** per-path
  diff vs the post-Window-2 baseline: `dom/events/handler-count.html?document`
  fail → pass (improvement from the Window-3 merges). **Zero regressions**,
  baseline 30/30 held.
- **Deferred gate 2 — fetch/api slice** (`artifacts/s3-fetchapi-postw3.json`,
  completed:True): broad `^fetch/api/basic/|^fetch/api/cors/` = 51 files / 606
  subtests, **98 passed**; vs the pre-merge named-files slice: **zero regressions**,
  `response-url.sub.any.js` 3/4 → **4/4** (fragment strip + native responseUrl).
  The ~80-subtest expectation was over-optimistic: the bulk of remaining reds are
  harness gaps (Python-handler 404s, SSL, www1.127.0.0.1 DNS) and **native
  population gaps in S6 custody** — routed via
  `patches/s3-pw3-s6-fetchresult-population.md` (FromDataUri discards the MIME
  type; FromBlobUrl sets no Content-Length; blob Content-Type defaulting; CORS
  filtering). The shim half is done and verified; it lights up whatever the
  native side populates.
- **Deferred gate 3 — canary** (`artifacts/s3-canary-postw3.json`,
  completed:True): **154/154, baseline 58/58 held, 0 regressed, 0 missing**. The
  155→154 population delta is S5's DnD post-target reclassification removing
  `html/editing/dnd/crashtests/DataTransfer-getData-RefCell-already-borrowed.html`
  from the reviewed set — zero outcome changes across all shared files.
- **url-with-fetch** (`artifacts/s3-urlwithfetch-postw3.json`): **16/16
  preserved** post-merge.
- **ES2020**: re-run on the committed quiet tree after this addendum — result
  recorded in the follow-up commit.
- **P-S4-3 position statement** written into `design-prototype-projection.md`
  (indexed access + live length via the batch-7 read-time-getter pattern
  recommended; window.open url-default is S4 custody; the WPT identity assertion
  depends on the wrapper-identity agenda item).

- **ES2020 (post-Window-3)**: `scripts/run-es2020.py --require-ready` on the
  committed quiet tree (`3b872d17`): host exit 0, all eight test262 shards exit 0,
  readiness exit 0 (gating), process exit 0
  (`artifacts/es2020/20261222T220817Z-1952`). **Green.**
