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
