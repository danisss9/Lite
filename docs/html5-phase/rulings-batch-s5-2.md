# Rulings — S5 batch 2: selection API depth + editing/hidden attribute

Date: 2026-12-28. Branch: `vibe/forms-per-state-depth` at `a4a8ac21` (post batch 1).
Cluster: `^selection/` (100 non-pass), `^html/editing/editing-0/` (18), 
`^html/editing/the-hidden-attribute/` (20), `^html/interaction/focus/` (44).

## Hazard notes (from integrator)

- Never commit/edit while an evidence run is in flight (identity covers all files).
- `@file`+`--shard` stalls — use `^prefix` filters.
- `tools.process.stop` leaves orphaned dotnet children — clean with `Stop-Process`.
- JsEngine.cs is **S3's** custody (not S2's) in the 8-agent split.

## Cluster measurement notes

The `^selection/` cluster cannot run end-to-end: many tests hang the engine.
Root causes identified by running files individually:

| Hang cause | Affected tests | Ruling |
| --- | --- | --- |
| `common.js` harness: `createHTMLDocument`, `createDocument` (XML), `createProcessingInstruction`, cross-document nodes | addRange-*, collapse-*, extend-*, selectAllChildren, modify-* | **harness** (engine infrastructure: multi-document DOM) |
| iframe browsing context (`iframe.contentWindow.getSelection()`) | getSelection.html, focus-selection.html | **harness** (engine infrastructure: iframe browsing contexts) |
| `Selection` global constructor not registered | deleteFromDocument.html, idlharness.window.js | **engine** (JsEngine.cs — S3, patch request) |

Tests that DO run and their failure modes (measured individually):

| Test | Subtests | Failure | Ruling |
| --- | --- | --- | --- |
| isCollapsed.html | 29 | **PASS** | — |
| getRangeAt.html | 2/4 fail | getRangeAt(0) doesn't throw IndexSizeError when rangeCount=0; doesn't return same object | **engine** (JsSelection.cs — S5) |
| removeAllRanges.html | 61/116 fail | `selection.empty()` not a function | **engine** (JsSelection.cs — S5) |
| removeRange.html | 28/29 fail | `removeRange()` not a function | **engine** (JsSelection.cs — S5) |
| collapseToStartEnd.html | 57/57 fail | `collapseToStart()`/`collapseToEnd()` not a function; should throw InvalidStateError when no range | **engine** (JsSelection.cs — S5) |
| deleteFromDocument.html | 60/60 fail | `deleteFromDocument()` not a function; `Selection` global missing | **engine** (JsSelection.cs — S5 + JsEngine.cs — S3) |
| extend-exception.html | 1/1 fail | `extend()` doesn't throw InvalidStateError (DOMException) when no ranges | **engine** (JsSelection.cs — S5) |
| anchor-removal.html | 2/2 fail | `ReferenceError: 'parentParagraph' is not defined` | **harness** (test uses cross-realm variable scoping) |

## Plan (within S5 custody)

### JsSelection.cs — missing Selection API methods (DOM4 §5.2, CSSOM View §8)

1. **`empty()`** — alias for `removeAllRanges()` (CSSOM View §8).
2. **`removeRange(range)`** — removes the given range from the selection. Since the engine
   holds at most one range, this is equivalent to `removeAllRanges()` when the range
   matches, no-op otherwise.
3. **`collapseToStart()`** — collapses to the start of the current range. Throws
   InvalidStateError (DOMException) when rangeCount=0.
4. **`collapseToEnd()`** — collapses to the end of the current range. Same throw.
5. **`deleteFromDocument()`** — deletes the contents of the current range from the DOM.
   No-op when collapsed. Throws InvalidStateError when rangeCount=0.
6. **`containsNode(node, allowPartial)`** — whether the selection contains the node.
7. **`setBaseAndExtent(anchorNode, anchorOffset, focusNode, focusOffset)`** — sets both
   boundary points in one call.
8. **`getRangeAt(0)` fix** — throw IndexSizeError (DOMException) when rangeCount=0;
   return a cached range object so repeated calls return the same object.
9. **`extend()` fix** — throw InvalidStateError (DOMException) when rangeCount=0.
10. **`rangeCount` fix** — track explicit range presence instead of inferring from
    collapsed-at-root position. A freshly-created Selection has rangeCount=0;
    after addRange/collapse/setPosition/selectAllChildren/setBaseAndExtent it's 1;
    after removeAllRanges/empty it's 0.

### Patch requests

- **PR-S5-4**: `Selection` global constructor registration in JsEngine.cs (S3 custody).
  Needed by deleteFromDocument.html (`Selection.prototype.deleteFromDocument.length`)
  and idlharness.window.js.

### Not in this batch (out of custody or blocked)

- **dnd (312 files)**: no DataTransfer/draggable/drop surface exists. Building it is a
  large surface — needs a dedicated batch.
- **focus (44 files)**: tabIndex/autofocus/sequential focus navigation lives in
  BrowserWindow.cs (not S5 custody). Needs a custody ruling or patch request.
- **the-hidden-attribute (20 files)**: the `hidden` attribute rendering/IDL — needs
  measurement first to determine which file owns the behavior.
- **editing-0 spellcheck/designMode/autocapitalize (18 files)**: IDL attributes on
  JsElement.cs (needs custody grant renewal) or JsDocument.cs (S2 custody).

---

## Results (measured on the final tree)

### Selection API (individually-runnable tests)

| Test | Before | After |
| --- | --- | --- |
| getRangeAt.html | 2/4 subtests fail | **PASS (4/4)** |
| removeAllRanges.html | 61/116 fail | **PASS (116/116)** |
| removeRange.html | 28/29 fail | **PASS (29/29)** |
| collapseToStartEnd.html | 57/57 fail | 6/57 fail (Document wrapper identity — PR-S5-7) |
| extend-exception.html | 1/1 fail | 1/1 fail (DOMException code — PR-S5-6) |
| isCollapsed.html | PASS | **PASS (29/29)** |
| deleteFromDocument.html | 60/60 fail | blocked on `Selection` global (PR-S5-4) |

### Units

| Filter | Result |
| --- | --- |
| Form | 174 passed, 0 failed |
| Input | 11 passed, 0 failed |
| Editing | 8 passed, 0 failed |
| Selection (incl. 13 new SelectionApiDepthTests) | 18 passed, 0 failed |

### Baseline verification (zero losses)

| Check | Result |
| --- | --- |
| Forms baseline (135 paths) | **135/135 held, 0 regressed** |
| Selection/editing baseline (60 in-scope paths) | **60/60 held, 0 regressed** |

### Files changed

- `Lite/Scripting/Dom/JsSelection.cs` — rewritten: explicit `_hasRange` tracking
  (rangeCount no longer inferred from position), `_addedRange` reference tracking
  for removeRange's NotFoundError contract, null anchor/focus after
  removeAllRanges (per WPT removeRange.html), cached range object for getRangeAt
  identity, JsDocument overloads for collapse/extend/setBaseAndExtent/
  selectAllChildren, and new methods: empty(), removeRange(), collapseToStart(),
  collapseToEnd(), deleteFromDocument(), setBaseAndExtent(), containsNode().
- `Lite.Tests/SelectionApiDepthTests.cs` — 13 new unit tests.
- `docs/html5-phase/patches/S5-batch-2-requests.md` — patch requests PR-S5-4/5/6/7.
