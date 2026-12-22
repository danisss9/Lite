# Rulings — Batch S5-6: DnD surface survey & classification

Date: 2026-12-22
Agent: S5 (Forms, Editing & Interaction)
Branch: vibe/forms-per-state-depth @ f4c48af1 (post-Integration Window 2)

## 1. DnD landscape survey

**897 files** in `html/editing/dnd/`, **263** in html5-applicability.json.
**183 are `-manual`** (require real mouse input — cannot run in automated harness).
**80 auto tests** remain.

### 1.1 The fundamental constraint

In the 2014 REC (§7.7), `DataTransfer` and `DragEvent` objects are **only created by the UA
during an actual drag operation**. There is no script-accessible constructor. Testing them
requires either:
- Real mouse input (manual tests — excluded from automation)
- Synthetic input via testdriver (S4 custody — PR-S5-10 adjacent)
- Post-target constructors (which we do not implement per era rules)

### 1.2 Classification of the 80 auto tests

| Category | Count | Ruling | Action |
|----------|-------|--------|--------|
| `new DataTransfer()` constructor (2017+, whatwg/html#1086) | 7 | **post-target** | Reclassify |
| `new DragEvent()` constructor (post-2014) | 1 | **post-target** | Reclassify |
| `dropzone` attribute (removed before 2014 REC) | 1 auto + 20 manual | **post-target** | Reclassify |
| `relatedTarget` on drag events (post-2014) | 1 | **post-target** | Reclassify |
| Pointer event suppression (Pointer Events 2019+) | 1 | **post-target** | Reclassify |
| `draggable` IDL + drag event handlers (2014 REC §7.7.2, §7.7.4) | 6 | **target** | PR-S5-13 to S2 |
| Synthetic drag via testdriver-actions.js | ~44 | **target** | Blocked on S4 testdriver |
| File drag (needs File constructor + DataTransfer) | 2 | **post-target** | Reclassify |

### 1.3 Post-target files to reclassify

```
html/editing/dnd/datastore/datatransfer-constructor-001.html          — new DataTransfer() (2017+)
html/editing/dnd/datastore/datatransfer-types.html                     — new DataTransfer() + FrozenArray
html/editing/dnd/datastore/datatransferitemlist-remove.html            — new DataTransfer() (whatwg/html#2925, 2017)
html/editing/dnd/crashtests/DataTransfer-getData-RefCell-already-borrowed.html — new DataTransfer()
html/editing/dnd/synthetic/001.html                                    — new DragEvent() constructor
html/editing/dnd/the-dropzone-attribute/dropzone_attribute.html        — dropzone removed before REC
html/editing/dnd/events/dragenter-dragleave-related-target.html        — relatedTarget (post-2014)
html/editing/dnd/events/pointer-suppression.html                       — Pointer Events (2019+)
html/editing/dnd/js-file-fallback-text-only.html                       — DataTransfer/File constructor
html/editing/dnd/js-file-image-drag.html                               — DataTransfer/File constructor
```

Plus all 20 `the-dropzone-attribute/*-manual.html` files (dropzone removed before REC).

### 1.4 Target tests — 2014 REC §7.7 surface needed

These test IDL attributes that ARE in the 2014 REC but NOT yet implemented:

| Test | What it needs | Custody |
|------|--------------|---------|
| `dom/draggable.html` | `draggable` IDL default values (auto/true/false) | S2 (JsElement.cs) |
| `dom/events.html` | `ondragstart` etc. initial value null | S2 (JsElement.cs) |
| `dom/specials.html` | `ondragstart`…`ondragend` on window/document/HTMLElement | S2 (JsElement.cs) |
| `the-draggable-attribute/draggable_attribute.html` | `draggable` IDL on all elements | S2 (JsElement.cs) |
| `the-draggable-attribute/draggable-enumerated-ascii-case-insensitive.html` | `draggable` content attribute parsing | S2 (JsElement.cs) |
| `historical.html` | Absence of non-standard drag APIs | S2 (JsElement.cs) |

**All six are S2 custody** (JsElement.cs global HTMLElement IDL surface — not in S5's
batch 3 contenteditable grant region). PR-S5-13 filed.

### 1.5 Newline-normalization DataTransfer subtests — post-target

The 4 remaining newline-normalization failures use:
```javascript
const dataTransfer = new DataTransfer();       // post-target constructor (2017+)
dataTransfer.items.add(new File(...));          // post-target items.add(File)
input.files = dataTransfer.files;               // post-target files setter pattern
```

All three patterns postdate the 2014 REC. **Reclassified as post-target.**

## 2. Patch requests filed

| ID | Target | Summary |
|----|--------|---------|
| PR-S5-13 | S2 (JsElement.cs) | `draggable` IDL attribute + drag event handler IDL attributes (`ondragstart`…`ondragend`) |
| PR-S5-14 | S4 (testdriver) | Synthetic drag actions (dragstart/dragover/drop via testdriver-actions.js) |

## 3. What S5 will NOT do this batch

- Implement `DataTransfer`/`DragEvent` interfaces — they have no script-accessible
  constructor in the 2014 REC, so implementing them provides zero test coverage gain.
  They are only reachable via UA-driven drag operations (S4 testdriver) or post-target
  constructors (excluded by era rules).
- Implement `dropzone` — removed from the spec before the 2014 REC.
