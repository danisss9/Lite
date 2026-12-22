# §4.6 Design Review — Prototype Projection & Wrapper Identity

**Author**: S5 (Forms, editing & interaction)
**Date**: 2026-12-28 (post Integration Window 1)
**Converging items**: PR-S5-7 (Selection wrapper identity), PR-S5-5 (JsRange.toString),
S3's prototype-projection design item (Selection.prototype.deleteFromDocument),
PR-S5-6 (DOMException shape propagation).

## Position summary

The engine's host-object projection has three architectural gaps that converge at
the wrapper/identity layer. None is fixable unilaterally from a single custody
area; all three need a coordinated decision.

### Gap 1: Wrapper identity for document nodes

**What my Selection tests need**: WPT `collapseToStartEnd.html` asserts
`selection.focusNode === document` after `collapseToStart()` on a range whose
boundary is the document node. The test compares wrapper identity, not underlying
node identity.

**Current behavior**: `JsSelection.Wrap()` calls `JsElement.For(engine, node)`
for every boundary point. When the boundary is the document's root LayoutNode,
this produces a `JsElement` wrapper. But `document` in JS is the `JsDocument`
facade — a different wrapper class over the same underlying node. The two
wrappers are `!==` even though they wrap the same node.

**What needs to change**: The wrapper resolution layer (JsElement.For /
JsDocument facade) needs a single identity cache keyed by the underlying
LayoutNode (or AngleSharp INode), so that any path that wraps the document node
returns the same JS object. The Selection code is correct — it calls
`JsElement.For` which is supposed to provide identity. The cache either doesn't
cover document nodes or the JsDocument facade bypasses it.

**What I need from the interop/DOM layers**:
- S2 (JsElement.cs/JsDocument.cs): confirm whether `JsElement.For` caches
  document-node wrappers, and whether the JsDocument facade shares that cache.
- If the facade is intentionally separate, Selection's `anchorNode`/`focusNode`
  need to return the facade for document nodes — which means JsSelection needs
  a way to ask "is this node the document?" and get the right wrapper.

### Gap 2: Prototype-level member projection for host-backed interfaces

**What my tests need**: WPT `deleteFromDocument.html` asserts
`Selection.prototype.deleteFromDocument.length === 0`. S3's batch 5 applied the
`Selection` global (constructor + branding) but noted that
`Selection.prototype.deleteFromDocument` is `undefined` — and empirically this
affects ALL host-backed interfaces (`Range.prototype.collapse` is also
undefined).

**Current behavior**: C# public methods on host classes (JsSelection,
JsRange, JsElement) are bound as own properties on each wrapper instance at
wrap time (`BindMembers`). They are not placed on a shared prototype object.
So `Selection.prototype.deleteFromDocument` is undefined even though
`selection.deleteFromDocument` works.

**What needs to change**: The interop needs a prototype object per interface
that carries the method bindings, with instances delegating to it. This is a
fundamental change to how `HostObjects.Wrap` + `BindMembers` work.

**What I need from the interop/DOM layers**:
- S3 (QuickJsInterop.cs): a design for prototype-level member projection.
  Options: (a) create a per-type prototype JS object at engine bootstrap and
  bind members there instead of per-instance; (b) use QuickJS's native class
  support if available; (c) accept the limitation and reclassify
  prototype-accessing tests as post-target.
- This is explicitly **not** something S5 should implement unilaterally — it
  affects every host-backed interface engine-wide.

### Gap 3: DOMException shape on host-thrown errors

**What my tests need**: WPT `extend-exception.html` uses
`assert_throws_dom("INVALID_STATE_ERR", ...)` which checks `error.code === 11`
and `error instanceof DOMException`. My `JsSelection.extend()` throws via
`JsErrors.Dom(_engine, "InvalidStateError", ...)`.

**Current behavior**: `JsErrors.Dom` creates a plain `JsObject` with `name`,
`message`, `code` own properties and sets `constructor` to the DOMException
global. But the object's prototype is `Object.prototype`, not
`DOMException.prototype`. When the CLR exception crosses the host boundary,
the JS side sees `[object Object]` — not a DOMException instance. The `code`
property is set on the object but `assert_throws_dom` reads it as undefined
(likely because the exception rewrapping drops own properties beyond
name/message).

**What needs to change**: Host-thrown DOMExceptions should be real
`DOMException` instances. The engine already has `__lite_throwDom` (JsEngine.cs
line 1108) which throws `new globalThis.DOMException(message, name)` in JS —
this preserves the prototype chain. Host methods should route through this
pattern instead of `JsErrors.Dom`'s plain-object approach.

**What I need from the interop/DOM layers**:
- S3 (JsEngine.cs/QuickJsInterop.cs): a supported pattern for host methods to
  throw proper DOMException instances. Either (a) document and support calling
  `__lite_throwDom` from host code, or (b) fix `JsErrors.Dom` to create objects
  with the correct prototype chain.
- S2 (JsErrors.cs — per PR-S3-7 routing): the `DomCodes` table is incomplete
  (SecurityError, DataCloneError → code=0). This is S2's custody; S3 has
  already filed PR-S3-7.

### What S5 has already done (within custody)

- **JsDocument overloads** on JsSelection methods (collapse, extend,
  setBaseAndExtent, selectAllChildren) — workaround for Gap 1's parameter
  conversion failure ("Failed to convert argument: the value is HTMLDocument").
  This matches the existing JsElement.appendChild(JsDocument) overload pattern.
  **Request**: if Gap 1 is fixed at the wrapper layer, these overloads become
  redundant and should be removable.
- **Page-scoped engine lookups** — replaced `JsEngine.Instance` singleton reads
  with `callback.Engine` / `JsEngine.For(_engine)` per S3's PR-S5-6 diagnosis.
  JsFormData.forEach was the last holdout; fixed in `6a4acf37`.

### Decisions requested from the review

1. **Wrapper identity cache**: single cache keyed by underlying node, shared
   between JsElement.For and the JsDocument facade? (S2 + S3)
2. **Prototype projection**: build per-interface prototypes at bootstrap, or
   reclassify prototype-accessing tests? (S3, program-wide)
3. **DOMException throwing pattern**: standardize on `__lite_throwDom` for host
   code, or fix `JsErrors.Dom` to produce correct-prototype objects? (S3 + S2)

Until these are decided, S5 will continue filing patch requests rather than
implementing workarounds that would need to be reverted.
