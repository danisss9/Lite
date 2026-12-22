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
