# Rulings — batch S3-8 (post-Integration-Window-2: S6-P4 completion + JsErrors re-measurement)

Date: 2026-12-22 (program clock). Agent: **S3 Script engine & events**.
Branch: `vibe/you-are-s3-script-engine-events`, fast-forwarded to new main `f4c48af1`
(Integration Window 2 merged all 8 branches; my branch was fully contained — ff, no
conflicts). Scope: (1) post-window baseline verification; (2) completion of S6-P4
(Request.BlobRef routing) now that S6's native half is on main; (3) re-measurement of
the JsErrors "[object Object]" projection after S2's Window-2 prototype-chain fix.

## 0. Post-window baseline (before any new edit)

- Re-base: ff to `f4c48af1`, tree clean, full build **0 errors** (3m28s).
- Pins preserved on merged main: batch-5 **8/8**, batch-6 **10/10**, batch-7 **5/5**,
  iterable **10/10**. **DomTests 37/37** — S4's `closed` prototype fix (Window 2)
  resolved the last failure, as predicted in rulings-batch-s3-6.md §5. WindowOpen 22/22,
  Iframe 22/22.
- Window-2 landings verified by grep: S5's `JsFormData : IJsIterable` (JsFormData.cs:12,21
  — the iterable seam is now connected for FormData); S2's `addTextTrack`
  (JsElement.cs:1594), text-track TypeMap rows (WebIdlInterfaces.cs:47-52), canvas
  width/height host props (JsElement.cs:4137/4144 — my batch-6 forwarder now has backing);
  S6's BlobRef capture + clone carry (JsFetch.cs:425/444/511/562-565). Post-target
  rulings respected on main: FormDataEvent/SubmitEvent globals ABSENT, ImageData
  constructor ABSENT.
- Conformance on merged main (quiet tree, all reports completed:True): canary
  **155/155, baseline 58/58 held** (`s3-canary-postw2.json`); dom/events cluster
  **50/138, per-path IDENTICAL to batch-7 final (138 paths, 0 diffs), baseline 30/30
  held** (`s3-run-postw2.json`); url-with-fetch **14/16 subtests** — S6's synchronous
  pre-resolved capture fixed the fetch-call-time subtest; the 2 remaining reds are
  exactly the Request-BlobRef pair.

## 1. Rulings (written before the fix)

### R1 — S6-P4 remaining gap — ruling: **target** (File API §6.6), engine-side routing missing

