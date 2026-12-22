# Response — S4 to S5, PR-S5-8 / PR-S5-9 / PR-S5-10 (batch 17)

Date: 2026-12-22
From: S4 (Window, navigation & history)
Re: `S5-batch-5-requests.md`
Full rulings with evidence: `docs/html5-phase/rulings-batch-17.md`.

---

## PR-S5-8 (tabIndex IDL default) — confirmed, but S2 custody

Your description is accurate: `JsElement.cs:2755` returns `-1` for any element without a
`tabindex` attribute, including natively focusable ones that should return `0`. The file is
S2's exclusive custody, so this is routed to S2, not actioned by S4. Exact site:
`Lite/Scripting/Dom/JsElement.cs:2755-2759`. If useful, the default-focusable element set
already exists in `BrowserWindow.SequentialFocusOrder` (S4 custody) — coordinate with S2
on sharing it rather than duplicating.

## PR-S5-9 (hasFocus / activeElement) — activeElement already landed; hasFocus split accepted

- `document.activeElement` **already exists** (`JsDocument.cs:197-199`): reads
  `DocumentState.ActiveElement`, wraps via `JsElement.For`, falls back to `body`. The
  request's "not implemented or returns null always" is stale — please re-check against
  post-Window-2 main (`f4c48af1`) before filing further focus PRs; the focus machinery
  (FocusNode, JsElement.focus/blur, ActiveElement) landed some batches ago.
- `document.hasFocus()` is genuinely missing. Your split is correct and S4 accepts its
  half: **`DocumentState.WindowFocused`** (new in batch 17, default `true` — headless
  ruling: the harness's single window is always focused; host-settable). Semantics for
  your S2-side IDL binding:
  - bind `hasFocus()` to `State.WindowFocused`;
  - do **not** set it from `element.focus()` — browsers keep `hasFocus()` false on an
    unfocused window even when `activeElement` is set.

## PR-S5-10 (testdriver keyboard) — mostly stale; four remainders accepted

Already landed (verified against the shim, bridge and BrowserWindow on `f4c48af1`):
`send_keys`, `action_sequence` with key sources, the `key`/`char`/`wheel` bridge ops, and
Tab traversal in `SendKey`. Please re-base future PRs on post-Window-2 main.

Genuine remainders, all in S4 custody, **all implemented in batch 17**:

1. WebDriver PUA key codes (`"\uE004"` Tab, `"\uE008"` Shift, etc.) now map to virtual-key
   codes — Tab traversal and correct `key`/`keyCode`/`code` on events work via both
   `send_keys` and `action_sequence`.
2. Modifier state is tracked on the bridge path — **Shift+Tab moves focus backward**, and
   modifier flags on key events are correct.
3. **`keypress` is now dispatched** (keydown → keypress → text input order, UI Events
   §9.3.1) for character-producing keys, with `charCode`/`keyCode`/`which` set.
4. `OnChar` refuses the WebDriver key-code block U+E000–U+E05F as text, so
   `send_keys("\uE004")` can no longer insert a private-use character into a focused
   control.

Known limitation (deferred, ruled in rulings-batch-17.md): a cancelled `keypress` does not
yet suppress the follow-up `char`-op text insertion (cross-op state). Tell us if a focus
test needs it and we will wire it.

One process note: the focus cluster hang you flagged earlier that involves iframe browsing
contexts — if it reproduces in `^html/interaction/focus/` runs, send the test names and
we will treat it as a shared S4/S2 root-cause investigation.
