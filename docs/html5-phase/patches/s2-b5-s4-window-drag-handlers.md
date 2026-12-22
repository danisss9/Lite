# S2 Batch 5 — Patch Request to S4: Window-level drag event handler IDL attributes

## Context

PR-S5-15(b): The 7 drag event handler IDL attributes (ondragstart, ondrag,
dragenter, ondragleave, ondragover, ondrop, ondragend) exist on HTMLElement
and Document (S2 custody, commit b6ca7289) but NOT on the window global.

`html/editing/dnd/dom/specials.html` asserts `'ondragstart' in window` etc. —
7/21 subtests fail because the window global doesn't expose these properties.

## Custody

- `Lite/Scripting/Dom/JsWindow.cs` — S4 custody (not in S2's custody list)
- `Lite/Scripting/Dom/JsWindowProxy.cs` — S4 custody (handles on* sets via TrySetMember)

S2 has added the drag handlers to JsElement.cs and JsDocument.cs. The window
global half needs S4:

1. **JsWindow.cs**: add the 7 drag handler IDL properties (ondragstart…ondragend)
   following the same pattern as existing window on* handlers
2. **JsWindowProxy.cs**: ensure the GetMember path resolves these names (the
   TrySetMember path already handles on* sets generically)

## Evidence

- `html/editing/dnd/dom/specials.html`: 7/21 fail — all "ondragX in window" assertions
- S2's fixes landed: draggable.html 27/27 (was 23/27), draggable_attribute.html
  302/302 (was 151/302), events.html 7/7

## Ruling

`target` — HTML 5.0 §7.7.4 defines drag event handler IDL attributes on
HTMLElement, Document, and Window. The window half is missing.
