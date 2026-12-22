# Rulings — batch S3-5 (re-sync + S6-P3 + PR-S5-4 half + PR-S5-6 hardening)

Date: 2026-12-22 (program clock). Agent: **S3 Script engine & events**.
Branch: `vibe/you-are-s3-script-engine-events` (base `290630a5`).
Scope: (1) re-sync of the S4-owned `AuxiliaryBrowsingContexts.cs` copy per the
integrator's critical note; (2) S6-P3 fetch shim; (3) PR-S5-4 Selection global
(registration half); (4) PR-S5-6 DOMException shape preservation in the interop
rehome. Rulings were written before each fix; every pin was run pre-fix to capture
the "before" value (both-ways discipline).

## 1. Rulings

### R1 — AuxiliaryBrowsingContexts.cs re-sync (integration blocker; S4 custody file)

The integrator relayed S4's §4.1 step-3 finding: P-S4-1 (batch 4, `7006d251`) makes
`NestedEngines()` yield auxiliary engines, so `FindByName`'s subtree walks reach
noopener-severed records without the familiarity skip — measured on the combined
tree as `Open_NoopenerReturnsNullAndSeversOpener` failing
(`Expected "false|true" but got "false|false"`). S4's fix (their `392b84f9`,
batch 13 R2) is an `IsFamiliar` gate on every candidate path.

Ruling: **engine** defect in S4's custody file, latent until S3's patch activates
it. S3 carries a verbatim copy "S4 remains owner; re-sync before integration" —
the copy MUST track the owner's version. Action taken: replaced the copy with
S4's `392b84f9` blob (byte-identical modulo working-tree CRLF; `+15` lines, the
gate only). Verified inert on this branch: the only consumer here is
`JsEngine.NestedEngines → OpenEnginesOfTopLevel` (untouched by the gate);
`FindByName` has no callers on this tree (`window.open` is still the headless
null-returning stub — S4's creation machinery is not on this branch), so the
behavioral both-ways evidence lives in S4's rulings-batch-13 (combined tree:
fail without gate → 23/23 WindowOpen with gate). Build clean; canary and units
unchanged (below).

### R2 — S6-P3: fetch shim rejections + response.headers (JsEngine.cs, S3 custody)

