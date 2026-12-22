# Patch Requests — S5 Batch 5

Date: 2026-12-22
From: S5 (Forms, Editing & Interaction)

---

## PR-S5-8: tabIndex IDL default value (JsElement.cs — S2 custody)

**File**: `Lite/Scripting/Dom/JsElement.cs`
**Region**: Global HTMLElement IDL surface

### Problem

The `tabIndex` IDL attribute does not return the correct default value for elements
that are focusable by default. Per 2014 REC §7.4.2:

- Elements that are **not** focusable and have no `tabindex` content attribute → `tabIndex` returns `-1`
- Elements that **are** focusable by default (e.g., `<a href>`, `<input>`, `<button>`, `<select>`, `<textarea>`) and have no `tabindex` content attribute → `tabIndex` returns `0`
- Elements with `tabindex="N"` → `tabIndex` returns `N` (parsed as integer)

### Evidence

Focus cluster (44 cases in `html/interaction/focus/`) — many assert `element.tabIndex`
default values. Currently returns `0` for all elements or is not implemented.

### Expected behavior

```csharp
// Getter:
// 1. If tabindex content attribute present → parse as integer, return (default 0 if parse fails)
// 2. If element is focusable by default → return 0
// 3. Otherwise → return -1

// Setter: sets the tabindex content attribute to the string value
```

---

## PR-S5-9: document.hasFocus() / document.activeElement (JsDocument.cs — S2; BrowserWindow.cs — S4)

**Files**: `Lite/Scripting/Dom/JsDocument.cs` (S2), `Lite/BrowserWindow.cs` (S4)

### Problem

- `document.hasFocus()` is not implemented — returns undefined
- `document.activeElement` is not implemented or returns null always

Per 2014 REC §7.4.1: `document.activeElement` returns the element that currently has
focus within the document, or `document.body` if none. `document.hasFocus()` returns
whether the document or any element within it has focus.

### Split

- **S2 (JsDocument.cs)**: IDL binding for `hasFocus()` and `activeElement` getter
- **S4 (BrowserWindow.cs)**: Focus tracking state — which element (if any) currently
  has focus in the window

---

## PR-S5-10: testdriver keyboard input (S4 custody)

**File**: WPT testdriver implementation in the conformance harness

### Problem

Focus tests that use `test_driver.send_keys()` or similar keyboard simulation cannot
run because the testdriver keyboard input path is not implemented.

### Needed

- `test_driver.send_keys(element, keys)` — dispatch keydown/keypress/keyup to element
- Focus moves via Tab key simulation
