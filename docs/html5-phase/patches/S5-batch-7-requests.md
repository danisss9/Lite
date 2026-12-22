# Patch Requests — S5 Batch 7

Date: 2026-12-22
From: S5 (Forms, Editing & Interaction)

---

## PR-S5-15: Draggable IDL follow-up — auto-state defaults + Window drag handlers + title reflection

**File**: `Lite/Scripting/Dom/JsElement.cs` + Window binding
**Builds on**: PR-S5-13 (landed in S2 batch 4)

### Issue A: `draggable` auto-state should return `true` for `<a href>` and `<img>`

Per 2014 REC §7.7.2, the `draggable` IDL getter for the **auto state** (content attribute
absent or invalid value) must return `true` on elements that are draggable by default:

- `<a>` elements **with an `href` attribute** → `true`
- `<img>` elements → `true`
- All other elements → `false`

Currently returns `false` for all auto-state cases. This causes:
- `dom/draggable.html`: 4/27 subtests fail (a+auto, img+auto, a+foo, img+foo)
- `draggable-enumerated-ascii-case-insensitive.html`: 1/1 fails (img with non-ASCII invalid value → auto → should be true)
- `draggable_attribute.html`: partial failures on `<a>` auto-state

**Suggested fix** (in the `draggable` getter):
```csharp
// After determining the state is "auto":
if (state == DraggableState.Auto) {
    var tag = Node.NodeName;
    if (tag == "IMG") return true;
    if (tag == "A" && HasAttribute("href")) return true;
    return false;
}
```

### Issue B: Drag event handlers missing on `window`

`dom/specials.html` asserts `ondragstart`…`ondragend` exist on `window`, `document`,
and `HTMLElement`. Currently implemented on HTMLElement and Document but NOT on Window.
7/21 subtests fail (all window-level).

**Needed**: Add the 7 drag event handler IDL attributes to the Window interface projection.

### Issue C: `title` IDL attribute returns `undefined` on many elements

`draggable_attribute.html` reports `title` as `undefined` on `<abbr>`, `<acronym>`,
`<address>`, `<applet>`, and many others. The `title` global attribute (2014 REC §3.2.5.2)
should reflect as a string on all HTMLElement instances. This is a separate reflection
gap, not drag-specific.

### Affected tests

- `html/editing/dnd/dom/draggable.html` (4 subtests)
- `html/editing/dnd/dom/specials.html` (7 subtests)
- `html/editing/dnd/the-draggable-attribute/draggable-enumerated-ascii-case-insensitive.html` (1 subtest)
- `html/editing/dnd/the-draggable-attribute/draggable_attribute.html` (151 subtests, many from title gap)