S6's `url-with-fetch.any.js` fails 13 subtests: rejections are plain `Error`
(Fetch §4.5 requires `TypeError`) and the resolved Response exposes no `headers`.
Ruling: **engine** defect, shim level, S3 custody (the request was originally
misrouted to S1). Fix applied verbatim from S6's request: `reject(new
TypeError(r.error))` plus a minimal `headers` shape (`get`/`has` over
`r.contentType`).

Merge-dependency note: this tree's `JsFetch.FetchResult` has no `contentType`
field (S6's blob:/data: native batch is on their branch), so the headers shape
degrades to null/false reads here and lights up when S6's native side
integrates. The TypeError half is fully active now. Pins:
`Fetch_RejectionIsTypeError` (pre-fix `false|Error` → post-fix `true|TypeError`,
malformed `data:` URI — deterministic, no network) and
`Fetch_ResponseExposesHeadersShape` (pre-fix: `r.headers` undefined, the read
throws inside the then-callback → post-fix shape reads
`function|function|null|null|false`, `text()` still resolves the body).

### R3 — PR-S5-4: Selection interface global — split ruling

S5's claim: `selection/deleteFromDocument.html`, `selection/idlharness.window.js`
fail on `'Selection' is not defined`. Investigation on this tree:

- `WebIdlInterfaces.TypeMap` **already** maps `JsSelection → "Selection"` (last
  row) — but `Selection` was missing from the `InterfaceBootstrap` `parents`
  table, so no prototype existed and branding was a no-op.
- Empirical probe: prototype-level members do not exist for ANY host-backed
  interface here (`Range.prototype.collapse`, `Node.prototype.appendChild`,
  `Event.prototype.preventDefault` all `undefined`) — members live as own
  properties on wrapper instances.

Ruling, split:
- **Registration half — engine defect, target, fixed now**: added
  `Selection: null` to the `parents` table (null parent → no ordering constraint;
  placed beside `Range: null`). This creates the spec-correct shape: WebIDL gives
  Selection no [Constructor], so the bootstrap's illegal-constructor global is
  correct (`new Selection()` throws TypeError), and the existing TypeMap row
  activates branding. Pins: `Selection_GlobalExistsWithIllegalConstructor`
  (pre-fix ReferenceError → post-fix `function|TypeError|proto-object|ctor-identity`)
  and `Selection_GetSelectionBrandsToInterfacePrototype` (post-fix
  `true|true|[object Selection]`).
- **Prototype-member half — deferred, program-wide**: `Selection.prototype.
  deleteFromDocument.length` (deleteFromDocument.html subtest 1) and the
  idlharness surface need prototype-level member projection, a mechanism absent
  for every host-backed interface — not a Selection-specific registration.
  Additionally this tree's `JsSelection.cs` is the pre-rewrite version (136
  lines, no `deleteFromDocument`); S5's rewritten file is on their branch, so
  the member surface is a merge dependency regardless. Filed back to the
  integrator as a design item (whole-family flip risk: projecting members onto
  interface prototypes changes descriptor reads engine-wide; needs §4.6
  co-signs and a full baseline run). S5 should not expect idlharness green from
  the registration alone.

### R4 — PR-S5-6: DOMException `code` loss — same-realm intact, rehome hardened

S5's claim: `assert_throws_dom` sees `code` undefined when DOMExceptions
propagate. Investigation (all measured on this tree):

- **Same-realm propagation is intact**: `atob('!!!')` (delegate path) and
  `document.contains(42)` (host-method path) both deliver the full own-property
  shape — pre-fix probe read `name=InvalidCharacterError|message=…|code=5|
  ctor=DOMException|keys=name,message,code,constructor`. `ConvertToNative`
  returns the real native object for `JsValueObject` and `InvokeHost` throws it
  via `lite_throw_value`.
- **The cross-realm rehome WAS lossy**: `RehomeException` (and the
  `ConvertToNative` cross-realm error path) read only name/message and rebuilt
  through `JsErrors.Dom`, which re-derives `code` from a 12-entry table and
  forces the DOMException constructor. Measured pre-fix via iframe
  `contentDocument.dispatchEvent()` (child-realm native TypeError): received
  `name=TypeError|code=0|ctor=DOMException|keys=code,constructor,message,name`
  — an invented `code=0` and a relabeled constructor on a native error.
  (Instrumentation confirmed the rehome branch fires on this path.)
- Ruling: **engine** defect in the rehome (S3 custody, `QuickJsInterop.cs`),
  fixed with a shared `MaterializeErrorInThisRealm` helper: own `code` copied
  only when the source carries one; constructor re-resolved BY NAME in the
  target realm (function values cannot cross runtimes); name/message always.
  Own properties beyond the four are still dropped (noted, out of scope).
  Pins: `NativeError_CrossRealmRehomePreservesShape` (pre-fix corrupted values
  above → post-fix `name=TypeError|code=undefined|ctor=TypeError|
  keys=constructor,message,name`) and preservation pins
  `DomException_SameRealmShapePreserved` (`code=5`) and
  `DomException_CrossRealmRehomePreservesCode` (child-realm InvalidStateError
  keeps `code=11|ctor=DOMException`).

Answer to S5: same-realm propagation preserves `code` (evidence above), so if
their selection tests still see `code` undefined after this lands, the likely
cause is the **JsEngine.Instance singleton** (the program-wide audit item): an
error built on a different runtime degrades at the `InvokeHost` runtime check
to a plain `Error(message)` — which reads exactly as `code` undefined with
`name="Error"`, and `assert_throws_dom` checks `code` first. Their
`JsSelection`/`getSelection` wiring should be audited for singleton reads
(`JsEngine.For(pageEngine)` is the correct pattern). Separately filed: the C#
`JsErrors.DomCodes` table (JsErrors.cs, not S3 custody) lacks SecurityError(18),
DataCloneError(25) and other WebIDL names — same-realm throws of those names
get `code=0`; patch request PR-S3-7 to the file's owner.

### R5 — PR-S2-2a: window.captureEvents / releaseEvents (REC ch. 11 §11.3.1 no-ops)

The integrator asked whether PR-S2-2a needs an S3 half now that S4 landed the
JsWindow no-ops (their batch 14). Empirical probe on this tree: window methods
are **not** auto-projected onto the global — `close`, `focus`, `stop`, `print`,
`captureEvents` all read `undefined` on `globalThis`; each window method reaches
script only through an explicit HostShim forwarder or `SetValue` registration in
`JsEngine.cs` (S3 custody) — `alert` via `SetValue` (line ~383), the event
methods via HostShim forwarders. Ruling: **target** (REC ch. 11 lists these as
required no-op obsolete methods; nothing.html asserts
`assert_equals(window.captureEvents(), undefined)`), **S3 half required and
applied**: defensive `globalThis.captureEvents`/`releaseEvents` forwarders in
HostShim — callable no-ops returning `undefined` today (the spec'd behavior,
independent of S4's half), delegating to `__jsWindow.captureEvents()` /
`releaseEvents()` once S4's batch-14 host methods integrate. Pin:
`Window_CaptureReleaseEventsAreCallableNoOps` (pre-fix: `undefined` globals,
"not a function"). WPT evidence (`s3-nothing-b5.json`): the two window subtests
flip to pass; the three document-level subtests stay red on this tree pending
S2's JsDocument.cs half (their branch). An earlier patches-doc draft claimed no
S3 half was needed — corrected after the probe.

## 2. Verification evidence

- New pins: `Html5BatchS3Batch5Tests` 8/8 (pre-fix measurements recorded above;
  the preservation pins passed pre-fix and still pass).
- Filtered units, zero losses: EventLoopTests 11, EventsTests 22,
  QuickJsBridgeTests 20, Html5BatchS3EventsTests 14, Html5IterableHostObjectTests
  10, Html5BatchS3ImageTests 3, Html5BatchS3InteropPatchTests 8,
  DomAuthorityTests 37, FormDataEntryList 4 (re-run after the final HostShim
  edit: EventLoop 11, Events 22, QuickJsBridge 20, S3Events 14, InteropPatch 8,
  DomAuthority 37 — all green).
- Canary (`s3-canary-b5.json`): **155/155 passed, baseline 58/58 in-scope held,
  0 regressed, 0 missing** — identical to batch 4.
- dom/events cluster rerun (`s3-run-b5.json`): **50 pass / 48 fail / 40 empty of
  138 — per-path outcomes IDENTICAL to the post-batch-2 report (`s3-run-b2.json`),
  zero transitions; baseline 30/30 in-scope held, 0 regressed, 0 missing.**
- nothing.html (`s3-nothing-b5.json`): `window.captureEvents` and
  `window.releaseEvents` subtests **flip to pass** (status 0; pre-fix "not a
  function"). The 3 document-level subtests (`document.clear`,
  `document.captureEvents`, `document.releaseEvents`) still fail on this tree —
  S2's JsDocument.cs half is on S2's branch (merge dependency, their custody).
- ES2020 supervisor (`run-es2020.py --require-ready`): **GREEN** — report
  `20261222T153746Z-24764` on the quiet committed tree (`92cce7ff`), host 20/20
  `completed: True`, all 8 test262 shards exit 0, readiness exit 0 (gating),
  runtime files unchanged.

## 3. §4.6 co-sign response — S4 rulings-batch-13 §R3 (win.onload deferral proposal)

S4 proposes: keep the initial about:blank creation synchronous in
`JsWindow.CreateAuxiliary`, but queue the URL navigation (`Parser.ParseChildPage`
call) as a macrotask on the auxiliary engine (drained via P-S4-1), and likewise
defer `NavigateAux`'s re-parse. All edits in S4 custody (`JsWindow.cs`); no
Parser.cs edit. **S3 co-signs, with conditions** (recorded here per §4.6; the
integrator's co-sign is the other half):

1. **Spec alignment confirmed** — HTML §5.2/§8.1: navigation is a task; the
   auxiliary window's load fires after the opener's current script finishes.
   S4's probe evidence (aux engine reads `readyState === "complete"`
   synchronously inside `ParseChildPage` today) matches the defect description.
2. **S3-custody impact verified sound**: a macrotask queued on the aux engine is
   visible to `HasPendingTreeTasks` (recurses through `NestedEngines()` →
   `OpenEnginesOfTopLevel`, the P-S4-1 seam), so the `HeadlessPage.cs:64` /
   `BrowserWindow.cs` pump loops keep draining until it runs — no starvation.
   Ordering falls out correctly: opener script task completes → pump drains the
   aux queue → parse → `DispatchLoad` → the opener-set `win.onload` fires.
3. **Conditions**:
   - The deferred navigation must carry its target engine explicitly — no
     `JsEngine.Instance` ambient reads (program-wide singleton audit item;
     `ParseChildPage` restores the singleton on return, so ambient reads inside
     a deferred task are a hazard).
   - Exactly one load dispatch: the synchronous initial about:blank must not
     dispatch load in-line (that is the current bug), and the queued navigation
     dispatches it once — pin both `open('')` and `open(url)`.
   - The enqueue must use the engine macrotask queue (`_macrotasks`, the same
     queue timers use) so `HasPendingTasks` observes it.
   - Full baseline run before/after per §4.6 (S4 already committed): tests
     asserting synchronous `w.location.href === url` after `open(url)` will see
     `about:blank` first — spec-correct (location updates when the navigation
     task runs), so any currently-passing such test was false-green; enumerate
     the flips explicitly in S4's batch record.

## 4. Flips / co-signs

None. No manifest edits, no requirement flips, no cross-track edits. The
Selection parents-table line adds one interface global (additive; no existing
global changes shape). The rehome change alters only cross-realm error
materialization (same-realm paths untouched — preservation pins prove it).
