# Patch Requests — S5 Batch 6 (DnD surface)

Date: 2026-12-22
From: S5 (Forms, Editing & Interaction)

---

## PR-S5-13: `draggable` IDL + drag event handler IDL attributes (JsElement.cs — S2 custody)

**File**: `Lite/Scripting/Dom/JsElement.cs`
**Region**: Global HTMLElement IDL surface (not in S5's batch 3 contenteditable grant)

### Problem

The `draggable` IDL attribute and drag event handler IDL attributes are not implemented.
These ARE in the 2014 REC (§7.7.2, §7.7.4).

### 1. `draggable` IDL attribute (2014 REC §7.7.2)

The `draggable` content attribute is an **enumerated attribute** with three states:
- `true` (keyword: `true`)
- `false` (keyword: `false`)
- `auto` (default — keyword: `auto`, also the invalid value default)

The IDL attribute `draggable` returns `true` if the content attribute is in the `true`
state, `false` otherwise (including `auto` and `false` states). Setting it adds the
content attribute with value `"true"` or `"false"`.

**Exception**: On `<img>` and `<a>` elements, the `auto` state maps to IDL `true`
(because images and links are draggable by default).

```csharp
// Getter:
// 1. If draggable content attribute present:
//    - value "true" (ASCII case-insensitive) → return true
//    - value "false" (ASCII case-insensitive) → return false
//    - any other value → auto state → return (element is img or a-with-href) ? true : false
// 2. If absent → auto state → return (element is img or a-with-href) ? true : false
//
// Setter: SetAttribute("draggable", value ? "true" : "false")
```

### 2. Drag event handler IDL attributes (2014 REC §7.7.4)

Seven event handler IDL attributes on HTMLElement, Document, and Window:

```
ondragstart  ondrag  ondragenter  ondragleave  ondragover  ondrop  ondragend
```

These follow the same pattern as existing `onclick`/`onkeydown` (JsElement.cs:3823+):
```csharp
public JsValue? ondragstart { get => GetOnProperty("ondragstart"); set => SetOnProperty("ondragstart", value); }
// ... etc for all 7
```

### Affected tests (2014 target, currently failing)

- `html/editing/dnd/dom/draggable.html` — `draggable` IDL default values
- `html/editing/dnd/dom/events.html` — `ondragstart` initial value null
- `html/editing/dnd/dom/specials.html` — drag handlers on window/document/HTMLElement
- `html/editing/dnd/the-draggable-attribute/draggable_attribute.html` — `draggable` on all elements
- `html/editing/dnd/the-draggable-attribute/draggable-enumerated-ascii-case-insensitive.html` — content attribute parsing
- `html/editing/dnd/historical.html` — absence of non-standard drag APIs

---

## PR-S5-14: Synthetic drag actions in testdriver (S4 custody)

**File**: WPT testdriver implementation in the conformance harness

### Problem

approximately 44 auto dnd tests use `testdriver-actions.js` for synthetic drag operations
(`dragstart` → `dragover` → `drop` sequences). These cannot run without testdriver support.

### Needed

- `test_driver.actions` drag sequence: pointer down on source, move to target, pointer up
- Dispatch `dragstart`, `dragenter`, `dragover`, `drop`, `dragend` events during the sequence
- Create a `DataTransfer` object (UA-side, not script constructor) and attach to DragEvent

### Affected test clusters

- `html/editing/dnd/interactiveelements/` (24 files)
- `html/editing/dnd/images/` (24 files)
- `html/editing/dnd/canvas/` (5 files)
- `html/editing/dnd/drop/` (8 files)
- `html/editing/dnd/platform/` (5 files)
