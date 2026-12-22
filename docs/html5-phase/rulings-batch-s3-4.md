# Rulings — S3 batch 4: incoming patch requests P-S4-1, P-S4-2, PR-S5-1, PR-S5-3

Date: 22 December 2026. Agent: S3. Base: `290630a5` + S3 batches 1–3 (`bd6d1a94`).
Scope: applying the incoming cross-custody patch requests in the coordinator's triage
order (S4 → S5 quick wins; S8 and P-S4-3 deferred with reasons below).

## Applied

### P-S4-1 — auxiliary browsing contexts join `NestedEngines()` (S4 → S3, JsEngine.cs)

- **Ask** (S4 `rulings-batch-12.md` + `s4-batch12-p1-auxiliary-pumping.diff`): auxiliary
  contexts created by `window.open` are top-level contexts, so the iframe tree walk in
  `JsEngine.NestedEngines()` never reaches them and their task queues never drain.
- **Ruling:** `engine`, S3 custody (the enumerator), S4 custody (the registry). Applied
  verbatim: `NestedEngines()` now also yields
  `Dom.AuxiliaryBrowsingContexts.OpenEnginesOfTopLevel(this)` — the top-level-only
  enumerator avoids draining the same auxiliary once per group member.
- **Compile dependency, handled:** the diff references S4's new
  `Lite/Scripting/Dom/AuxiliaryBrowsingContexts.cs`, which does not exist on this branch.
  The file was **copied verbatim** from S4's worktree (uncommitted there at copy time) so
  this branch compiles; identical content on both branches merges cleanly at integration.
  **S4 remains the file's owner — if S4 edits it before integration, the copies diverge
  and the integrator must re-sync** (flagged to the coordinator).
- **Pin:** `NestedEngines_YieldsAuxiliaryEnginesFromTopLevelOnly` — empty walk before
  registration (negative), exactly one yield from the top after, zero from the auxiliary
  itself (no double-drain).

### P-S4-2 — dynamic-member set trap (S4 → S3, QuickJsInterop.cs)

- **Ask** (`s4-batch12-p2-proxy-set-trap.diff`): `win.onload = fn` on a WindowProxy lands
  as a wrapper expando the target window never sees; the proxy needs a `set` trap routing
  to an optional `IJsDynamicMembers.TrySetMember`.
- **Ruling:** `engine`, S3 custody. Applied verbatim: default interface method
  `TrySetMember(...) => false` (existing implementors unchanged — backward compatible),
  `__memberSet` host function, `set` trap that keeps declared members on the
  `Reflect.set` path and falls through to the default set when the host declines.
- **Pins:** `DynamicMembers_SetTrapRoutesToHost` (set reaches the host, no expando
  created — read-back answers through the get trap) and
  `DynamicMembers_DefaultSetFallsThroughToExpando` (negative: a host without the
  override keeps the old expando behavior).
- **S4 side:** their `JsWindowProxy` implements `TrySetMember` by marshalling the handler
  into the target realm. Per §4.1 step 3, S4 re-runs their cluster against this commit.

### PR-S5-1 — `Option` constructor global (S5 → S3, JsEngine.cs)

- **Ask** (S5 `S5-batch-1-requests.md`): `ReferenceError: 'Option' is not defined` in the
  constraints harness (`validator.js`); 6 constraint files blocked.
- **Ruling:** `target` (manifest-`included`), S3 custody for the global registration.
  Applied in the same shape as the batch-3 Image global: detached `option` element via
  `DocumentFacade.createElement("option")`, text appends a Text node when non-empty after
  String() conversion, `value` sets the content attribute whenever not undefined (empty
  string still sets it), `defaultSelected` sets the selected content attribute (JS
  truthiness = WebIDL ToBoolean), `Option.prototype = HTMLOptionElement.prototype` with
  the strict descriptor. Tag-based branding gives `instanceof`/`getPrototypeOf` for free.
- **Partial by custody:** `option-element-constructor.html` now passes the structural
  subtests; the 8 remaining failures are all `option.selected` reads — the **`selected`
  IDL attribute with selectedness/dirtiness flags does not exist in the engine at all**
  and lives in `JsElement.cs` (S2 custody). Filed as **PR-S3-6** (below). S5's
  `new Option('test1', '')` ReferenceError is fixed; their files' next failures are
  theirs to re-measure against this commit.
- **Pins:** `Option_NoArgumentsGrowsNothing`, `Option_TextValueAndFalsyArguments`
  (false→"false", undefined skips, empty value still sets the attribute),
  `Option_DefaultSelectedSetsAttributeOnly`.

