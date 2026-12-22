# Patch requests from S5 batch 3 (contenteditable region + focus)

## PR-S5-8: `tabIndex` IDL default value (JsElement.cs — S2)

**Claim**: `html/interaction/focus/sequential-focus-navigation-and-the-tabindex-attribute/focus-tabindex-default-value.html`.

**Failing assertion**: `assert_equals(element.tabIndex, 0)` for focusable
elements without an explicit tabindex attribute — got `-1`.

**Requested change**: The `tabIndex` IDL getter should return `0` for elements
that are focusable by default (a, area, button, input, select, textarea, etc.)
when no tabindex content attribute is present, and `-1` for elements that are
not focusable by default. Currently returns `-1` for all elements without an
explicit tabindex.

**Why not in S5 custody**: JsElement.cs input-element IDL grant from batch 1
was NOT renewed; tabIndex is not in the batch-3 contenteditable-region grant.

## PR-S5-9: `document.hasFocus()` / `document.activeElement` (JsDocument.cs — S2; BrowserWindow.cs — S4)

**Claim**: `html/interaction/focus/document-level-focus-apis/document-level-apis.html`.

**Failing assertions**:
- `document.hasFocus` is "not a function" — the method doesn't exist on JsDocument.
- `document.activeElement` returns the wrong element for iframe focus scenarios.

**Requested change**:
- S2 (JsDocument.cs): add `hasFocus()` method and `activeElement` property.
- S4 (BrowserWindow.cs): wire the focus tracking that these read from.

## PR-S5-10: testdriver keyboard input for designMode/editing tests (S4)

**Claim**: All 4 `making-entire-documents-editable-the-designmode-idl-attribute/*`
tests, `contenteditable-false-in-design-mode.html`, editing dnd cluster.

**Failing assertion**: Tests use `test_driver.Actions().keyDown(...).keyUp(...).send()`
to simulate keyboard input. The testdriver bridge has no keyboard op wired to
the engine's input path.

**Requested change**: S4 (BrowserWindow.cs / TestDriverBridge.cs): wire
testdriver keyDown/keyUp/send to the engine's keyboard input path so that
editable elements receive text input.

**Note**: S5 has implemented the `designMode` IDL attribute (renewed grant);
the tests still cannot pass without the keyboard input infrastructure.

## PR-S5-11: `autocapitalize` / `autocorrect` IDL attributes (JsElement.cs — S2)

**Claim**: `html/editing/editing-0/autocapitalization/autocapitalize.html` (8/8
subtests), `html/editing/editing-0/autocorrection/autocorrection.html` (8/9
subtests).

**Failing assertion**: `'autocapitalize' in document.createElement('input')`
returns false; `element.autocapitalize` returns undefined.

**Requested change**: Add `autocapitalize` and `autocorrect` IDL attributes to
JsElement.cs. These are NOT in the S5 batch-3 renewed grant scope (which covers
spellcheck/designMode/contentEditable only).

**Note**: `autocapitalize` is a 2023+ addition to the HTML Standard — may be
post-target for the 2014 REC. Needs a ruling before implementation.
