# Rulings — Batch 19 (S4): joint session history for frames — evidence, architecture, custody map

Date: 2026-12-22 (post-Integration Window 3, main `2bbe6d0f`)
Agent: S4 (Window, navigation & history)
Scope: the approved queue item "joint session history for frames". This batch is an
evidence + architecture ruling with patch requests — **no engine code changed**, because
the evidence shows the feature is blocked on wiring points outside S4 custody (R3/R4).
Ruling written before any fix, per §4.6.

---

## Evidence (before-state)

Partial cluster run `^html/browsers/history/` on the pre-window branch, stopped at the
Window 3 schedule (90 of ~190 entries completed; log:
`Lite.Conformance/artifacts/s4-b19-before-history.log`, 19 pass / 71 fail):

- `the-history-interface` pushState/replaceState family **largely passes** today
  (006, 007, 011, 012, combination_history_001-003, history_pushstate(+nooptionalparam),
  history_replacestate(+nooptionalparam), history_state, pushstate-replacestate-empty-string/*)
  — the 9-November history package works for the top-level context.
- `joint-session-history/joint-session-history-iframe-state.html` **PASSES today**;
  `joint-session-history-remove-iframe.html` **PASSES today**.
- `joint-session-history/joint-session-history-only-fully-active.html` **FAILS by
  timeout** (the poll never observes `data-child-loaded`).

Current architecture (verified on main `2bbe6d0f`):

- `BrowserWindow.cs:1072` owns one `SessionHistory` for the **top-level** context, passed
  via `Parser.TraversePage(..., _sessionHistory)` → `ParseOpenedDocument(sessionHistory)` →
  `Parser.cs:1151 sessionHistory?.AdoptFor(jsEngine, address)`.
- **Child frames get no shared history**: `ParseChildPage` (Parser.cs:1326) has no
  sessionHistory parameter and its call sites (:627/:632/:637/:2095) pass only
  parentEngine/frameNode — each child engine keeps the **private** `SessionHistory` its
  `JsHistory` constructor created (JsHistory.cs:22-23, seeded with the child URL).
- `SessionHistory` (S4 custody) is a flat `List<Entry>` with a single `_index`;
  `Entry = { Url, State, SameDocument, Owner }` — one document state per entry, no
  per-context dimension.

## Rulings

**R1 — architecture: joint history requires per-context document states inside each
entry.** Proof by regression analysis: `joint-session-history-iframe-state.html` passes
today *because* the lists are isolated (parent pushState → parent.state = initialState;
child pushState → child.state = newState, parent.state unchanged). A naive "share one
list" change (single index + single state per entry) makes the parent's
`history.state` read the child's pushed entry — **regressing a currently-passing
test**. The spec model (HTML §7.2 joint session history): one joint list, one joint
index; each entry maps *browsing context → document state* (url, state object, owner
engine); `history.state`/`history.length` read through the reading context's key;
pushState copies the other contexts' states forward into the new entry; traversal moves
the joint index and navigates **every** context to its document state in the target
entry. Ruling: `target` behavior, but the increment must be the per-context model, not
a shared flat list.

**R2 — the only-fully-active failure is dominated by missing frame link navigation, not
history.** The test chain requires link-click navigation inside a frame
(`child1.html`'s `link.click()` → `child2.html` sets `data-child-loaded` via
`window.frameElement`). Child engines have **no `OnNavigate` subscriber** (grep: only
BrowserWindow.cs:134/178/1221 top-level and JsWindow.cs:340/392 auxiliary subscribe);
`JsElement` link activation (JsElement.cs:2073/2083) calls the *child* engine's
`RequestNavigation`, which enqueues a macrotask that no-ops. `window.frameElement`
itself exists (JsEngine.SetParentContext, JsEngine.cs:2071). Ruling: `engine` gap,
separable from history — frame-targeted navigation infrastructure.

**R3 — custody map: joint history cannot be completed within S4 custody alone.**
Child-engine creation/adoption/wiring lives in `Parser.cs` (S1: `ParseChildPage`
signature, `SetParentContext` call sites :510/:1169/:1306) and `JsEngine.cs` (S3:
`SetParentContext`, `AdoptSessionHistoryRaw`). S4-custody pieces that are ready or
offered: the per-context `Entry` model in `SessionHistory.cs` (additive — top-level
behavior unchanged when no context keys are in use), the `JsHistory` facade reads, and
`JsWindow.NavigateFrame` (JsWindow.cs:398+, already re-parses a frame context through
the child-page pipeline for window.open targets) generalizable as the child-`OnNavigate`
handler.

**R4 — patch requests filed** (see `patches/s4-b19-s1-s3-frame-navigation-wiring.md`
and `patches/s4-b19-s1-s3-joint-history-adoption.md`):
- **PR-S4-19a → S1/S3**: subscribe child-frame engines' `OnNavigate` to a
  frame-navigation handler (S4 offers the generalized `NavigateFrame`). Unblocks frame
  link navigation — the only-fully-active chain and the frame-document-identity queue
  item both depend on it.
- **PR-S4-19b → S1/S3**: child parses adopt the unit's joint `SessionHistory` with a
  context key (`ParseChildPage` gains a sessionHistory + contextKey path). S4 implements
  the per-context `Entry` model on our side once the wiring lands.

**R5 — sequencing**: 19a (frame navigation wiring) first, then 19b (joint adoption) +
the S4 per-context model, then traversal-across-contexts. Re-run `^html/browsers/history/`
after each step with the zero-loss gate against the post-Window-3 baseline
(`s4-w3-*.json`). No S4 engine code lands before the wiring it depends on — code
written now would be speculative and unvalidatable.

## Post-Window-3 baseline (this batch's zero-loss reference)

Re-based on main `2bbe6d0f` (fast-forward; my branch merged clean as `ab766746`).
Build 0 errors; units TestDriverTests 9/9 on merged main. Cluster baselines re-run
(`s4-w3-*.json`), all vs the pre-window after-states:

| Cluster | Pre-window | On main `2bbe6d0f` | Flips |
|---|---|---|---|
| canary | 155/155 | 154/154 | 0 — the list itself dropped one test S5 reclassified post-target in Window 3 (`dnd/crashtests/DataTransfer-getData-RefCell-already-borrowed.html`); all 154 remaining pass |
| open-close | 9/33 | 9/33 | 0 |
| windows | 3/58 | 3/58 | 0 pass losses; one fail→timeout observation (`noreferrer-window-name.html`, already failing pre-window — flagged for S3's Phase-3 navigation changes) |
| focus | 15/55 | **18/55** | +3, 0 regressions: `focus-01`/`focus-02` (S2 actioned the batch-17 patch request — document-level `on*` handlers — composing with S4's keypress dispatch) and `focus-tabindex-default-value` (S2 actioned PR-S5-8 with the routed line reference) |
| url | 4/38 | **8/38** | +4 whole tests, 0 regressions: `a-element(.xhtml)?include=javascript/mailto` now fully pass; subtest failures in `include=file` 88→57 and `exclude` 410→319 — **the S4 BaseUrl half (22204ed4) + S2 href-setter half compose on main**, confirming the Window 3 headline from the S4 side |

Zero losses attributable to S4 across every cluster.
