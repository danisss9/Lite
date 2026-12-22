# Patch requests filed by S3 batch 2 (dom/events dispatch cluster)

Per plan §4.1: each request names the file (owner custody), the exact change, the clause,
and the measured evidence. Owners apply them inside their own batches or hand custody for
one batch in writing; the requester (S3) re-runs its cluster against the owner's commit
before closing. S3 can produce ready-to-apply diffs against the owner's branch on request —
the descriptions below are precise to method level so they can also be applied directly.

**Owner routing (coordinator question, 22 Dec):** PR-S3-1 → **S2 primarily** (`JsElement.SetOnProperty`
is the registration point; `JsWindow.cs` listener store is lane B/S4-adjacent — S2 coordinates
with them; S3's `JsEngine.cs` needs no edit for this one). PR-S3-2 → **S2 + lane C (LayoutNode.cs)
jointly**, with S3 landing the `JsEvent.preventDefault`/dispatcher seam in the same batch.
PR-S3-3 → **lane B / S4** (`JsWindow.DispatchInternal`). PR-S3-4 → **S5 primarily**
(`Interaction/` input-activation side) **with S2** (`JsElement.click()` IDL side) — S5 leads,
S2 co-signs. PR-S3-5 → **S2** (`JsElement.cs` on* surface). PR-S5-2 (ValidityState TypeMap,
filed by S5) → **S2** (`WebIdlInterfaces.cs`), not S3.

Evidence base for all: `--suite html5 --filter "^dom/events/"` on `290630a5`+S3-b1/b2,
report `Lite.Conformance/artifacts/s3-run.json` (pre-fix) and `s3-run-b2.json` (post-fix).
All named files are manifest-`included` (inventory review 2026-11-05).

---

## PR-S3-1 — body/frameset event handlers must be window event handlers

- **Files (owner):** `Lite/Scripting/Dom/JsElement.cs` (`SetOnProperty`, ~line 3425) +
  `Lite/Scripting/Dom/JsWindow.cs` (listener store) — S2 / lane B.
- **Clause:** HTML §8.1.5.1 — event handlers on `body` and `frameset` elements are
  *window* event handlers; the IDL attributes reflect the window's handler.
- **Change:** when the receiver element is `body` or `frameset`, `SetOnProperty` registers
  the handler on the window's listener store (and the getter reads it from there) instead
  of the element's own `Node.EventListeners`/`OnProperties`. Reflection must return the
  function (or null), not a raw object.
- **Evidence:** 40 of 41 `dom/events/non-cancelable-when-passive/*.html` are EMPTY
  (0 subtests, status 2, ~10 s each) — every one sets `document.body.onload = () =>
  runTest(…)` and `runTest` never executes because the window `load` dispatch path never
  includes `body`. `dom/events/Body-FrameSet-Event-Handlers.html` 24/48 subtests fail
  ("Convert to function expected function but got object"; no window forwarding).
  `handler-count.html?document` 1/2 fails. One root cause, ~64 files.

## PR-S3-2 — passive listener flag + default-passive rule

- **Files (owner):** `Lite/Models/LayoutNode.cs` (`EventListenerEntry` record, line 34) +
  `Lite/Scripting/Dom/JsElement.cs` / `JsDocument.cs` / `JsWindow.cs` (`addEventListener`)
  — S2 / lane B / lane C as custoded.
- **Clause:** DOM §2.9 "default passive value" + §2.7 addEventListener options.
- **Change:** (a) add a `Passive` field to `EventListenerEntry`; (b) at each
  addEventListener site, when `passive` is omitted/undefined and the type is
  `touchstart`/`touchmove`/`wheel`/`mousewheel` and the target is window, document, the
  root element, or `body`, default the flag to true; (c) honor the flag at invoke time:
  `JsEvent.preventDefault` must not set the canceled flag while a passive listener runs
  (S3 custody — `JsEvent.cs` / `EventDispatcher.cs`; S3 will land that seam together with
  the entry field so it is testable end-to-end; until then no WPT file flips).
- **Evidence:** `dom/events/passive-by-default.html` — 100 subtests asserting the default
  and explicit passive behavior across window/document/documentElement/body/div.

## PR-S3-3 — composedPath() for window-as-target dispatch

- **File (owner):** `Lite/Scripting/Dom/JsWindow.cs` (`DispatchInternal`) — lane B.
- **Clause:** DOM §2.9 composedPath.
- **Change:** when the dispatched event unwraps to a `JsEvent`, set
  `evt.DispatchPath = new List<object?> { <the window value> }` for the duration of
  `DispatchInternal` and clear it afterwards (S3 batch 2 added `JsEvent.DispatchPath` +
  `composedPath()`; node and standalone-target dispatch already record their paths).
- **Evidence:** `dom/events/window-composed-path.html` — listener must see
  `composedPath() == [window]`, and `[]` after dispatch. Currently fails with `[]` during
  dispatch (verified post-S3-b2: the only remaining failure in that file).

## PR-S3-4 — activation behavior cluster (121 subtests)

- **Files (owner):** `Lite/Scripting/Dom/JsElement.cs` (`click()`) + interaction pipeline +
  form submission — S2 / S5.
- **Clause:** DOM §2.9 activation behavior + HTML §4.10.* form controls, §4.6.5 `a`,
  §4.11.3 `details`/`summary`, §4.10.4 `label`.
- **Change:** `click()` (and trusted click input) must run the target's activation
  behavior: checkbox/radio checkedness toggle + input/change events, submit/image/reset
  button form submission, `a`/`area` navigation, `summary` → `details` toggle, label
  forwarding to its labeled control; disabled form controls must not dispatch click at
  all; only the nearest activatable ancestor runs (legacy-canceled-activation flag).
- **Evidence:** `dom/events/Event-dispatch-single-activation-behavior.html` 121/132
  subtests fail (measured pre-fix); `preventDefault-during-activation-behavior.html`,
  `Event-dispatch-on-disabled-elements.html` (7/9), `click-on-absolute-pseudo.html`,
  `Event-dispatch-redispatch.html` (trusted mouseup redispatch) same family.

## PR-S3-5 — animation/transition event handler IDL attributes

- **File (owner):** `Lite/Scripting/Dom/JsElement.cs` (on* property surface) — S2.
- **Clause:** the reviewed manifest classifies these files `included` (2026-11-05);
  `onanimationend`/`onanimationstart`/`onanimationiteration`/`ontransitionend` (and the
  webkit-prefixed aliases the tests exercise) must reflect as function/null and dispatch.
- **Change:** add the missing `onanimation*`/`ontransition*` (and `onwebkit*`) handler
  properties to the element surface, backed by `GetOnProperty`/`SetOnProperty`.
- **Evidence:** `dom/events/webkit-animation-end-event.html`,
  `webkit-animation-start-event.html`, `webkit-animation-iteration-event.html`,
  `webkit-transition-end-event.html` — 13/13 subtests each fail ("onanimationend should
  initially be null expected (object) null but got (undefined)").
  `EventListener-invoke-legacy.html` also times out waiting for transitionend/
  animationend dispatch (AnimationEngine.DrainEvents exists — verify the event types it
  emits match what these listeners register for).

---

## Already landed by S3 in batch 2 (no request needed)

- handleEvent validation at dispatch (EventDispatcher.InvokeListener) —
  `EventListener-handleEvent.html` 6/6 now pass.
- composedPath() for node + standalone-target dispatch (JsEvent.DispatchPath,
  EventDispatcher, JsEventTarget) — `EventTarget-constructible.any.js` 3/3 now pass.
- Per-interface event constructor subclasses + registrations + the
  `Event → EventTarget` prototype chain fix (duplicate `Event` key in the InterfaceBootstrap
  parents table) — `Event-subclasses-constructors.html` 49/49 now pass (was 6/49).
- Derived-class constructor splicing in `_makeConstructor` — `class Sub extends Event` /
  `extends EventTarget` instanceof + own members.
- Realm-shared `isTrusted` getter — `Event-isTrusted.any.js` now passes.
- Wheel deltas as WebIDL doubles (float could not round-trip 3.1).

---

## PR-S3-6 — option `selected` IDL attribute with selectedness/dirtiness (filed from S3 batch 4)

- **File (owner):** `Lite/Scripting/Dom/JsElement.cs` + the element-state store — **S2**
  (S5 co-interested: select-element work needs the same machinery).
- **Clause:** HTML §4.10.10 (the option element) — `selected` IDL attribute, selectedness,
  dirtiness; the Option named constructor's selectedness steps.
- **Change:** add the `selected` IDL attribute to option elements backed by a per-element
  selectedness flag and a dirtiness flag: content-attribute changes sync selectedness
  while not dirty; the IDL setter sets selectedness AND dirtiness; the Option constructor
  (S3 batch 4, landed) sets selectedness directly WITHOUT dirtying — which is why
  `new Option('t','v',true).selected` reads false while the attribute is present, and why
  later setAttribute/removeAttribute still update `.selected`
  (option-element-constructor.html tests 4, 5, 8, 9, 10).
- **Evidence:** `html/semantics/forms/the-option-element/option-element-constructor.html`
  — 8/11 subtests fail post-S3-batch-4, every one on `option.selected` reads
  ("expected false got undefined" — the attribute does not exist yet). Measured on
  `bd6d1a94` + batch 4.

---

## Batch 5 additions (rulings-batch-s3-5.md)

### PR-S3-7 — complete the DOMException code table (JsErrors.cs — owner per lane plan, NOT S3)

- **File (owner):** `Lite/Scripting/Dom/JsErrors.cs` (`DomCodes` dictionary) — not in
  S3's custody list; routed via the integrator.
- **Clause:** WebIDL error-names table (legacy DOMException codes).
- **Change:** `DomCodes` lists only 12 names; the WebIDL table has ~25 with non-zero
  codes. Same-realm throws of unlisted names get `code=0`: measured throw sites include
  `SecurityError` ×4 (should be 18) and `DataCloneError` ×1 (should be 25), plus
  `TypeError` ×8 routed through the Dom factory (should be native TypeErrors with no
  code — caller-side misuse of the Dom factory, JsDocument.cs:158/174/186 et al.).
  `assert_throws_dom("SECURITY_ERR", …)` reads `code === 18` and fails on 0.
- **Evidence:** grep of JsErrors.Dom call sites on `vibe/you-are-s3-script-engine-events`
  batch 5; same-realm shape preservation proven in rulings-batch-s3-5.md §R4.

### Design item — prototype-level member projection for host-backed interfaces (program-wide)

- **Raised from:** PR-S5-4 investigation (rulings-batch-s3-5.md §R3). Empirically,
  `Range.prototype.collapse`, `Node.prototype.appendChild`,
  `Event.prototype.preventDefault` are all `undefined` — interface prototypes carry no
  members; wrapper instances carry them as own properties. idlharness-style assertions
  (`Selection.prototype.deleteFromDocument.length`, descriptor reads, illegal-invocation
  brand checks) cannot pass for any host-backed interface until a projection mechanism
  exists (forwarders on the interface prototype, or per-class prototype wiring).
- **Why deferred:** whole-family behavior change (descriptor reads engine-wide) — needs
  §4.6 co-signs, an architect decision, and a full baseline run. Not a per-interface
  registration. S5's `selection/idlharness.window.js` additionally depends on their
  rewritten JsSelection.cs (their branch).

### Answers to batch-5 requesters

- **S6 (S6-P3):** applied in S3 batch 5 — TypeError rejections active now; the headers
  shape is in place and reads null/false until S6's native `contentType` field
  integrates (merge dependency, their branch). S6 re-runs
  `^FileAPI/url/url-with-fetch.any.js` against the S3 batch-5 commit per §4.1 step 3.
- **S5 (PR-S5-4):** registration half applied (Selection global + branding). The
  prototype-member half is the program-wide design item above — idlharness stays red
  until it lands. **S5 (PR-S5-6):** same-realm propagation verified intact on S3's
  tree (code=5 survives atob/document.contains paths); the cross-realm rehome was
  lossy and is now hardened (S3 batch 5). If selection tests still see `code`
  undefined, audit JsSelection/getSelection wiring for `JsEngine.Instance` singleton
  reads (program-wide audit item) — an error built on another runtime degrades to a
  plain Error at the host boundary, which reads exactly as code-undefined.
- **S2 (PR-S2-2a):** S3 half applied in batch 5 — window globals are NOT auto-projected
  (empirical probe: `close`/`focus`/`captureEvents` all undefined on globalThis; each
  window method needs an explicit HostShim forwarder or SetValue registration in
  JsEngine.cs, S3 custody). Added defensive `globalThis.captureEvents`/`releaseEvents`
  forwarders: callable no-ops returning undefined today (nothing.html's assertion),
  delegating to S4's JsWindow host methods once their batch-14 half integrates.
  Pin: `Window_CaptureReleaseEventsAreCallableNoOps`. **S2 (PR-S2-2b):** joint review with S4
  pending (DocumentState.cs is S4 custody; the JsEngine.RegisterFacade /
  DocumentFacade static paths are S3's half — scheduled with the singleton audit).
  **S2 (PR-S2-2c):** [JsName] attribute — acknowledged, low priority, scheduled with
  the interop audits.

---

## Batch 6 additions (post-Integration-Window-1; rulings-batch-s3-6.md)

### PR-S3-8 — 2014-target canvas image-data creation path unimplemented (S8/S2 custody)

- **Files (owners):** `Lite/Scripting/Dom/JsCanvasContext2D.cs` (S8 canvas surface) /
  `Lite/Scripting/Dom/JsElement.cs` getContext entry (S2) — NOT S3 custody.
- **Clause:** REC §4.11.4.2 — `createImageData()`/`getImageData()`/`putImageData()` are
  the 2014 creation/inspection path for ImageData objects.
- **Gap:** grep-verified on merged main `7a4d2583`: none of the three methods exists
  anywhere in `Lite/`; S8's `JsImageData` backing type exists
  (`Lite/Media/Canvas/CanvasScriptTypes.cs`) but nothing exposes it to script. With the
  ImageData constructor ruled post-target, this target path is the only legitimate way
  script obtains ImageData objects in 2014 — its absence is a target engine gap, not a
  post-target red.
- **Requested:** implement the three context methods backed by `JsImageData`; S2's
  amended `s8-b2-webidl-typemap.diff` (TypeMap row kept per rulings-batch-s2-3.md item 5)
  then brands the returned objects (`instanceof ImageData`).

### Reclassification filing — FormDataEvent / SubmitEvent globals: POST-TARGET

- **Integrator ruling (confirmed 2026-12-22):** neither interface exists in the 2014
  REC; the REC fires a plain `submit` Event, which `Lite/Interaction/FormSubmitter.cs`
  already dispatches on merged main (verified: `evt.Init("submit", true, true)` +
  `EventDispatcher.DispatchEvent`). **S3 will not register these globals.**
- **Action for S5:** form-submission cluster subtests asserting `FormDataEvent` /
  `SubmitEvent` globals (or `new SubmitEvent(...)`, `ev.submitter`) should be
  reclassified post-target with this citation; coordinate the marker with the
  integrator. If the integrator ever rules either interface target, the registration
  pattern is known (SetValue + parents row + event-subclass pattern from S3 batch 2).

### Routing confirmations (batch 6)

- **IJsIterable → S5 (confirmed by integrator):** seam verified connected on main
  (`QuickJsInterop.cs` interface + projection + member filtering intact post-merge);
  probe: `[...new FormData(form)]` throws `TypeError: value is not iterable` because
  `JsFormData` does not implement `IJsIterable` (checked main AND S5's worktree). S5's
  custody piece: `class JsFormData : IJsIterable` with
  `IEnumerable<object?> GetIteratorEntries()` yielding `[name, value]` pairs (they
  arrive as JS arrays; the binder never exposes the method script-side).
- **JsErrors "[object Object]" projection:** two points verified by probe —
  (a) `JavaScriptException` base Message = `error.ToString()` = "[object Object]" for
  shape objects (S3 custody, `QuickJsInterop.cs`; fix shape: read the error's own
  `message` property when string) — sequencing approved by integrator, coordinate with
  S2; (b) JS→CLR `Realm.Exception()` in `Lite.QuickJs/QuickJsRuntime.cs` (runtime
  library, NOT S3 custody — do not change unilaterally mid-P1 per integrator).
- **Status notes from S2's rulings-batch-s2-3.md (their worktree):** PR-S3-7 (DomCodes
  table) fixed by S2 commit `e7f47df0`; PR-S5-5 (JsRange.toString offset) fixed by S2
  commit `6e6e6918`; ImageData TypeMap row KEPT / KnownInterfaces entry REMOVED per
  their commit `3ba9eff6` — all pending their merge.
- **P1 dialog regression:** root-caused to S4's batch-14 `window.closed` own
  globalThis accessor (bisect + probe evidence in rulings-batch-s3-6.md §5); routed to
  S4 by the integrator with the Window.prototype recommendation.

### S6-P4 status (batch 6, R4 in rulings-batch-s3-6.md)

- **Shim half APPLIED** (commit pending with batch 6): defensive Request/blob-ref
  routing supporting both exposure hooks S6 proposed (`__blobRef` property or
  `__getBlobRef` global) and both native entry shapes (4th `__nativeFetch` arg or
  `__nativeFetchWithBlob`). Degrades to the exact pre-S6-P4 string path until S6's
  native half lands. Pin: `Fetch_RequestInputDegradesToTypeErrorRejection`.
- **Measured on main + shim half:** url-with-fetch.any.js 13/16; the 3 reds are all
  native-side (2 Request-BlobRef + 1 fetch-call-time blob capture — all in S6's
  uncommitted batch-4). **S6 action:** land the native half (any supported hook) and
  re-run `^FileAPI/url/url-with-fetch.any.js` — expected 16/16.
- **Era note:** S6 independently ruled FormDataEvent/SubmitEvent post-target
  (SubmitEvent 2019, FormDataEvent 2020) — same conclusion as S3's ruling; manifest
  reclassification proceeds per the integrator.