### PR-S5-3 — JS Date interop (S5 → S3, QuickJsInterop.cs)

- **Ask:** `valueAsDate` must return a real JS `Date`; S5's getter currently evals
  `new Date(ms)` per access and `.ToObject()` JSON-round-trips it (a Date stringifies
  through toJSON, losing object identity).
- **Ruling:** `engine`, S3 custody. Applied: `Engine.CreateDate(double epochMs)` —
  cached per-realm `(ms) => new Date(ms)` factory returning a `JsValue` wrapping the
  realm's own Date — plus additive `DateTimeOffset`/`DateTime` → JS Date cases in
  `ConvertToNative` (no exposed host returns one today, so nothing changes shape).
- **S5 side (noted for their batch):** their getter becomes `return _engine.CreateDate(ms);`;
  their setter's `object? value` parameter JSON-round-trips a real Date into a string
  (ConvertArgument `object` → ToObject → ConvertObject), so the parameter should become
  `JsValue?` for the `value is JsValue jv` branch to see the Date. Both adaptations are
  in their custody (`JsElement.cs` grant region).
- **Pins:** `CreateDate_ReturnsRealDateInstance` (DateTimeOffset property → real Date,
  getTime round-trip), `CreateDate_SeamRoundTripsEpochMilliseconds`.

## Deferred with reasons

- **P-S4-3 (global `window[0]` indexed access + headless default navigation):** S4 filed
  a design question, not a diff. The indexed-access part needs frame-tree sync hooks
  (the named-property sync pattern extended to index keys) — a design task for the next
  S3 batch, recorded here so it is not lost. The headless `OnNavigate` default is
  shared-harness custody (`Lite.Conformance/Harness/HeadlessPage.cs`) with a
  report-keying consequence S4 already identified; routed to the integrator/harness owner.
- **S8 WebVTT constructors (`s8-b1-jsEngine-constructors.diff`):** the diff's two
  `SetValue` lines reference `Media.JsTextTrackCue`/`Media.JsTrackEvent`, which exist
  only on S8's branch (`vibe/webvtt-text-track-surface`) — applying them here would not
  compile, and applying only the `parents`/statics hunks would make the bootstrap
  auto-create *illegal-constructor* globals for TextTrackCue/TrackEvent, which could
  false-green post-2014 "constructor throws" assertions. **Deferred to integration:**
  either the coordinator merges S8's branch first, or S3 cherry-picks S8's type files on
  request. The diff's context is also stale against batch 2's event-subclass
  registrations (`CompositionEvent`/`TextEvent` now bind subclasses) and needs
  re-basing when applied. Routing answer for the coordinator: S8's other two diffs
  (`s8-b1-jsElement-texttracks.diff`, `s8-b1-webidl-typemap.diff`) are S2 custody, not S3.

## Verification

- Units: 8 new pins in `Html5BatchS3InteropPatchTests.cs`, all passing; zero losses in
  `EventsTests` (22), `QuickJsBridgeTests` (20), `Html5BatchS3EventsTests` (14),
  `Html5IterableHostObjectTests` (10), `Html5BatchS3ImageTests` (3),
  `DomAuthorityTests` (37), `EventLoopTests` (11).
- WPT: `Image-constructor.html` still 5/5 (regression check);
  `option-element-constructor.html` 3/11 (structural subtests pass; the 8
  selectedness subtests wait on PR-S3-6).
- Canary (report `s3-canary-b4.json`): **155/155 passed, baseline 58/58 in-scope held,
  0 regressed, 0 missing.**
- ES2020 supervisor (`run-es2020.py --require-ready`): **GREEN** — report
  `20261222T120659Z-27888`, host 20/20 `completed: True`, all 8 test262 shards exit 0,
  readiness exit 0 (gating), runtime files unchanged. An earlier re-run
  (`20261222T115040Z-18388`) read red with 21 blockers, all tracing to
  `host.json completed: False`: the run had been started while two commits
  (`7006d251`, `f32f3eee`) landed mid-run, and `ExecutionEvidence.Write` re-hashes the
  repo at run end (`completed = identity == CaptureIdentity()`), so the host report —
  whose identity window straddled `f32f3eee` — was correctly rejected as
  not-reusable evidence even though all 20 host tests and all 8 shards had passed.
  **Hazard for all lanes: never edit or commit while a supervisor/evidence run is in
  flight; the freshness guard invalidates the whole report.** Re-run with a quiet
  tree went green.

## Flips / co-signs

None. No manifest edits, no requirement flips, no cross-track edits.
