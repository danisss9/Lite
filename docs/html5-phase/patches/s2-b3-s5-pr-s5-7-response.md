# S2 Batch 3 — Response to PR-S5-7 (Selection wrapper identity)

## Analysis

PR-S5-7 reports that `selection.focusNode` returns a different wrapper object than
`document` when the boundary point is the document node. The error "expected Document
node with 2 children but got Document node with 2 children" confirms two distinct
wrapper objects for the same underlying node.

## Root cause

Two separate wrapper caches exist:

1. `JsElement.For` (JsElement.cs:37) — caches `JsElement` wrappers in a
   `ConditionalWeakTable<LayoutNode, JsElement>` per engine
2. `JsEngine._facades` (JsEngine.cs:68) — caches `JsDocument` wrappers in a
   `ConditionalWeakTable<IDocument, JsDocument>`

`JsDocument` and `JsElement` are **unrelated types** (neither inherits from the
other). `JsSelection.Wrap` (JsSelection.cs:55, S5 custody) calls
`JsElement.For(engine, node)`, which always creates/returns a `JsElement` — even
when the LayoutNode represents the document. The `document` global returns the
`JsDocument` facade. Different C# objects → different JS wrappers → `===` fails.

## Why this can't be fixed unilaterally in S2 custody

`JsElement.For` returns `JsElement`. Returning the `JsDocument` facade for document
nodes requires either:

- **Option A**: Make `JsDocument : JsElement` — large architectural change affecting
  constructor chains, field layout, and every `JsDocument` consumer
- **Option B**: Change `JsElement.For` return type to `object` — breaks all callers
- **Option C**: Change `JsSelection.Wrap` return type to `object?` and special-case
  document nodes (S5 custody file)
- **Option D**: Add a unified `WrapNode(engine, node) -> object` factory that
  dispatches to the correct wrapper type based on node kind

All options cross custody boundaries and affect the interop's member projection
model. This is the same class of architectural gap as S3's "prototype-level member
projection doesn't exist for ANY host-backed interface" design item.

## Recommendation

Add PR-S5-7 to the **integration window design review agenda** alongside S3's
prototype-projection item. The wrapper identity model (one wrapper per underlying
node, regardless of which API surface requests it) needs a program-wide decision
with §4.6 co-signs from S2 (DOM bindings), S3 (interop), and S5 (Selection consumer).

## Interim status

- PR-S5-5 (JsRange.toString() offset) — **FIXED** in commit `6e6e6918`
- PR-S5-7 (wrapper identity) — **blocked on design review**, not a simple fix
- The 6 remaining collapseToStartEnd.html subtests all share this root cause
