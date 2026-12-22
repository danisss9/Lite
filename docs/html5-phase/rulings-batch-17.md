# Rulings — Batch 17 (S4): S5 focus patch-request review + keyboard-input remainders

Date: 2026-12-22
Agent: S4 (Window, navigation & history)
Scope: review of PR-S5-8/9/10 (`docs/html5-phase/patches/S5-batch-5-requests.md`) and the
keyboard-input remainders they expose. Rulings written BEFORE the fixes, per §4.6.
Tree state: `f4c48af1` (post Integration Window 2), clean.

---

## PR-S5-8 — tabIndex IDL default value (JsElement.cs)

**Ruling: `engine` gap confirmed, but NOT S4 custody — routed to S2. No S4 edit.**

Evidence (verified on `f4c48af1`): `Lite/Scripting/Dom/JsElement.cs:2755-2759` —

```csharp
public int tabIndex
{
    get => int.TryParse(Node.Attributes.GetValueOrDefault("tabindex"), out var value) ? value : -1;
    set => setAttribute("tabindex", value.ToString(...));
}
```

The getter returns `-1` for every element without a `tabindex` content attribute, including
natively focusable ones (`<a href>`, `<input>`, `<button>`, `<select>`, `<textarea>`), where
HTML §7.4.2 requires `0`. S5's description is accurate. The file is S2's exclusive custody;
S4 does not edit it. Handed back to S5/S2 with the exact line reference so the fix is a
two-line change on their side (default-focusable set already exists in
`BrowserWindow.SequentialFocusOrder` if they want to share the definition — coordination
note, not a patch request).

## PR-S5-9 — document.hasFocus() / document.activeElement

**Ruling: activeElement half = `post-target` (already landed). hasFocus half = `engine` gap,
split S2 (IDL binding) / S4 (window-focus state). S4 half accepted for this batch.**

- `document.activeElement` **already exists**: `Lite/Scripting/Dom/JsDocument.cs:197-199`
  reads `JsEngine.For(_engine)?.DocumentState.ActiveElement`, wraps via `JsElement.For`,
  falls back to `body` — exactly the §7.4.1 behavior S5 asks for. The focus machinery behind
  it is also landed: `BrowserWindow.FocusNode` (blur/focusout/focus/focusin +
  PseudoClassState.SetFocus), `JsElement.focus()`/`blur()` (JsElement.cs:2764/2782),
  `DocumentState.ActiveElement`. No action.
- `document.hasFocus()` **genuinely missing**: no `hasFocus` anywhere in JsDocument.cs;
  the only focus query in the engine is the CSS `:focus` cascade. S5's split is right:
  the IDL binding lives in JsDocument.cs (S2), the state it reads lives in S4 custody.

**S4 half (this batch)**: `DocumentState.WindowFocused` — new internal property,
default `true`. Headless ruling: the conformance harness runs a single window that is
always focused, so the state defaults to focused; a host with real window-focus
settability (or a test) can set it. Semantics pinned for S2's binding:

- `hasFocus()` should read `State.WindowFocused`.
- Programmatic `element.focus()` must NOT set it — in real browsers, focus() on an
  unfocused window sets `activeElement` while `hasFocus()` stays false.

## PR-S5-10 — testdriver keyboard input

**Ruling: mostly `post-target` (already implemented); four genuine `engine` remainders in
S4 custody, all accepted for this batch.**

Verified already-landed (do not redo): `Lite.Conformance/overrides/resources/testdriver-vendor.js`
implements `send_keys(element, keys)` (focuses the element, then key down / char / key up per
character) and `action_sequence` (pointer, wheel and **key** sources); `TestDriverBridge.cs`
has the `key {kind,key}`, `char {ch}`, `wheel`, `click`, `pointer`, `refresh` ops;
`BrowserWindow.SendKey` dispatches keydown/keyup and already runs Tab traversal
(`MoveFocus`); the native path `OnKey` already honors Shift+Tab via passed modifiers.

Genuine remainders (all ruled `engine`, all in S4 custody):

1. **WebDriver PUA key codes unmapped.** WPT focus tests send special keys as WebDriver
   code points — `html/interaction/focus/` uses `"\uE004"` (Tab, 5 files) and `"\uE008"`
   (Shift, 2 files: `sequential-focus-navigation-starting-point.html`,
   `tab-table-caption.html`); the shim's ctrl/meta detection uses `"\uE009"` (Control),
   `"\uE03D"` (Meta), `"\uE051"`/`"\uE053"` (right Control/Meta). `ResolveVirtualKey`
   returns 0 for all of these → no Tab traversal, and key events carry the raw PUA string
   as `key` with `keyCode` 0. Fix: PUA→virtual-key table in `ResolveVirtualKey` (numbering
   confirmed against WPT usage: E004=Tab, E008=Shift, E009=Control, E03D=Meta), plus the
   missing `MapVirtualKey`/`MapVirtualKeyToCode` arms (Cancel, Clear, Help, Meta,
   Separator) so translated events carry correct `key`/`code`.
