# Rulings — S3 batch 2: dom/events dispatch cluster (reproduce + rulings + landed fixes)

Date: 22 December 2026. Agent: S3. Base: `290630a5` + batch 1 (`0dc0002a`).
Evidence: `--suite html5 --filter "^dom/events/" --baseline …/A-pass.txt --parallel 2`,
report `Lite.Conformance/artifacts/s3-run.json` (pre-fix) and `s3-run-b2.json` (post-fix)
(WPT `4fea7806…`, manifest `3545ab86…`).

**Measured pre-fix: 46 PASS / 52 FAIL / 40 EMPTY of 138 files.
Post-fix: 50 PASS / 48 FAIL / 40 EMPTY — baseline 30/30 in-scope held both ways
(0 regressed, 0 missing).** The 108-file queue over-counts: the filter runs the whole
directory, so already-passing neighbours are included.

**Landed in this batch** (commit `3aa46ec5`, pins `Html5BatchS3EventsTests` 14/14):
- §E handleEvent validation — `EventListener-handleEvent.html` 6/6 (was 2/6 failing).
- §D composedPath for node + standalone-target dispatch —
  `EventTarget-constructible.any.js` 3/3 (was 0/3).
- §C event constructor subclasses + registrations + the `Event→EventTarget`
  parents-table fix + the `_makeConstructor` derived-prototype splice —
  `Event-subclasses-constructors.html` 49/49 (was 6/49).
- Realm-shared `isTrusted` getter — `Event-isTrusted.any.js` passes (was failing).
- Wheel deltas as WebIDL doubles (float could not round-trip 3.1).

**File-level flips: exactly 4 newly passing, 0 newly failing** (verified by
comm-ing the pre/post outcome lists): `Event-isTrusted.any.js`,
`Event-subclasses-constructors.html`, `EventListener-handleEvent.html`,
`EventTarget-constructible.any.js`.

**Verification:** units — 14 new pins pass, zero losses in `EventsTests` (22),
`EventLoopTests` (11), `QuickJsBridgeTests` (20), `Html5Batch2DomAuthorityTests`
(12), `Html5IterableHostObjectTests` (10), `FormDataEntryListTests` (4),
`DomAuthorityTests` (37). Cluster rerun post-fix: baseline 30/30 held.
Canary (covers batches 2–3, report `s3-canary-b2.json`): **155/155 passed,
baseline 58/58 in-scope held, 0 regressed, 0 missing.**
`DomTests.OffsetLeft_…` fails on this machine — verified pre-existing on base
`290630a5` in a separate provisioned worktree (identical values), not a
regression; left for its owning lane.

Judgements are per family below; `engine` items name the owning custody. Every file named
below is classified `included` in `Lite.Conformance/Wpt/html5-applicability.json`
(inventory review 2026-11-05, "feeds the Milestone 4 engine queue") — this batch rules the
engineering cause, and any reclassification remains the integrator's manifest act. Fixes
land in this batch only where the file is S3 custody; everything else travels as a patch
request (§4.1) listed at the bottom.

## A. Body/frameset event handlers are not window event handlers — `engine` (S2/lane B)

HTML §8.1.5.1: event handlers on `body`/`frameset` ARE window event handlers.
`document.body.onload = fn` registers on the body element's own listener list
(`JsElement.SetOnProperty`); the window `load` dispatch path never includes `body`, so the
handler never runs.

- Evidence: 40 of 41 `dom/events/non-cancelable-when-passive/*.html` are **EMPTY**
  (0 subtests, harness status 2, ~10 s each) — every one sets `document.body.onload =
  () => runTest(…)` and `runTest` never executes. `Body-FrameSet-Event-Handlers.html`
  24/48 fail (reflection returns object, not function; no window forwarding).
  `handler-count.html?document` 1/2 fail.
- One root cause, ~64 files. Fix at registration time (JsElement.SetOnProperty +
  JsWindow) — **patch request PR-S3-1**.

## B. Passive listeners — `engine` (split custody)

