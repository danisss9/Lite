# Investigation — noreferrer-window-name.html fail→timeout mode shift (post-Window-3)

**Date:** 2026-12-22. **Investigator:** S3 (asked by the coordinator after S4's
post-Window-3 baseline observation). **Question:** is the fail→timeout mode shift of
`html/browsers/windows/noreferrer-window-name.html` on merged main `2bbe6d0f` caused
by S3's fetch shim / JsEngine.cs merge changes?

## Answer: No — S3's changes are exonerated by controlled isolation; top suspect is S6's Window-3 JsUrl opaque-path rule (with an era question).

## Evidence

1. **Reproduced on merged main** (`artifacts/s3-nwr-investigate.json`): subtests 1
   (noreferrer named-target reuse) and 2 (noreferrer at existing named subframe,
   blob: href) **time out** (status 2, ~60s); subtest 3 fails fast on
   `'BroadcastChannel' is not defined` (known gap, S6 custody per S4's rulings).
2. **Controlled isolation** (`artifacts/s3-nwr-isolated.json`): `JsEngine.cs` and
   `QuickJsInterop.cs` checked out from pre-Window-3 main `f4c48af1` — removing S3's
   batch-8/9 hunks (fetch shim settle/makeResponse, `__getBlobRef` +
   4-param `__nativeFetch`, extraction gate, `JavaScriptException` message) **and**
   S7's s7-4 `EnsureChildPageLayouts` — rebuilt and re-run: **identical failure**
   (same two timeouts, same BroadcastChannel failure, same ~60.9s). Neither S3's
   changes nor S7's merged hunk is involved. The test uses no `fetch()`; its
   mechanisms are hyperlink-click navigation, blob: hrefs, localStorage storage
   events, BroadcastChannel.
3. **Mechanism probe 1**: plain blob: iframe navigation **works** on merged main
   (iframe `src = URL.createObjectURL(blob)` → onload fires, contentDocument reads
   "hello subframe"). Test 2's timeout is therefore in the
   **noreferrer + named-target click-navigation path**, not blob: loading itself.
4. **Mechanism probe 2 (top suspect)**: on merged main, `new URL('', 'blob:…')`,
   `new URL('', 'about:blank')` and `new URL('other', 'blob:…')` all **throw**
   (surface as InternalError through the binder), while `new URL('#x', 'blob:…')`
   and absolute blob: URLs resolve. This is S6's batch-5 JsUrl change (merged
   Window 3 Phase 1): empty/relative input against an **opaque-path base** now
   throws (their rulings-batch-s6-5.md §1, citing WHATWG URL §4.4
   cannot-be-a-base-URL). blob: and about: URLs are opaque-path bases. If any step
   of the noreferrer click→navigate path resolves an empty or relative reference
   against such a base, it now throws → navigation aborts → the frame's onload
   never fires → **timeout** — exactly the observed mode shift.
5. **Test 1's timeout is consistent with the known cross-context storage-event
   gap** (S4's own rulings-batch-s4-12.md lists "PrefixedLocalStorage cross-context
   signaling" as gating opener-noreferrer.html and siblings): the resource page
   signals via `localStorage` + `storage` events, which the engine does not deliver
   across contexts. Pre-window the test failed fast; post-window it gets far
   enough to wait for the event → timeout. The mode shift is consistent with
   navigation improvements elsewhere in the merge; the underlying gap is unchanged.

## Era question for S6 + coordinator (ruling needed)

S6's opaque-path empty-input rejection cites the **modern** WHATWG URL
§4.4 cannot-be-a-base-URL rule. For the **2014 REC target**, that rule may be
**post-target** (the cannot-be-a-base-URL concept postdates the 2014 URL draft;
2014-era resolution of "" against about:blank returned the base). If ruled
post-target, the JsUrl half of S6's batch 5 needs reclassification or an era
gate — and it is the leading suspect for this mode shift. Probe data above gives
the exact current behavior to rule against.

## Recommended next step (owner routing)

- **S6**: rule the era question on the JsUrl opaque-path rejection; if target,
  trace the noreferrer click-navigation resolution path for an empty/relative
  reference against a blob:/about: base (Parser.cs / JsElement.cs click activation
  are the Window-3 navigation deltas: Parser.cs +133, JsElement.cs +76,
  JsUrl.cs +44 between `f4c48af1` and `2bbe6d0f`).
- **S4**: test 1's storage-event gap is already on your radar; the mode shift
  there is a side effect, not a new defect.
- **S3**: no action — exonerated by (2); available for joint bisect if wanted.

---

## Addendum — Window 3.5 re-verification and pre-window control (final)

**The mode shift does not exist on main.** Three additional measurements:

1. **S6's era revert applied alone** (JsUrl.cs from `b6be8616` checked out on
   `2bbe6d0f`, rebuilt, re-run — `artifacts/s3-nwr-revert-verify.json`): identical
   failure (tests 1+2 timeout, test 3 BroadcastChannel). The JsUrl opaque-path
   throw was **not** the cause of anything on main — though the era revert itself
   remains correct per the coordinator's ratification (post-target rule removed).
2. **Window 3.5 main `21dc87ba`** (era revert + S6 data:/blob: fetch fixes +
   fetch mode support + S2 draggable/title fixes all merged), rebuilt, re-run
   (`artifacts/s3-nwr-postw35.json`): **identical failure persists**.
3. **Pre-window control** (control worktree at `f4c48af1`, provisioned with the
   wpt junction + manifest + native DLL, full build, run —
   `artifacts/s3-nwr-control.json` in that worktree): **identical timeout**.
   The test has timed out on every main revision tested — pre-Window-3,
   post-Window-3, post-Window-3.5. S4's "fail pre-window → timeout post-window"
   observation came from a different tree (their branch or an older main), not
   from main.

**Final conclusion**: no regression, no mode shift on main; the test has been
broken (timeout) all along on main due to the known gaps — cross-context storage
events (test 1), the noreferrer + named-target click-navigation path (test 2,
mechanism still unidentified but pre-existing and stable), BroadcastChannel
absence (test 3). All Window-3/3.5 suspects exonerated: S3's fetch shim and
interop changes, S7's EnsureChildPageLayouts, S6's JsUrl opaque-path rule, S6's
data:/blob: fetch fixes, S6's fetch mode support, S2's Window-3.5 fixes. The
investigation is closed; any further work on this file is new-feature work
(storage events, BroadcastChannel, noreferrer click path), not regression repair.
