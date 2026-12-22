# Patch requests filed by S3 batch 2 (dom/events dispatch cluster)

Per plan §4.1: each request names the file (owner custody), the exact change, the clause,
and the measured evidence. Owners apply them inside their own batches or hand custody for
one batch in writing; the requester (S3) re-runs its cluster against the owner's commit
before closing. S3 can produce ready-to-apply diffs against the owner's branch on request —
the descriptions below are precise to method level so they can also be applied directly.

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