`passive-by-default.html` (100 subtests) needs: (1) `passive` parsed from the options
dictionary — `EventDispatcher.ParseListenerOptions` reads only capture/once (**S3**);
(2) the flag stored on the listener — `EventListenerEntry` record lives in
`Lite/Models/LayoutNode.cs` (**not S3**); (3) `preventDefault` ignored while a passive
listener runs — `JsEvent.preventDefault` + dispatcher flag (**S3**); (4) the default-passive
rule (touchstart/touchmove/wheel/mousewheel on window/document/root/body default to
passive=true when omitted) at the addEventListener sites in JsElement/JsDocument/JsWindow
(**not S3**); `JsEventTarget.addEventListener` (**S3**).
- The 41 `non-cancelable-when-passive` + 20 `scrolling` files additionally wait on A
  (body.onload). Wheel scroll input itself exists (TestDriverBridge `wheel` op +
  vendor `action_sequence`).
- **Status:** not landed in this batch — the seam is split across four custodies and no
  single owner can make it testable end-to-end alone; PR-S3-2 carries the full design so
  the owning batch lands it in one piece. (An earlier draft of this sheet claimed the S3
  slices had landed; they had not — corrected before commit.)

## C. Event subclass constructors — `engine` (S3) — 43 subtests

`Event-subclasses-constructors.html` 43/49 fail; base `Event-constructors.any.js`
already passes 14/14. Needed: per-interface event subclasses with IDL defaults
(UIEvent `view`/`detail=0`; FocusEvent `relatedTarget`; MouseEvent `screenX/screenY/
buttons`; KeyboardEvent `location/repeat/isComposing/which/charCode`; CompositionEvent
`data`), `new UIEvent("x",{view:7})` throwing TypeError, per-global registration in
JsEngine.cs, and `class Sub extends Event` instanceof support (the `_makeConstructor`
derived-prototype splice in QuickJsInterop.cs). All **S3 custody** (JsEvent.cs,
JsEngine.cs, QuickJsInterop.cs). Lands in this batch.

Also found while ruling: the InterfaceBootstrap `parents` table declares `Event` twice
(`Event: 'EventTarget'` then `Event: null` — the later wins), so `Event.prototype` does
not chain to `EventTarget.prototype`. Verified suspect for `event instanceof EventTarget`;
fixed with C (JsEngine.cs is S3 custody).

## D. `composedPath()` missing — `engine` (S3 + lane B slice)

`EventTarget-constructible.any.js` 3/3 and `window-composed-path.html` 2 subtests fail with
"not a function". `JsEvent.composedPath()` (**S3**) returning the dispatch path
(target-first order; `[]` when not dispatching); the node dispatcher and
`JsEventTarget.dispatchEvent` record it (**S3**). Window-as-target dispatch lives in
`JsWindow.DispatchInternal` (**lane B**) — **patch request PR-S3-3** to set the path there.

## E. `handleEvent` validation — `engine` (S3)

`EventListener-handleEvent.html`: an object listener's `handleEvent` is Got at dispatch
time; a throwing Get propagates the exact value; a non-callable result (null, 42, absent)
must throw a TypeError surfaced as an uncaught error (window `error` event).
`EventDispatcher.InvokeListener` currently stays silent. Fix in **S3** custody; lands in
this batch. The cross-realm variant additionally fails on iframe realm construction
(" is not a constructor") — separate lane-B iframe issue, ruled `engine` (lane B).

## F. Activation behavior — `engine` (S2 + S5) — 121 subtests

`Event-dispatch-single-activation-behavior.html` 121/132 fail: `click()` must run
activation behavior (checkbox/radio toggling, submit/image/reset button form submission,
a/area navigation, summary→details toggle, label forwarding, disabled controls not
dispatching). Lives in `JsElement.click()`/interaction (S2) and form submission (S5).
**Patch requests PR-S3-4.** `preventDefault-during-activation-behavior.html`,
`Event-dispatch-on-disabled-elements.html` (7/9), `click-on-absolute-pseudo.html`,
`Event-dispatch-redispatch.html` (trusted redispatch) same family.

## G. Timestamp resolution — `engine` (S3, JsEvent.timeStamp)

`Event-timestamp-safe-resolution.html`: coarsening to ≥5 µs missing (engine reports
resolution 1). `Event-timestamp-high-resolution.https.html`: `GamepadEvent` global absent.
`Event-timestamp-cross-realm-getter.html` fails on cross-realm access (lane B realms).
All three files are manifest-`included` (review 2026-11-05); any reclassification of the
Gamepad slice is the integrator's act, not this batch's.