2. **No modifier state on the bridge path.** `SendKey` passes `default` modifiers and
   hardcodes `MoveFocus(backward: false)` — Shift+Tab via testdriver is impossible and
   modifier flags on subsequent key events are wrong. Fix: track held-modifier state in
   `SendKey` (Shift 0x10, Control 0x11, Alt 0x12, Meta 0x5B), pass it to
   `DispatchKeyEvent`, and run `MoveFocus(backward: shift)` for Tab. (The native `OnKey`
   path already receives modifiers per event; no change needed there.)
3. **`keypress` never dispatched.** No `keypress` anywhere in BrowserWindow.cs. UI Events
   §9.3.1 orders keydown → keypress → text input for character-producing keys. Fix:
   dispatch `keypress` (bubbles, cancelable, `charCode`/`keyCode`/`which` = character
   code; Enter = 13) in `DispatchKeyEvent` after keydown, covering both the native and
   bridge paths; a cancelled keypress also cancels the key's default action.
4. **PUA codes can arrive as text.** `send_keys("\uE004")` makes the shim emit a `char`
   op with code 0xE004; `OnChar` would insert a private-use character into the focused
   control. Fix (engine side, S4 custody): `OnChar` refuses the WebDriver key-code block
   U+E000–U+E05F — those are key codes, not text. Shim-side cleanup (not emitting a char
   op for PUA values) is noted to the shim owner; not S4 custody.

**Known limitation, deferred (ruled, not fixed now):** a cancelled `keypress` does not yet
suppress the *subsequent* text insertion, because the bridge delivers text as a separate
`char` op after the key events. Wiring that needs cross-op state; no focus-cluster test
depends on it today. Revisit if a test proves it needs it.

**Also noted, not actioned:** `DispatchKeyEvent` reads the ambient `JsEngine.Instance`
(pre-existing singleton-audit hazard in an S4-custody file — flagged for the singleton
audit, not changed in this batch); the shim's `send_keys` types modifier keys as
characters (harness shim custody).

---

## Verification plan (batch protocol §6)

- Before-state: post-Window-2 cluster runs in flight on `f4c48af1` binaries
  (`^html/browsers/the-window-object/open-close/`, `^html/browsers/windows/`, both with
  `--baseline B-pass.txt`) + a `^html/interaction/focus/` before-run on the same binaries.
- After-state: same filters + canary on the batch-17 build; enumerate every flip.
- Units: TestDriverTests (new keyboard pins) + WindowOpen + Dom neighbor suites.
- Zero losses vs the before-state; canary 155/155.

---

## Verification results (2026-12-22, batch-17 build)

**Post-Window-2 zero-loss confirmation (action item from Integration Window 2):**
open-close 9/33 and windows 3/58 on new main `f4c48af1` — outcome-identical to the
batch-15/16 after-states (0 flips both), canary 155/155. No merge regressions.

**Batch-17 after-runs vs before-state (all on the same filters):**

| Cluster | Before | After | Flips |
|---|---|---|---|
| `^html/interaction/focus/` | 12/55 pass | **15/55 pass** | +3 pass, **0 regressions** |
| `^html/browsers/the-window-object/open-close/` | 9/33 | 9/33 | 0 |
| `^html/browsers/windows/` | 3/58 | 3/58 | 0 |
| canary (155) | 155/155 | 155/155 | 0 |

The 3 improvements — `focus-tabindex-negative.html`, `focus-tabindex-positive.html`,
`focus-tabindex-zero.html` (all fail→pass) — send WebDriver `"\uE004"` (Tab) through
`test_driver.send_keys` and assert `keyCode == 9` plus focus movement; they flipped
exactly because of the PUA mapping + Tab default action. Baseline check: 11/11 in-scope
passing paths held (0 regressed, 0 missing); the 3 new passes are not yet in
`B-pass.txt` — flagged for the lane baseline update.

**Units:** TestDriverTests 8/8 (5 new pins: keypress order, PUA Tab focus move +
preventDefault gate, Shift+Tab backward + modifier flags, OnChar PUA refusal,
WindowFocused default), WindowOpen 26/26, DomTests 37/37. Build 0 errors.

**Residuals ruled out of S4 custody (patch requests filed):**
- `focus-01.html` still fails: it assigns `document.onkeydown/onkeypress/onkeyup`, and
  JsDocument exposes no `on*` IDL properties (only JsElement has them,
  JsElement.cs:3821-3832) — the handlers never fire. Filed to S2:
  `patches/s4-b17-s2-document-on-handlers.md`. S4's key dispatch itself is pinned by
  units; once S2 wires the document surface, keypress will reach those handlers.
- `document-level-apis.html` hasFocus subtests wait on S2's IDL binding to the new
  `DocumentState.WindowFocused`; its iframe-activeElement subtest is frame document
  identity (S4 queue item, next batch).
- `chrome-object-tab-focus-bug.html`: Tab now moves focus, but `<object>` is not in
  `IsSequentiallyFocusable` — ruled a separate focusability gap (S4 custody,
  `BrowserWindow.SequentialFocusOrder`), queued, not bundled into this batch.
