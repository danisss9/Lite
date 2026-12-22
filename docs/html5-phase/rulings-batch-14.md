# Rulings — batch 14 (S4: PR-S2-2a window.captureEvents/releaseEvents)

Date: 2026-12-22 (program clock). Agent: **S4 Window & navigation**.
Branch: `vibe/you-are-s4-window-navigation-history` (batch 13 head `7e895201`).
Scope: one patch request from S2 — `docs/html5-phase/patches/s2-b2-requests.md`
PR-S2-2a (S2 worktree `createelementns-xml-matrix`).

## Ruling (co-signed before code)

**target** (S2's ruling, co-signed): HTML 5.0 REC §11.3.1 lists
`window.captureEvents()`/`window.releaseEvents()` as required no-op obsolete methods.
`html/obsolete/requirements-for-implementations/other-elements-attributes-and-apis/nothing.html`
asserts `window.captureEvents() === undefined` and `window.releaseEvents() === undefined`
(2 subtests, both "not a function" on batch-13 head). **engine** gap, S4 custody
(`JsWindow.cs`) — no reclassification, no manifest edit.

Design ruling: the window surface is `globalThis` (`window === globalThis`), so JsWindow
methods are reachable as `window.*` only through an explicit global registration. The
JsWindow constructor already self-registers `close`/`closed`/`opener` the same way
(batch 12); `captureEvents`/`releaseEvents` register alongside them as
`Action<JsValue?>` no-ops delegating to the public C# methods (argument ignored,
returns undefined; tolerates 0 or 1 args — the only WPT caller, nothing.html, uses 0).
No JsEngine.cs edit needed, so no patch request to S3.

## Verification

- Unit pin `WindowObsoleteApiTests.Window_CaptureEventsReleaseEventsAreNoOpsReturningUndefined`
  (exist, `=== undefined`, arg ignored, `typeof === 'function'`): PASS.
- Neighbor units re-run: WindowOpen 22/22 (constructor change is additive).
- WPT slice `^html/obsolete/.../nothing` (report `artifacts/s4-b14-nothing.json`):
  **window.captureEvents status=0, window.releaseEvents status=0** — both flip.
  The 3 `document.*` subtests still fail "not a function" on this branch: the
  document-level no-ops are S2's custody and land on S2's branch, not S4 HEAD;
  all 5 subtests pass once both halves integrate (integration-window matter, flagged
  to the integrator).
- Baseline check selected no reviewed passing paths for this prefix (nothing.html was
  not in `B-pass.txt`); no losses possible on this slice. Canary not re-run for a
  two-global additive change confined to engine construction; the WindowOpen unit
  group (22/22) covers the construction path.
