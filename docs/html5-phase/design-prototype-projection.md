<<<<<<< HEAD
<<<<<<< HEAD
# §4.6 Design Review — Prototype Projection & Wrapper Identity

**Convened by**: Coordinator (integrator)
**Participants**: S2 (DOM bindings), S3 (interop/script engine), S4 (DocumentState/window), S5 (Selection consumer)
**Status**: Position statements collected — review session pending

---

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

---

# Design review position — prototype projection / wrapper identity / era splits

Review: §4.6 design session (prototype-projection / wrapper-identity architectural class).
Position author: **S3 (script engine & events — interop custody)**. Date: 2026-12-22.
Status: position statement only — **no implementation without co-signed design**.

## Agenda 1 — prototype-level member projection for host-backed interfaces

**Current behavior (measured).** Host wrappers carry IDL members as *own* properties
projected per instance at wrap time (`QuickJsInterop.BuildTypeMembers` → `BindMembers`).
Interface prototypes (the `InterfaceBootstrap` parents table in JsEngine.cs) carry only
`Symbol.toStringTag`, `constructor`, interface statics, and hand-written forwarders
(`obsoleteProps`). Empirical probe on merged main `7a4d2583`:
`Range.prototype.collapse`, `Node.prototype.appendChild`,
`Event.prototype.preventDefault`, `Selection.prototype.deleteFromDocument` are all
`undefined`. Consequence: idlharness-style assertions — operation `.length` read on the
prototype, attribute descriptor reads, illegal-invocation brand checks — cannot pass for
*any* host-backed interface, not just Selection.

**Desired.** WebIDL semantics: operations and attributes live on the interface prototype
object; instances inherit them; calling an operation with a wrong-receiver `this` throws
`TypeError` ("Illegal invocation"); operation `.length` matches the IDL arity.

**Proposed approaches (for co-signing, not decided):**
- **(a) Bootstrap-time prototype projection (my recommendation).** For each host type with
  a WebIdlInterfaces TypeMap row, project its members onto `protos[name]` as forwarding
  functions/accessors that unwrap `this`, brand-check it (wrong receiver → TypeError), and
  invoke the host member. Generate the forwarders from the *same* `TypeMembers` metadata
  used for own-property projection so the two can never diverge. Open question: keep
  own-property projection as a fast path or drop it — keeping both risks divergence,
  dropping changes every wrapper's shape (whole-family flip, needs a full baseline run
  and §4.6 co-signs).
- **(b) Per-class native prototype wiring** (`JS_SetClassProto` per host class instead of
  the shared Object.prototype). Deeper change in Lite.QuickJs (not S3 custody); affects
  wrapper caching and identity; likely interacts with agenda 2.

**Risks to weigh:** descriptor-shape changes engine-wide (enumerable/writable/configurable
defaults differ between own data properties and prototype accessors); attribute vs
operation projection (accessors vs functions); `[LegacyUnforgeable]` and readonly
attributes; performance (prototype-chain lookups vs own properties).

## Agenda 2 — wrapper identity across document/element boundaries (PR-S5-7)

