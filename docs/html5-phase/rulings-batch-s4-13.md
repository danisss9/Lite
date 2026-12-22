# Rulings — batch 13 (S4: §4.1 step-3 verification of S3 batch 4 + P-S4-2 S4 half)

Date: 2026-12-22 (program clock). Agent: **S4 Window & navigation** (derives from lane B).
Branch: `vibe/you-are-s4-window-navigation-history`, cut from `main` at `290630a5`.
Scope: verification of S3's commit `7006d251` (branch `vibe/you-are-s3-script-engine-events`;
applies P-S4-1 auxiliary pumping, P-S4-2 proxy set trap, PR-S5-1 Option constructor,
PR-S5-3 Engine.CreateDate) against S4's batch-12 tree, plus the S4-custody half of
P-S4-2 (`JsWindowProxy.TrySetMember`) and one regression fix in S4 custody.

Verification tree: worktree `s4-verify-s3-batch4` = S4 HEAD (`22de2e65`) + cherry-pick of
`7006d251` (conflict in `JsEngine.cs` resolved keeping only the Option-constructor hunk;
S3's earlier Image-constructor hunk excluded to keep the delta attributable; 
`AuxiliaryBrowsingContexts.cs` dropped by git as byte-identical). Reports:
`Lite.Conformance/artifacts/s4-verify-*.json` in that worktree.

## 1. Rulings (before/with code)

### R1 — P-S4-2 S4 half: event-handler sets through a WindowProxy (engine, S4 custody)

`win.onload = fn` from another realm must land on the **target** window's own `on{type}`
global — that is what the window's dispatch reads at event time
(`JsWindow.InvokeWindowOnProperty` → `GetValue("on"+type)` → `Invoke`) — not become an
expando on the accessing realm's wrapper. Ruling: **engine** defect, split by custody:
S3's interop half (interface default + proxy `set` trap) landed in `7006d251`; the S4 half
is `JsWindowProxy.TrySetMember`, implemented in this batch:

- only `on*` names route to the target; any other name returns false → wrapper-expando
  fallback (declared members keep the Reflect.set/CLR path, nothing already working
  changes shape);
- cross-origin targets keep the fallback (HTML §6.1 cross-origin member list has no event
  handlers);
- a third realm holding a shared proxy keeps the fallback (the value lives in the
  accessing realm; only the source engine can marshal it) — guard:
  `requesting.Handle == _source.RawEngine.Realm.Handle`;
- same-engine proxies set directly (preserves `win.onload === fn` identity);
- functions marshal via the existing `MarshalAcrossRealms` cross-realm host-callable
  pattern (same ownership: the target-realm wrapper captures the source-realm function,
  so the cloned native value stays alive while the target global holds it);
- null/undefined clear the handler (marshal copies by value; dispatch's
  `IsCallable` gate then reads null).

Pinned by `WindowOpenTests.Proxy_TrySetMemberRoutesOnloadToTargetGlobal` (direct call,
tree-agnostic) and — in the verification tree only —
`WindowOpenTests.Proxy_OnloadSetThroughProxyFiresInTarget` (JS-level through the real set
trap; **activates at integration**, on a tree without the interop half the set stays an
expando and that test fails by design).

### R2 — REGRESSION found by the verification: P-S4-1 activates a latent named-lookup bug (engine, S4 custody)

Measured on the combined tree before any S4 fix:
`WindowOpenTests.Open_NoopenerReturnsNullAndSeversOpener` failed
(`Expected "false|true" but got "false|false"`; passes on clean batch-12 HEAD, fails with
only S3's cherry-pick applied, i.e. with S4's `TrySetMember` reverted too).

Root cause: P-S4-1 makes `JsEngine.NestedEngines()` yield the group's auxiliary engines.
`AuxiliaryBrowsingContexts.FindByName`'s subtree walks (`SelfAndNested`) therefore reach
auxiliary records **without** passing through the explicit auxiliary loop that carries the
`record.Closed || record.Severed` skip — a noopener-severed context stays findable by name
and gets reused instead of opening a fresh context (HTML §5.2 "familiar to").

Ruling: **engine** defect in S4's custody file, *latent* on batch-12 HEAD (where
`NestedEngines` never yields auxiliaries) and *activated* by S3's patch. Fix in this
batch: an `IsFamiliar(candidate)` gate (`RecordFor(candidate)` is null, or neither Closed
nor Severed) applied on **every** candidate path in `FindByName`. On batch-12 HEAD the
gate is a no-op (subtree walks never reach aux records); it only changes behavior once
P-S4-1 is integrated — which is exactly where the bug lived.

**Integration note:** S3 carries a verbatim copy of `AuxiliaryBrowsingContexts.cs`
("S4 remains its owner; re-sync before integration"). This batch edits that file —
S3's copy must be re-synced from S4 HEAD before the integration window.

### R3 — win.onload timing is NOT fixed by P-S4-1 + P-S4-2 (engine; deferred with proposal)