`url-with-fetch.any.js` subtests "Revoke blob URL after creating Request, will fetch"
and "...then clone Request, will fetch": `new Request(blobUrl)` captures the blob
(S6's `JsRequest.BlobRef`, JsFetch.cs:444), the URL is revoked, `fetch(request)` must
still succeed with the blob's contents. Measured on merged main: both fail with
`assert_equals: expected "test blob contents" but got ""` — the shim loses the blob
reference (no JS-visible hook exists: `BlobRef` is `internal`, no `__getBlobRef` /
`__blobRef` / `__nativeFetchWithBlob` anywhere outside my shim's own comments) and the
native side resolves only URL strings through the registry, which no longer holds the
revoked URL.

S6's native half is complete for capture and clone-carry; the missing link is the
JS-visible routing between the shim (S3 custody, JsEngine.cs) and the native entry.
**My half (this batch, JsEngine.cs registration lines only):**

1. Register `__getBlobRef(request)` — unwraps the host object (`JsValue.ToObject()` →
   `Engine.UnwrapHost`) and returns `JsRequest.BlobRef`; null for non-Request inputs
   and non-blob URLs. My batch-6 defensive shim already calls this hook when present
   (`if (typeof __getBlobRef === 'function') blobRef = __getBlobRef(url)`), so no shim
   rewrite is needed.
2. Extend the `__nativeFetch` binding from 3 to 4 parameters; when the 4th argument
   unwraps to a `JsBlob`, re-register it under a fresh unguessable URL
   (`BlobUrlRegistry.Create(blob)`) and fetch that. Rationale: the native entry
   (`JsFetch.Native`, S6 custody) takes a URL string; re-registering reuses the entire
   existing native path (synchronous pre-resolve, `FromBlobUrl`, contentType) with zero
   duplication. Observable behavior is identical to passing the blob reference directly
   per §6.6 — the fresh URL never reaches script (the FetchResult carries no URL; the
   shim's response shape reads the original argument), and the fetch succeeds exactly
   because the engine holds the blob reference, not because the original URL resolves.
   Missing/undefined 4th arg degrades to the exact pre-batch path (setTimeout-arity
   precedent: missing args arrive as undefined).

**Bridge, not destination**: the clean end-state is a `JsFetch.Native` overload that
accepts the `JsBlob` directly (skip the registry lookup, read `blob.text()`/`blob.type`).
That is S6 custody — patch request filed at
`docs/html5-phase/patches/s3-b8-s6-native-blob-overload.md`; the bridge is marked
temporary in the code comment and drops when the overload lands.

### R1b — Request-URL extraction gate — ruling: **engine defect in my batch-6 shim, fixed here**

Probe-measured while implementing R1: a wrapped `Request` stringifies as
**"[object Request]"** (its `Symbol.toStringTag`), not "[object Object]" — so the
batch-6 shim's extraction gate (`urlStr === '[object Object]'`) never fired and
`fetch(request)` lost the URL for every Request input (masked for blob Requests by
the R1 bridge, which overrides the URL entirely). The wrapper DOES project `url`
(lowercase; probe: `keys=url,method,headers,...`, `url=data:text/plain,hi`).
**Fix**: the gate now triggers on any `"[object ..."` stringification and recovers
the URL from the projected `url`/`Url` member. Preservation-safe: string inputs
never enter the object branch; non-Request objects without a `url` member keep the
old behavior.

### R2 — JsErrors "[object Object]" projection — ruling: **re-measured; residual fixed CLR-side, JS-side routed to S2**

Post-S2-fix (`df95f7cd`) probe measurements on merged main:

| surface | JsErrors.Native shape | JsErrors.Dom shape |
|---|---|---|
| JS `String(e)` | "TypeError: boom2" (fixed — Error.prototype.toString) | "[object DOMException]" (toStringTag without a working toString on the chain) |
| CLR `JavaScriptException.Message` | "TypeError: boom2" | "[object DOMException]" (still the projection defect) |

**Residual fix (this batch, QuickJsInterop.cs — S3 custody)**: `JavaScriptException`'s
base-call message now prefers the shape's own `name`/`message` ("Name: message",
Error.prototype.toString semantics) when the stringification is a bracket form
("[object ..."); real Error objects, Native shapes and plain string errors keep their
existing text (preservation-pinned). **JS-side `String(e)` for Dom shapes remains
"[object DOMException]"** — DOMException.prototype carries no working toString; that
is S2's custody (JsErrors.cs / the DOMException prototype S2 just landed the chain fix
in) — patch request filed at
`docs/html5-phase/patches/s3-b8-s2-domexception-tostring.md`. Also noted, out of
scope: with `JsEngine.Instance` unset, `JsErrors.Dom` falls back to the string form and
the binder marshals it as a JS "InternalError" (runtime-library marshalling, not S3
custody).

### R3 — Out of scope this batch

- P-S4-3 (window[0] indexed access on the global): design item, needs the §4.6
  co-signed design before implementation — not started here.
- JsEngine.Instance singleton sweep: audit only, findings reported separately.
- S6's `JsFetch.cs` itself: no edits (custody); the bridge lives entirely in my
  registration lines.

## 2. Implementation (S3 custody — registration lines + one shim gate + one exception message)

1. **JsEngine.cs** — `__getBlobRef` registered (`Func<JsValue, JsBlob?>`: unwraps the
   host object via `JsValue.ToObject()` → `JsRequest.BlobRef`, null otherwise);
   `__nativeFetch` binding extended 3→4 parameters with the temporary blob bridge
   (re-register under a fresh unguessable URL, fetch through the existing native path;
   missing/undefined 4th arg degrades to the exact pre-batch path); fetch-shim
   extraction gate fixed per R1b (`urlStr.charAt(0) === '['` instead of the
   '[object Object]'-only comparison).
2. **QuickJsInterop.cs** — `JavaScriptException` base-call message per R2 (bracket-form
   stringification prefers the shape's own name/message).
3. **Html5BatchS3Batch6Tests.cs** — the interim degradation pin
   (`Fetch_RequestInputDegradesToTypeErrorRejection`) superseded by
   `Fetch_RequestInputRejectsAsyncNeverSyncThrow`: its own comment predicted the
   transition ("when S6's native half lands, the same call succeeds"); the preserved
   intent (Request inputs reject asynchronously with TypeError, never a sync throw)
   is now pinned against a genuinely failing URL. Recorded here so the flip is
   attributed to the planned completion, not a regression.

## 3. Pins — `Html5BatchS3Batch8Tests` (6 tests, both-ways)

- `Fetch_RequestAfterRevokeSucceeds` / `Fetch_RequestCloneAfterRevokeSucceeds` — the
  two url-with-fetch subtests; **pre-fix both failed** (`reject:TypeError` — measured
  on the reverted tree), post-fix pass.
- `Fetch_NonBlobRequestUnchanged` — data: Request succeeds via the R1b gate fix;
  **pre-fix failed** (`reject:TypeError`), post-fix passes.
- `Fetch_RevokedUrlStringStillRejects` / `Fetch_PlainBlobUrlStringUnchanged` —
  preservation pins, pass in both eras (measured).
- `JsErrors_DomShapeMessageProjectsNameAndMessage` — CLR-side R2 fix; **pre-fix read
  "[object DOMException]"** (probe-measured), post-fix "InvalidCharacterError: boom";
  preservation assertions for Native shapes and plain strings included.

Post-fix: **6/6**. Batch-6 pins re-run after the supersession: **10/10**.

## 4. Verification

All runs on the batch tree, quiet during every run, all reports completed:True:

- **url-with-fetch** (`artifacts/s3-urlwithfetch-b8.json`): **16/16 subtests PASS**
  (was 14/16 on merged main) — S6-P4 complete; S6 to re-run/confirm on their tree.
- **Canary** (`artifacts/s3-canary-b8.json`): **155/155, baseline 58/58 held** —
  0 regressed, 0 missing.
- **dom/events cluster** (`artifacts/s3-run-b8.json`): **50/138, per-path IDENTICAL
  to the post-window baseline** (138 paths, 0 diffs), **baseline 30/30 held**.
- **Units**: batch-5 8/8, batch-6 10/10 (superseding pin), batch-7 5/5, batch-8 6/6,
  iterable 10/10, DomTests 37/37, WindowOpen 22/22, Iframe 22/22, FetchSurface 11/11,
  BlobUrlFetch 7/7, NetworkFailure 3/3, EventLoop 11/11, Sandbox 8/8.
- **ES2020 supervisor** (`scripts/run-es2020.py --require-ready`, report dir
  `artifacts/es2020/20261222T201221Z-18216`): **green on the committed quiet tree**
  (`cb4ed0fd`) — host exit 0, all eight test262 shards exit 0, readiness exit 0
  (gating), process exit 0.