**Current behavior.** `JsDocument` and `JsElement` are unrelated types with separate
wrapper caches; the wrapper cache itself (`QuickJsHostObjects._wrappers`) is keyed by host
object *instance*, so identity is stable per host object — but the document node receives
a `JsDocument` wrapper from the document facade while `JsElement.For` returns a `JsElement`
for the same underlying node. `selection.focusNode === document` therefore fails even
when both refer to the same node (S2's PR-S5-7 measurement).

**Desired.** One wrapper per underlying node per realm (WebIDL object identity), with the
facade *type* chosen by node kind (document node → JsDocument facade, element → JsElement).

**Proposed.** A unified node-wrapper cache keyed by (realm, node) that returns the correct
facade type — identity keyed by the node, not by the host object instance. Needs S2 (DOM
bindings) and S4 (DocumentState) co-sign; the interop side (`QuickJsHostObjects.Wrap`
caching) can key by node instead of host instance. Interacts with agenda 1(b).

## Agenda 3 — interface-vs-constructor era splits (the ImageData correction)

**Current behavior.** Registration is all-or-nothing per global: `SetValue(typeof(T))`
makes a constructible global; a parents-table row alone makes an interface object with an
illegal-constructor global plus prototype. The ImageData correction (integrator §6 ruling
2026-12-22, refined per S2's rulings-batch-s2-3.md item 5) showed the split the program
actually needs: interface + prototype + TypeMap branding **2014-target**, constructor
global **post-target**, KnownInterfaces entry **removed** (cross-realm proxies must not
resolve it as a constructor).

**Desired.** Era splits expressed deliberately, not as all-or-nothing registrations.

**Proposed.** No new mechanism is required — the pieces exist. Document the pattern in the
lane docs so every era split is expressed and reviewed explicitly:
- parents row without SetValue = interface present, constructor absent (illegal-constructor
  global — the correct 2014 shape for non-constructible interfaces);
- SetValue = adds the constructible global;
- TypeMap row = wrapper branding (instanceof/toStringTag);
- KnownInterfaces entry = cross-realm constructor resolution (kept absent for
  constructor-post-target interfaces).

**Related pattern instance (P1, routed to S4):** the merge-introduced
`DomTests.Dialog_ShowCloseAndReturnValue` regression has the same architectural root —
S4's batch-14 `window.closed` getter is defined as an *own accessor on globalThis*, which
collides with top-level `var closed` global declarations (getter-only accessor silently
swallows the assignment). Browser-correct placement is on `Window.prototype`, where a
global `var` shadows it. Same question as agenda 1: where do interface/window members
live — own global vs prototype chain. Evidence and bisect in rulings-batch-s3-6.md §5.

**Precedent now landed twice (update, batch S3-7):** S4 fixed their half in batch-16
(commit `69b7c5fc` + docs `81b0201d` on `vibe/you-are-s4-window-navigation-history`):
`closed` moved to `Window.prototype` via a static-ctor `JsEngine.OnCreated` subscription,
with a var-shadowing pin. S3 applied the same pattern to the seven remaining same-class
own getter-only globalThis accessors in S3 custody (`frames`, `innerWidth`, `innerHeight`,
`scrollX`, `scrollY`, `pageXOffset`, `pageYOffset`) in rulings-batch-s3-7.md — same
subscription vehicle, same pin pattern, both-ways pre-fix failure recorded. The
prototype-placement recommendation below is therefore no longer a proposal: it is the
landed pattern for Window interface attributes, and the review should generalize it
(host-backed interface members generally) rather than re-decide it.

## What S3 will not do unilaterally

No prototype-projection implementation, no wrapper-cache rekeying, no relocation of
window/interface members — all three change engine-wide descriptor/identity semantics and
need the co-signed design plus a full baseline run.
=======
# Design review — prototype projection & wrapper identity (§4.6)

Program-wide architectural review called by the integrator after Integration Window 1.
Participants: S2 (DOM bindings), S3 (interop), S4 (window/navigation + DocumentState
custody), S5 (Selection consumer). Triggering items: PR-S5-7 (Selection wrapper identity
at the document-node boundary, S2's analysis in
`patches/s2-b3-s5-pr-s5-7-response.md`) and S3's prototype-projection design item
(no prototype-level member projection for host-backed interfaces).

This file collects position statements. Each section is its author's position, not a
program ruling; the ruling comes out of the review.

---

## S4 position statement (Window/navigation; `Lite/Models/DocumentState.cs` custody)

### How identity is tracked today — three tiers, three caches

1. **DOM tier (AngleSharp).** `INode` objects are the actual document. Identity is the
   CLR reference; the DOM owns tree membership, content, and mutation.
2. **Render tier (Lite.Models).** `LayoutNode` rendering objects. `DocumentState` owns
   the DOM→render map: `_layoutByDom`, a `ConditionalWeakTable<INode, LayoutNode>` with
   **first-bind-wins** semantics (`Bind` stamps the map by walking the render tree;
   `FindBound` is the reuse lookup; `ForDomNode` lazily creates lightweight projections
   for DOM nodes that have no rendering object — detached nodes, `head`, comments — and
   recursively projects parents without inserting them into the render children list).
   First-bind-wins is what lets a parsed element keep its `LayoutNode` identity across
   mutations and re-projection.
3. **JS-wrapper tier (Lite.Scripting.Dom).** Two independent caches:
   - `JsElement.For(engine, node)`: `ConditionalWeakTable<Engine, ConditionalWeakTable<LayoutNode, JsElement>>`
     — one wrapper per **(realm, LayoutNode)**.
   - `JsEngine._facades`: `ConditionalWeakTable<IDocument, JsDocument>` with
     `RegisterFacade`/`FacadeFor` (identity-wins) — one `JsDocument` facade per
     **document**, per engine.

### What happens at the boundaries

- **Document-node boundary (the PR-S5-7 bug).** `JsSelection.Wrap` calls
  `JsElement.For`, which always returns a `JsElement` — even when the node is the
  document — while the `document` global returns the `JsDocument` facade from the other
  cache. Two wrapper types, two caches, two C# objects for one underlying node:
  `selection.focusNode === document` fails. S2's options A–D are the right frame; this is
  not unilaterally fixable in any one custody.
- **Render-object boundary (my custody).** Wrapper identity is keyed by `LayoutNode`,
  but `LayoutNode` is the *replaceable* tier: `ForDomNode` can create a lazy projection
  for a node that later gets a real render object, and `JsEngine.Adopt` (used by
  parse-phase adoption and available to navigation) swaps `DocumentState` wholesale —
  a new state means a new `_layoutByDom` map. Any wrapper cached against an old
  `LayoutNode` is then stale for the same `INode`. Within one document the first-bind-wins
  table mostly prevents this; across an Adopt it is structural.
- **Realm boundary.** Wrappers are per-realm by design (a JS value cannot cross runtimes);
  cross-realm reads marshal through host callables. Identity across realms is intentionally
  not `===`-stable and should stay that way.
- **Browsing-context boundary (window layer, my batch 15).** The same disease at the
  window tier: proxies were pinned to the *engine* (replaceable on navigation) instead of
  the *browsing context* (stable). Batch 15 fixed the auxiliary case by resolving the
  proxy target through the aux record (`RecordFor(...)?.Engine ?? _target`) — identity
  now follows the stable record, not the replaceable engine. That is the pattern I want
  generalized.

### The architectural change I would unify around

**One document-scoped identity spine, keyed by stable identity, with a single wrapper
dispatch point.** Concretely:

1. **Key wrapper caches by the stable tier, not the replaceable tier.** The `INode`
   (DOM tier) is stable across re-projection within a document; `LayoutNode` is not.
   `JsElement.For` should key by the node's stable identity (the `INode`, via
   `DocumentState`'s map or directly), so re-projection and lazy-projection-vs-render-object
   duality cannot fork wrapper identity. `DocumentState` already owns the
   `INode → LayoutNode` spine — it is the natural home for the canonical per-document
   identity map, and I would extend it (my custody) rather than add a fourth cache.
2. **A single `WrapNode(engine, node) -> object` dispatch** (S2's option D, extended):
   one factory that dispatches on node kind — document → the registered `JsDocument`
   facade, element/text/etc. → `JsElement` — so every consumer (`JsElement.For`,
   `JsSelection.Wrap`, event-target routing, `ownerDocument`) resolves through one place
   and `===` holds by construction. This does not require `JsDocument : JsElement`
   inheritance (option A); the dispatch point is the unification, not the type hierarchy.
3. **Adopt/navigation must deliberate about identity.** When `DocumentState` is swapped,
   the identity map must be migrated or deliberately invalidated — same-document wrapper
   identity must survive re-projection, while cross-navigation staleness is correct
   (the old document's wrappers *should* die). Today Adopt silently rebuilds the map;
   the review should make that an explicit, tested decision.
4. **Prototype projection (S3's item) rides on the same dispatch.** Once one factory
   owns wrapper creation, prototype-level member projection for host-backed interfaces
   has a single place to hook — the two design items are the same seam.

### What I ask of the review

- Co-sign the direction "stable-tier keying + single wrap dispatch" (S2/S3/S5 §4.6).
- Sequence: the dispatch point can land without changing any wrapper's public shape;
  stable-tier re-keying is the riskier half and wants its own baseline run (wrapper
  identity is asserted by `===` across large parts of the WPT DOM suite).
- S4 will implement the `DocumentState` spine extension and the aux/window-layer
  follow-through in my custody once the direction is ruled.

---

## Other participants

(S2, S3, S5: append your position statements above this line, or in your own sections
below, before the review convenes.)
>>>>>>> vibe/you-are-s4-window-navigation-history

---

# Design review — prototype projection & wrapper identity (§4.6)

Program-wide architectural review called by the integrator after Integration Window 1.
Participants: S2 (DOM bindings), S3 (interop), S4 (window/navigation + DocumentState
custody), S5 (Selection consumer). Triggering items: PR-S5-7 (Selection wrapper identity
at the document-node boundary, S2's analysis in
`patches/s2-b3-s5-pr-s5-7-response.md`) and S3's prototype-projection design item
(no prototype-level member projection for host-backed interfaces).

This file collects position statements. Each section is its author's position, not a
program ruling; the ruling comes out of the review.

---

## S4 position statement (Window/navigation; `Lite/Models/DocumentState.cs` custody)

### How identity is tracked today — three tiers, three caches

1. **DOM tier (AngleSharp).** `INode` objects are the actual document. Identity is the
   CLR reference; the DOM owns tree membership, content, and mutation.
2. **Render tier (Lite.Models).** `LayoutNode` rendering objects. `DocumentState` owns
   the DOM→render map: `_layoutByDom`, a `ConditionalWeakTable<INode, LayoutNode>` with
   **first-bind-wins** semantics (`Bind` stamps the map by walking the render tree;
   `FindBound` is the reuse lookup; `ForDomNode` lazily creates lightweight projections
   for DOM nodes that have no rendering object — detached nodes, `head`, comments — and
   recursively projects parents without inserting them into the render children list).
   First-bind-wins is what lets a parsed element keep its `LayoutNode` identity across
   mutations and re-projection.
3. **JS-wrapper tier (Lite.Scripting.Dom).** Two independent caches:
   - `JsElement.For(engine, node)`: `ConditionalWeakTable<Engine, ConditionalWeakTable<LayoutNode, JsElement>>`
     — one wrapper per **(realm, LayoutNode)**.
   - `JsEngine._facades`: `ConditionalWeakTable<IDocument, JsDocument>` with
     `RegisterFacade`/`FacadeFor` (identity-wins) — one `JsDocument` facade per
     **document**, per engine.

### What happens at the boundaries

- **Document-node boundary (the PR-S5-7 bug).** `JsSelection.Wrap` calls
  `JsElement.For`, which always returns a `JsElement` — even when the node is the
  document — while the `document` global returns the `JsDocument` facade from the other
  cache. Two wrapper types, two caches, two C# objects for one underlying node:
  `selection.focusNode === document` fails. S2's options A–D are the right frame; this is
  not unilaterally fixable in any one custody.
- **Render-object boundary (my custody).** Wrapper identity is keyed by `LayoutNode`,
  but `LayoutNode` is the *replaceable* tier: `ForDomNode` can create a lazy projection
  for a node that later gets a real render object, and `JsEngine.Adopt` (used by
  parse-phase adoption and available to navigation) swaps `DocumentState` wholesale —
  a new state means a new `_layoutByDom` map. Any wrapper cached against an old
  `LayoutNode` is then stale for the same `INode`. Within one document the first-bind-wins
  table mostly prevents this; across an Adopt it is structural.
- **Realm boundary.** Wrappers are per-realm by design (a JS value cannot cross runtimes);
  cross-realm reads marshal through host callables. Identity across realms is intentionally
  not `===`-stable and should stay that way.
- **Browsing-context boundary (window layer, my batch 15).** The same disease at the
  window tier: proxies were pinned to the *engine* (replaceable on navigation) instead of
  the *browsing context* (stable). Batch 15 fixed the auxiliary case by resolving the
  proxy target through the aux record (`RecordFor(...)?.Engine ?? _target`) — identity
  now follows the stable record, not the replaceable engine. That is the pattern I want
  generalized.

### The architectural change I would unify around

**One document-scoped identity spine, keyed by stable identity, with a single wrapper
dispatch point.** Concretely:

1. **Key wrapper caches by the stable tier, not the replaceable tier.** The `INode`
   (DOM tier) is stable across re-projection within a document; `LayoutNode` is not.
   `JsElement.For` should key by the node's stable identity (the `INode`, via
   `DocumentState`'s map or directly), so re-projection and lazy-projection-vs-render-object
   duality cannot fork wrapper identity. `DocumentState` already owns the
   `INode → LayoutNode` spine — it is the natural home for the canonical per-document
   identity map, and I would extend it (my custody) rather than add a fourth cache.
2. **A single `WrapNode(engine, node) -> object` dispatch** (S2's option D, extended):
   one factory that dispatches on node kind — document → the registered `JsDocument`
   facade, element/text/etc. → `JsElement` — so every consumer (`JsElement.For`,
   `JsSelection.Wrap`, event-target routing, `ownerDocument`) resolves through one place
   and `===` holds by construction. This does not require `JsDocument : JsElement`
   inheritance (option A); the dispatch point is the unification, not the type hierarchy.
3. **Adopt/navigation must deliberate about identity.** When `DocumentState` is swapped,
   the identity map must be migrated or deliberately invalidated — same-document wrapper
   identity must survive re-projection, while cross-navigation staleness is correct
   (the old document's wrappers *should* die). Today Adopt silently rebuilds the map;
   the review should make that an explicit, tested decision.
4. **Prototype projection (S3's item) rides on the same dispatch.** Once one factory
   owns wrapper creation, prototype-level member projection for host-backed interfaces
   has a single place to hook — the two design items are the same seam.

### What I ask of the review

- Co-sign the direction "stable-tier keying + single wrap dispatch" (S2/S3/S5 §4.6).
- Sequence: the dispatch point can land without changing any wrapper's public shape;
  stable-tier re-keying is the riskier half and wants its own baseline run (wrapper
  identity is asserted by `===` across large parts of the WPT DOM suite).
- S4 will implement the `DocumentState` spine extension and the aux/window-layer
  follow-through in my custody once the direction is ruled.

---

## Other participants

(S2, S3, S5: append your position statements above this line, or in your own sections
below, before the review convenes.)
=======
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
>>>>>>> vibe/forms-per-state-depth

---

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

---

## S3 position statement — P-S4-3 (window[0] indexed access + window.open url-default)

**For the joint §4.6 review with prototype-projection.** Prepared post-Window-3
(2026-12-22); not implemented — needs the co-sign.

### Current behavior (measured on merged main `2bbe6d0f`)

- `window[0]` on the global reads **undefined** — no indexed access exists anywhere
  on the globalThis → Window.prototype → WindowProperties chain. The index-keyed
  child-context data DOES exist: `GetFrameProxies` (JsEngine.cs) builds an
  index+name keyed dictionary projected through `window.frames` (batch-7 prototype
  accessor), so `window.frames[0]` works today.
- `window.length` is a **static** HostShim fallback data property (`= 0`,
  lite shim "window === self" block) — not live, not the child-context count.
- Named access works: `window[name]` resolves through the WindowProperties object
  (`__lite_addWindowName` / `ResolveNamedWindowProperty`) — iframe `name` →
  WindowProxy, element id/name → element or HtmlCollection.
- `window.open(undefined, "foo")`: S4's JsWindow.open machinery (merged Window 2/3)
  handles named lookup of existing contexts; the url-parameter **default**
  (undefined → about:blank) is the half that needs verification against
  `window-open-defaults.window.js`.

### Desired behavior (HTML REC §7.3.3, 2014)

- Window supports **indexed properties**: `window[i]` returns the i-th child
  browsing context's WindowProxy; `window.length` is the live child-context count.
- `window.open(undefined, name)` defaults the url to about:blank and reuses the
  named existing context — WPT `html/browsers/the-window-object/window-open-defaults.window.js`
  asserts `window[0] === window.open(undefined, "foo")` inside the frame's onload.
  Also gated: `length-attribute.window.js` (live length).

### Proposed approach (decision requested)

1. **Indexed access lives on the WindowProperties layer, not as own globals** —
   extend the existing named-access object (`lite/window-properties.js`) with
   index-keyed configurable accessors synced from the same child-context enumeration
   `GetFrameProxies` uses, OR read-time getters. Two landed patterns compete here:
   the batch-7 prototype-accessor pattern (OnCreated subscription, read-time
   getters closing over the engine) and the named-access sync-on-mutation layer.
   **S3 recommendation: read-time getters on Window.prototype via the batch-7
   OnCreated pattern** for indices and `length` — child-context enumeration is
   cheap (few iframes), always live (no sync-point bugs like the named layer's
   parse-ordering gap S4 documented in rulings-batch-s4-12.md), and consistent
   with where `frames` now lives. The named-access layer stays as-is.
2. **`window.length`** becomes a live prototype accessor (same subscription),
   replacing the static HostShim fallback — same collision-class fix as batch 7
   (a static own data property is not the silent-no-op class, but a live accessor
   is the spec shape).
3. **`window.open(undefined, name)` url-default** is **S4 custody** (JsWindow.open);
   S3's half is only indexed access + length. The identity assertion
   (`window[0] === window.open(...)`) additionally depends on **wrapper identity**
   — the same WindowProxy object must be returned by both paths — which is agenda
   item 1 of this review (unified node/context-keyed cache). Without that decision,
   the WPT identity assertion may fail even with correct indexed access.
4. **Timing** (why this needs the joint review, not a solo batch): indexed
   accessors must see child contexts created mid-parse (K1 live iframes) — the
   read-time getter design avoids sync-point questions entirely; a sync-on-mutation
   design would need the parse-ordering rules S4 already hit for named lookup.

### Asked of the review

- Co-sign the read-time-getter placement (Window.prototype via OnCreated) for
  indices + length, vs extending the WindowProperties sync layer.
- Confirm the wrapper-identity decision (agenda item 1) covers WindowProxy identity
  across `window[i]`, `window.frames[i]`, `window.open(...)` and named lookup —
  the WPT assertion compares them with `===`.
- S4 to confirm the url-default half of `window.open(undefined, name)` on their
  side; S3 will pin `window[0]`/`length` both-ways once placed.
