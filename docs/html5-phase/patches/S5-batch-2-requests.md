# Patch requests from S5 batch 2 (selection API depth)

## PR-S5-4: `Selection` global constructor registration (JsEngine.cs — S3)

**Claim**: `selection/deleteFromDocument.html`, `selection/idlharness.window.js`.

**Failing assertion**: `assert_equals(Selection.prototype.deleteFromDocument.length, 0)`
— `'Selection' is not defined`. The WPT selection tests reference the `Selection`
interface global (for prototype checks and `instanceof`).

**Requested change**: Register the `Selection` global constructor in JsEngine.cs
`InterfaceBootstrap`, with the corresponding `WebIdlInterfaces` TypeMap entry for
`JsSelection` (maps to `"Selection"`).

**Why not in S5 custody**: JsEngine.cs is S3's custody in the 8-agent split.
JsSelection.cs itself is S5 custody — only the global registration is needed.

## PR-S5-5: JsRange.toString() same-text-node LayoutNode path ignores start offset (JsRange.cs — S2)

**Claim**: `selection/setBaseAndExtent` subtests, any range over a single text node.

**Failing assertion**: A range from (text, 1) to (text, 3) on "hello" should stringify
to "el", but the LayoutNode fallback path in `JsRange.toString()` returns "hel"
(it reads `text[..EndOffsetField]` when start and end are the same node, ignoring
`StartOffsetField`). The DOM path (when `DomDocument()` returns a document) handles
this correctly via `same.Data[so..eo]`; the LayoutNode fallback does not.

**Requested change**: In `JsRange.toString()`'s LayoutNode fallback, when
`ReferenceEquals(StartNodeField, EndNodeField)` and the node is `#text`, return
`text[StartOffsetField..Math.Min(EndOffsetField, text.Length)]` instead of
`text[..Math.Min(EndOffsetField, text.Length)]`.

**Why not in S5 custody**: JsRange.cs is S2's custody (Lane A DOM bindings).

## PR-S5-6: DOMException `code` property lost in exception propagation (QuickJsInterop.cs — S3)

**Claim**: `selection/extend-exception.html`, `selection/collapseToStartEnd.html`
(InvalidStateError subtests).

**Failing assertion**: `assert_throws_dom("INVALID_STATE_ERR", ...)` checks
`error.code === 11`, but the thrown object reports `code` as undefined. The
`JsErrors.Dom` factory sets `code` on the error object, but the property is lost
when the exception crosses the host/JS boundary.

**Requested change**: Ensure the `code` (and `name`) properties set by
`JsErrors.Dom` survive exception propagation through the QuickJS interop, so
`assert_throws_dom` can read them. This affects all DOMException-throwing paths
engine-wide, not just Selection.

**Why not in S5 custody**: QuickJsInterop.cs is S3's scripting runtime territory.

## PR-S5-7: Document node wrapper identity for Selection boundary points (JsElement.cs/JsDocument.cs — S2)

**Claim**: `selection/collapseToStartEnd.html` (6 remaining subtests).

**Failing assertion**: `assert_equals(selection.focusNode, document)` fails with
"expected Document node with 2 children but got Document node with 2 children" —
the wrapper returned for a document LayoutNode is a `JsElement`, but the test
compares against the `JsDocument` wrapper. `JsElement.For` and the document
facade produce different wrapper objects for the same underlying node.

**Requested change**: When a Selection boundary point is the document node,
`anchorNode`/`focusNode` should return the same wrapper identity as
`document` (the JsDocument facade), not a JsElement wrapping the root LayoutNode.

**Why not in S5 custody**: The wrapper identity cache lives in JsElement.cs /
JsDocument.cs (S2 custody). JsSelection.cs (S5) calls `JsElement.For` correctly;
the identity mismatch is in the wrapping layer.