The integrator's check-in expected `creating_browsing_context_test_01` subtest 1 to flip
once P-S4-1/P-S4-2 landed. Measured on the combined tree: it does **not** flip —
`first argument: absolute url` still times out (60 s long timeout), 2/4 subtests as in
batch 12. Probe evidence (unit-level, combined tree): immediately after
`window.open('about:blank', …)` returns, the auxiliary engine already reads
`document.readyState === "complete"` — the initial load dispatches **synchronously inside
`Parser.ParseChildPage`** (`Parser.cs` `FinishLoad` → `jsEngine.DispatchLoad()`, reached
in-line through `RunDeferredScripts`'s synchronous `completed()`), i.e. before the
opener's next statement can set `win.onload`. P-S4-1 drains queues that are already empty;
P-S4-2 routes a handler nobody invokes yet. Batch 12's design ruling §2 recorded the
synchronous-load consequence and assumed the pumping patch would cure it — this
verification corrects that assumption.

Ruling: **engine** defect (navigation/load must be a task, per HTML §5.2/§8.1 — a browser
fires the auxiliary window's load after the opener's current script finishes). Proposed
fix, **deferred to a follow-up batch pending integrator sequencing** because it changes
when `location.href`/content update for real-URL opens (whole-family behavior change,
needs the §4.6 co-sign and a full baseline run): keep the initial about:blank creation
synchronous in `JsWindow.CreateAuxiliary`, but queue the URL navigation
(`Parser.ParseChildPage(resolvedUrl, …)`) as a macrotask on the auxiliary engine
(drained via P-S4-1), and likewise defer `NavigateAux`'s re-parse. All in S4 custody
(`JsWindow.cs`); no Parser.cs edit required. Expected effect: subtest 1 flips; risk:
tests asserting `w.location.href === url` synchronously after `open(url)` would then see
`about:blank` first — must be checked against the baseline before landing.

## 2. Verification evidence (combined tree = S4 batch 12 + S3 batch 4 + this batch)

Units (`--framework net10.0`):

| Group | Result |
| --- | --- |
| `WindowOpen*` (incl. 2 new P-S4-2 pins) | 23/23 |
| `Html5BatchS3InteropPatchTests` (S3's 8 pins) | 8/8 |
| `SandboxTests` | 8/8 |
| S4 HEAD alone (this batch's port) | WindowOpen 22/22, Sandbox 8/8 |

Conformance (WPT pin `4fea7806`, reports in the verification worktree):

| Run | Result |
| --- | --- |
| `^html/browsers/the-window-object/open-close/` (33 tests) | 8 pass / 25 fail, **0 baseline losses** vs `B-pass.txt` |
| `^html/browsers/windows/` (58 tests) | 3 pass / 55 fail, **0 baseline losses** |
| Canary `@canary.txt` (all-lane stratified sample) | **155/155 pass — outcome-identical to both batch-12 post-fix canary reports (0 transitions)** |
| `^html/browsers/the-window-object/window-open` slice | `window-open-invalid-url.html` PASS (batch-12 flip holds); rest as batch 12 |

Transitions vs batch-12 post-fix (`s4-main-after-*`), paths run in both:

- **New passes (wins):** `open-features-negative-innerwidth-innerheight`,
  `open-features-negative-screenx-screeny`, `open-features-negative-top-left`,
  `open-features-negative-width-height` (timeout → pass), `open_initial_size`
  (fail → pass), `choose-_self-001` (fail → pass). Attributed to P-S4-1 pumping
  (tests waiting on auxiliary task queues now complete).
- **No pass → fail losses.** Two non-passing shape changes recorded, not chased:
  `open-features-non-integer-*` (8 files, timeout → fail — the drain lets them finish and
  reveal the unimplemented geometry assertions) and `noreferrer-window-name`
  (fail → timeout).
- **Expected flip that did NOT materialize:** `creating_browsing_context_test_01`
  subtest 1 (see R3); `close-method.window.js` still times out (both subtests wait on
  close-task semantics beyond this batch).

## 3. Batch contents (S4 HEAD)

- `Lite/Scripting/Dom/JsWindowProxy.cs` — `TrySetMember` (R1; dormant until the interop
  half integrates — on S4 HEAD nothing calls it, zero behavior change).
- `Lite/Scripting/Dom/AuxiliaryBrowsingContexts.cs` — `IsFamiliar` gate in `FindByName`
  (R2; no-op on S4 HEAD, required once P-S4-1 integrates).
- `Lite.Tests/WindowOpenTests.cs` — `Proxy_TrySetMemberRoutesOnloadToTargetGlobal`
  (tree-agnostic direct pin). The JS-level pin stays in the verification tree and is
  listed here so it lands at integration.
- This record + `lanes/B.md` S4 section update.

## 4. Answers to the integrator's check-in

1. P-S4-1 (aux pumping): **verified working** — S3's
   `NestedEngines_YieldsAuxiliaryEnginesFromTopLevelOnly` pin passes; aux queues drain;
   new WPT passes listed above. One activation regression found and fixed on the S4 side
   (R2) — re-sync needed.
2. P-S4-2 (proxy set trap): **verified working end-to-end** with the S4 half implemented
   (R1) — `w.onload = fn` through the proxy now reaches the target's own `onload` global
   and fires at the target's dispatch (unit pins, both levels).
3. win.onload **timing**: **not addressed** by either patch — root cause is the
   synchronous in-parse load dispatch (R3); proposal recorded, awaiting sequencing.
4. P-S4-3 remains with S3 (design); not waited on.
