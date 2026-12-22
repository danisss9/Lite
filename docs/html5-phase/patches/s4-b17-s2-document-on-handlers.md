# Patch Request — S4 to S2: document-level `on*` event-handler IDL properties (GlobalEventHandlers on JsDocument)

Date: 2026-12-22
From: S4 (Window, navigation & history)
Custody: `Lite/Scripting/Dom/JsDocument.cs` (S2). Found during S4 batch 17 (focus cluster
review); blocks focus-01.html and any test that assigns `document.on<Event> = fn`.

## Problem

`document.onkeydown = fn` (and any other `document.on*`) silently does nothing: JsDocument
exposes no `on*` IDL properties, so the assignment creates a plain JS property that the
event dispatch never invokes.

## Evidence (batch-17 tree)

- WPT `html/interaction/focus/focus-01.html` assigns `document.onkeydown`,
  `document.onkeypress`, `document.onkeyup` and then `test_driver.send_keys(input, "a")`.
  All three subtests fail — keydown times out (60s), keypress/keyup never run — because
  the handlers never fire. S4's keyboard path itself is verified working (unit pins:
  keydown/keypress/keyup dispatch to the focused element with correct
  key/keyCode/charCode/modifiers; Tab and Shift+Tab move focus; preventDefault gates the
  default action), so the residual is the document-level handler surface, not key dispatch.
- `on*` IDL properties exist ONLY on JsElement (`JsElement.cs:3821-3832` and following,
  via `GetOnProperty`/`SetOnProperty`, JsElement.cs:3880-3883+). `SetOnProperty` stores the
  handler in `Node.OnProperties` and registers it as an event listener on the node, so
  element-level `el.onclick = fn` works through the normal listener path.
- `JsDocument.cs` has no `on*` properties at all (grep: no `onload`, `onkeydown`,
  `GetOnProperty` in the file).
- The dispatch machinery already propagates to the document and window
  (`EventDispatcher.cs` — WalkToRoot/pathDocument/window bubble, :80, :117-129), and
  inline `on<Event>` content attributes are honored (EventDispatcher.cs:252). What is
  missing is only the JsDocument facade surface that registers assigned handlers as
  listeners on the document node.

## Requested change

Expose the GlobalEventHandlers `on*` IDL properties on JsDocument (at minimum the focus /
keyboard / mouse set: onfocus, onblur, onkeydown, onkeypress, onkeyup, onclick,
onmousedown, onmouseup, onload, onerror…) using the same mechanism as JsElement's
`GetOnProperty`/`SetOnProperty` — storing into the document node's `OnProperties` and
registering as listeners so the existing propagation path invokes them with the correct
`this` (the document) and event target.

## Note

`window.on*` already works (win.onload machinery from batch 15); this request is only the
document facade half. Happy to review the dispatch-side invocation if you want a second
pair of eyes — the propagation path itself is shared code, not S2-only.
