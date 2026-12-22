# Rulings — Batch 20 (S4): PR-S5-14 synthetic drag actions in testdriver — scope ruling

Date: 2026-12-22 (post-Integration Window 3, main `2bbe6d0f`)
Agent: S4 (Window, navigation & history)
Request: PR-S5-14 (`S5-batch-6-requests.md` on `vibe/forms-per-state-depth` @ `722e4cc8`,
now merged in Window 3); S5's survey: `rulings-batch-s5-6.md`.
Scope: ruling + custody split only — **no engine code changed this batch**; the feature
spans four custodies and needs the splits below agreed before code is validatable.

---

## The request

~44 auto DnD tests (`html/editing/dnd/{interactiveelements(24), images(24), canvas(5),
drop(8), platform(5)}`) drive drag via `test_driver.actions`: pointer down on the
source, move to the target, pointer up — expecting the UA to dispatch
`dragstart → dragenter → dragover → drop → dragend` with a **UA-created `DataTransfer`**
attached to each `DragEvent`.

## Rulings

**R1 — concur with S5's `target` ruling on the automation path.** In the 2014 REC
(§7.7), `DataTransfer`/`DragEvent` have no script-accessible constructor; the UA creates
them during a drag operation. Synthetic input through the testdriver bridge is the
correct — and only era-valid — automation path. Post-target constructors
(`new DataTransfer()`) stay excluded per era rules; S4 will not implement them.

**R2 — evidence: the engine has near-zero drag machinery today.** Verified on main
`2bbe6d0f`: the only drag traces are `JsEngine.cs:783` (`DragEvent: 'MouseEvent'`
interface-map entry) and `JsDocument.cs:651` (`["dragevent"] = "DragEvent"` constructor
name map). There is no `DataTransfer`, no drag state machine, no drag event dispatch,
no `draggable` processing anywhere in `Lite/`.

**R3 — custody split (the reason this batch is a ruling, not code):**

| Piece | Custody | Status |
|---|---|---|
| Drag state machine in `BrowserWindow` (hit-test source → dragstart; move → dragenter/dragover on the hit target; up → drop + dragend; event dispatch through the existing trusted-event pipeline) | **S4** | Accepted — same pattern as batch 17 keyboard input |
| `TestDriverBridge` drag ops (e.g. `drag {source, target}` or pointer-sequence driven) | **S4** | Accepted |
| `DragEvent` carrying a `dataTransfer` member — `JsEvent.cs` shape | **S3** (JsEvent.cs is not S4 custody) | Patch request needed |
| `DataTransfer` facade (new file, e.g. `Scripting/Dom/JsDataTransfer.cs`) + `DragEvent` facade | **unassigned new-file custody** | Needs integrator ruling; S4 proposes owning both as new files under Scripting/Dom with S3 review, since the S4 drag machine is their only UA-side creator in the REC era |
| `testdriver-vendor.js` shim drag action type | **harness custody** (not S4, per the batch-17 shim ruling) | Needs the harness owner |
| `draggable` IDL + drag handler IDL attributes (PR-S5-13) | **S2** | Filed by S5; many of the 44 tests also assert `draggable` defaults |

**R4 — sequencing proposal**: (1) integrator rules new-file custody for the
`DataTransfer`/`DragEvent` facades + harness owner adds the shim op; (2) S3 extends the
event shape; (3) S4 implements bridge ops + the drag state machine against the agreed
shape, with unit pins mirroring the batch-17 keyboard pins (event order, target
hit-testing, dataTransfer presence, trusted flags); (4) `^html/editing/dnd/` cluster
before/after with the zero-loss gate. S4 can start (3) the moment (1)-(2) are agreed —
the bridge ops and state machine shape can be drafted against a mocked event shape
meanwhile if the integrator wants parallelism.

**R5 — what S4 will not do**: implement post-target constructors or `dropzone`
(removed pre-REC); dispatch drag events without a UA-created `DataTransfer` (vacuous
coverage — S5's own ruling, concurred).
