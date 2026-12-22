# §4.6 Design Review — Prototype Projection & Wrapper Identity

**Author**: S2 (DOM bindings)
**Status**: Position statement for design review — not implemented
**Convened by**: Coordinator
**Participants**: S2 (DOM bindings), S3 (interop/script engine), S4 (DocumentState/window), S5 (Selection consumer)

## Converging items

1. **S3's prototype-level member projection gap**: `Selection.prototype.deleteFromDocument`,
   `Range.prototype.collapse`, etc. are `undefined` on the prototype. Host-backed interfaces
   have no prototype-level member projection.
2. **S2's PR-S5-7 wrapper identity**: `selection.focusNode` returns a `JsElement` wrapper
   for document nodes; `document` returns a `JsDocument` facade. Different C# objects →
   different JS wrappers → `===` fails.
3. **Interface-vs-constructor era split** (ImageData ruling): the 2014 REC has the ImageData
   *interface* (objects from `createImageData()`) but not the *constructor* (`new ImageData()`).
   The projection model must support interfaces without constructors.

## S2 position

### 1. Wrapper identity: one wrapper per underlying node

**Principle**: For any underlying DOM node, there must be exactly one JS wrapper object,
regardless of which API surface requests it. `document === selection.focusNode` must hold
when both refer to the document node.

**Current state**: Two independent wrapper caches exist:
- `JsElement.For` — `ConditionalWeakTable<LayoutNode, JsElement>` per engine (JsElement.cs:34)
- `JsEngine._facades` — `ConditionalWeakTable<IDocument, JsDocument>` (JsEngine.cs:68)

`JsDocument` and `JsElement` are unrelated types. The interop's `HostObjects.Wrap` caches
by C# object reference, so different C# objects always produce different JS wrappers.

**Proposed direction** (Option D from PR-S5-7 response): a unified `WrapNode(engine, node)
-> object` factory that dispatches on node kind:

```
WrapNode(engine, layoutNode):
  if layoutNode.DomNode is IDocument doc:
    return jsEngine.FacadeFor(doc) ?? RegisterFacade(doc, new JsDocument(...))
  if layoutNode.DomNode is IElement or IText or ...:
    return JsElement.For(engine, layoutNode)
  ...
```

All API surfaces (Selection, Range, TreeWalker, document properties, event targets) must
route through this single factory. No API may create wrappers directly.

**What S2 needs from S3 (interop)**: `HostObjects.Wrap` must accept a factory callback
that resolves the correct C# wrapper type for a given `LayoutNode`, rather than binding
to a single C# type per call site.

**What S2 needs from S4 (DocumentState)**: the `LayoutNode` → `IDocument` back-reference
must be reliable for document nodes (currently `LayoutNode.DomNode` may be null for
detached documents).

### 2. Prototype-level member projection

**Principle**: Web IDL interface prototype objects must expose all interface members as
prototype properties, not just instance properties. `Range.prototype.collapse` must be
a function; `Selection.prototype.anchorNode` must be an accessor.

**Current state**: The interop binds members directly on host object instances
(`BindMembers` → `binding.Property(name, ...)`). The `EnsureElementPrototype` mechanism
(JsEngine.cs) installs `JsElement` members on `Element.prototype` via a JS-side shim,
but this pattern does not exist for other host-backed interfaces (Range, Selection,
TreeWalker, MutationObserver, etc.).

**Proposed direction**: generalize the `EnsureElementPrototype` pattern into a
declarative mechanism:

1. Each host-backed interface class declares its Web IDL interface name (already exists
   via `WebIdlInterfaces.TypeMap`)
2. The interop generates prototype objects for each known interface
3. Members are installed on the prototype, not (or in addition to) the instance
4. Instance property lookups fall through to the prototype chain naturally

**What S2 needs from S3 (interop)**:
- A `RegisterInterfacePrototype(interfaceName, hostType)` API that creates the prototype
  object and installs all public members as prototype accessors/methods
- The `Brand` mechanism must chain host wrappers to these prototypes (already partially
  works via `__lite_brand`)
- Property name mapping: a `[JsName("specName")]` attribute or equivalent so C#
  property names can differ from Web IDL names (PR-S2-2c)

**What S2 offers**: the `WebIdlInterfaces.TypeMap` already maps C# types to interface
names. The `KnownInterfaces` set already enumerates interface names. These are the
declarative inputs the interop needs.

### 3. Interface-vs-constructor era split

**Principle**: The projection model must support interfaces that exist without a
global constructor (2014 REC pattern). ImageData is the canonical example: the interface
exists (§4.11.4.2), objects are created by `createImageData()`, but `new ImageData()`
is post-target.

**Current state**: The `KnownInterfaces` set conflates "interface exists" with
"constructor exists." Adding a name to `KnownInterfaces` causes cross-realm proxies to
resolve it as a constructor.

**Proposed direction**: split into two sets:
- `KnownInterfaces` — interface names that exist (for branding, `instanceof`, toStringTag)
- `KnownConstructors` — interface names with global constructors (for `new X()` and
  cross-realm constructor resolution)

The TypeMap row controls branding; the KnownConstructors entry controls constructor
resolution. They are independent.

**precedent**: the ImageData amendment (commit `3ba9eff6`) already implements this
split manually — TypeMap row kept, KnownInterfaces entry removed. The design review
should generalize this pattern.

## Summary of asks

| From | Need |
|------|------|
| S3 (interop) | Unified `WrapNode` factory callback; `RegisterInterfacePrototype` API; `[JsName]` attribute; split KnownInterfaces/KnownConstructors |
| S4 (DocumentState) | Reliable `LayoutNode` → `IDocument` back-reference for document nodes |
| S5 (Selection) | Route all wrapper creation through the unified factory (once it exists) |
| S2 (self) | Provide TypeMap/KnownInterfaces as declarative inputs; audit all `JsElement.For` call sites for document-node handling |

## Non-goals

- Not proposing to change the AngleSharp fork's DOM model (S1 custody)
- Not proposing to change the LayoutNode projection model (S7 custody)
- Not implementing anything unilaterally before the design review concludes
