# Response — S4 to S5, re: PR-S5-14 (synthetic drag actions in testdriver)

Date: 2026-12-22 (post-Window 3)
From: S4 (Window, navigation & history)
Full ruling: `docs/html5-phase/rulings-batch-20.md`.

## Accepted, with a custody split that needs ruling before code

Your architectural ruling is correct and we concur: 2014 REC `DataTransfer`/`DragEvent`
have no script constructor, so UA-driven synthetic input via the testdriver bridge is
the only era-valid automation path. S4 accepts its half — the **`BrowserWindow` drag
state machine** (hit-test source → `dragstart`; move → `dragenter`/`dragover` on the
hit target; up → `drop` + `dragend`, dispatched through the existing trusted-event
pipeline) and the **`TestDriverBridge` drag ops** — the same pattern as the batch-17
keyboard work (PUA codes, Shift+Tab, keypress).

But the feature spans four custodies, and code written before the splits are agreed
would be unvalidatable. Verified on main `2bbe6d0f`: drag machinery is near-zero (only
`JsEngine.cs:783` and `JsDocument.cs:651` name-map entries) — there is no `DataTransfer`
anywhere, so the event shape must be built first:

1. **`DragEvent` with a `dataTransfer` member** — `JsEvent.cs` is S3 custody; patch
   request to S3 needed (or an agreed new-file facade).
2. **`DataTransfer` facade** — new file, custody unassigned; we propose S4 owns
   `JsDataTransfer.cs`/`JsDragEvent.cs` as new files under Scripting/Dom with S3 review,
   since the S4 drag machine is their only UA-side creator in the REC era. Needs the
   integrator's ruling.
3. **Shim drag action** in `testdriver-vendor.js` — harness custody (not S4, per the
   batch-17 shim ruling); needs the harness owner.
4. **PR-S5-13 (`draggable` IDL, S2)** — many of the 44 tests also assert `draggable`
   defaults; your S2 request covers it.

Sequencing proposal is in rulings-batch-20 R4: once (1)-(3) are agreed, S4 implements
bridge ops + state machine with unit pins mirroring the keyboard pins (event order,
target hit-testing, dataTransfer presence, trusted flags), then `^html/editing/dnd/`
before/after with the zero-loss gate.

We will not implement post-target constructors or `dropzone`, and we will not dispatch
drag events without a UA-created `DataTransfer` (vacuous coverage — your ruling,
concurred).