## H. webkit* handler aliases — `engine` (S2, JsElement) — manifest-`included`

`webkit-animation-*`/`webkit-transition-end-event.html` 13/13 each: `onanimationend` etc.
IDL attributes absent (getter undefined, must be null; prefixed aliases). These files are
classified `included` by the 2026-11-05 manifest review, so the obligation stands as
reviewed; the fix is the missing IDL attributes on elements — **patch request PR-S3-5**.
(If the integrator later rules the webkit-prefixed aliases post-target against the 2014
REC §8.1.5, that is a manifest edit with citation, not an engine change.)

## I. `window.event` save/restore — `engine` (S3, EventDispatcher.InvokeListener)

`event-global-is-still-set-when-coercing-beforeunload-result.html` (window.event undefined
during result coercion), `window-event-restored-after-throwing-onerror.html` (not restored
after a throwing onerror), `event-global-is-still-set-when-reporting-exception-onerror.html`.
The save/restore wrapper exists in InvokeListener; the beforeunload coercion path and the
onerror report path bypass it. Lands in this batch where reachable from S3 files.

## J. Smaller singles (ruled, queued)

- `mouse-event-retarget.html`: `offsetX/offsetY` absent on JsEvent — `engine` (S3 adds the
  properties; values are layout-coupled, needs the target's border box — verify feasibility).
- `Event-isTrusted.any.js`: 1 subtest — `engine` (S3, JsEvent.isTrusted surface).
- `EventTarget-add-listener-platform-object.html`: "cannot read property 'define' of
  undefined" — `engine`, investigate (Object.defineProperty on a platform object).
- `EventListener-incumbent-global-*.sub.html`: "cannot read property 'postMessage' of
  undefined" — `engine` (lane B iframe contentWindow).
- `EventListener-addEventListener.sub.window.js`: cross-origin object case times out —
  `harness` (cross-origin serving) / lane B XHR.
- `EventListener-invoke-legacy.html`: transitionend/animationend listeners time out —
  `engine` (animation event dispatch; AnimationEngine.DrainEvents exists — investigate).
- `Event-dispatch-bubbles-*.html`: fail on `cloneNode`/`new Document()`/
  `createHTMLDocument` — `engine` but **S2 custody** (JsDocument/JsElement), not events
  dispatch proper; routed to S2.

## Patch requests filed with this batch (§4.1)

| ID | File (owner) | Change |
| --- | --- | --- |
| PR-S3-1 | `JsElement.cs` SetOnProperty + `JsWindow.cs` (S2/lane B) | body/frameset `on*` handlers register as window event handlers (HTML §8.1.5.1); reflection returns function/null |
| PR-S3-2 | `Lite/Models/LayoutNode.cs` EventListenerEntry + JsElement/JsDocument/JsWindow addEventListener (S2/lane B) | `Passive` flag on the entry; default-passive rule for touchstart/touchmove/wheel/mousewheel on window/document/root/body |
| PR-S3-3 | `JsWindow.cs` DispatchInternal (lane B) | set the JsEvent dispatch path for window-as-target dispatch so composedPath() answers [window] |
| PR-S3-4 | `JsElement.cs` click()/interaction + form submission (S2/S5) | activation behavior cluster (F) |
| PR-S3-5 | `JsElement.cs` (S2) | unprefixed `onanimation*`/`ontransition*` IDL attributes reflect as function/null |

## Already passing (46 files, must not regress)

`Event-constructors.any.js` (14 subtests), `Event-init-while-dispatching` (5),
`EventTarget-dispatchEvent` (25), `EventTarget-this-of-listener` (6),
`EventListenerOptions-capture` (4), `EventTarget-addEventListener.any.js`,
`EventTarget-removeEventListener.any.js`, `handler-count?window/?element`,
`label-default-action`, `legacy-pre-activation-behavior`,
`Event-timestamp-high-resolution` (4), `Event-type`/`Event-type-empty`,
`event-global-set-before-handleEvent-lookup.window.js`, `focus-event-document-move`,
`keypress-dispatch-crash`, `event-disabled-dynamic`, `scrolling/wheel-event-no-scroll-
after-prevent-default`, and neighbours — held by the `--baseline` gate on every rerun.
