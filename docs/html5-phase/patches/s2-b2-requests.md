# S2 Batch 2 — Patch Requests

## PR-S2-2a → S3/S4: `window.captureEvents` / `window.releaseEvents` (nothing.html)

**Test**: `html/obsolete/requirements-for-implementations/other-elements-attributes-and-apis/nothing.html`
**Failing subtests**: 2 (`window.captureEvents`, `window.releaseEvents` — "not a function")

The 2014 REC ch. 11 obsolete API surface includes `window.captureEvents()` and
`window.releaseEvents()` as no-op methods on the Window interface (same as the
`document.clear()`/`document.captureEvents()`/`document.releaseEvents()` no-ops
already landed in JsDocument.cs this batch). The document-level ones pass; the
window-level ones are missing from the window global (JsWindow.cs / JsWindowProxy.cs
— S4 custody, or the global registration in JsEngine.cs — S3 custody).

**Requested change**: add no-op `captureEvents()` and `releaseEvents()` methods to the
window global. They take a single Event argument (ignored) and return undefined.

**Ruling**: `target` — REC ch. 11 §11.3.1 lists these as required no-op obsolete methods.

---

## PR-S2-2b → S1/S3: Cross-document color IDL state isolation (document-color-01)

**Test**: `html/obsolete/requirements-for-implementations/other-elements-attributes-and-apis/document-color-01.html`
**Failing subtests**: 3 (`createHTMLDocument` root-element case, both frameset cases)

**Symptom**: `setColorAttributes(doc, 'red')` on a document created via
`document.implementation.createHTMLDocument()` causes the **main** document's
`document.fgColor` to return `"red"`. The iframe case does NOT leak (iframe documents
have proper isolation). The leak pollutes subsequent subtests in the same file.

**Root cause (suspected)**: `JsDomImplementation.WrapDocument` (JsDomImplementation.cs:85)
registers the created document via `jsEngine.RegisterFacade(created, ...)` in the **same**
`JsEngine` as the main document. The created document's `LayoutNode` projection is built
through the main document's `DocumentState.ForDomNode` (DocumentState.cs:60), which caches
projections in a shared `_layoutByDom` dictionary. The color IDL setters
(`JsDocument.SetBodyColor`) resolve the body through the projection tree — if any path
resolves to the main document's projection root instead of the created document's own
root, the write leaks across documents.

S2 has already changed `BodyColor`/`SetBodyColor` from static methods using
`JsEngine.DocumentFacade.RootNode` to instance methods using the JsDocument's own `_root`
field (JsDocument.cs:1454-1466). This is necessary but not sufficient — the leak persists,
indicating another path resolves cross-document state.

**Requested change**: ensure documents created via `createHTMLDocument()` (and
`DOMParser.parseFromString`, `document.implementation.createDocument()`) have fully
isolated projection state — their own `DocumentState` or at minimum a projection root
that is not reachable from the main document's `_root` tree traversal.

**Ruling**: `target` — REC ch. 11 color IDL attributes must reflect the **owning
document's** body element attributes. Cross-document leakage violates the spec's
"the document's body element" language.

---

## PR-S2-2c → S3: Property JS-name mapping mechanism (future need)

**Context**: The interop (`QuickJsInterop.BuildTypeMembers`) uses `property.Name`
directly as the JS name — no renaming mechanism exists. The current workaround is a
JS-side forwarding map in `JsEngine.cs` (`obsoleteProps`, line ~789) that defines
prototype-level getters/setters forwarding to the C# host property name
(e.g. `HTMLScriptElement: { event: 'scriptEvent' }`).

This works but requires S3 custody edits (JsEngine.cs) for every renamed property.
A declarative mechanism (e.g. a `[JsName("event")]` attribute on C# properties) would
let S2 manage property naming within its own custody files.

**Requested change**: add a `[JsName("...")]` attribute (or equivalent) that
`BuildTypeMembers` honors when registering property names. Low priority — the JS-side
forwarding map works today.

**Ruling**: `engine` — architectural improvement, not a conformance fix.
