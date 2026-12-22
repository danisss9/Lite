# S2 Batch 2 — Ruling Sheet: Obsolete Document/Element IDL (REC ch. 11)

## Scope
S7's patch request: obsolete Document IDL members (REC ch. 11) that rendering/obsolete
tests read. Cluster: `html/obsolete/requirements-for-implementations/other-elements-attributes-and-apis/`.

## Rulings

### document-applets.html — `target`
REC ch. 11 §11.3.2: `document.applets` must return an empty `HTMLCollection`.
**Fix**: added `applets` property returning empty `JsHtmlCollection` (JsDocument.cs).
**Result**: 1/1 PASS.

### document-color-02.html — `target`
REC ch. 11: `document.fgColor/bgColor/linkColor/vlinkColor/alinkColor` are
`[LegacyNullToEmptyString]` — setting `null` stores `""`, not `"null"`.
**Fix**: changed property type from `string` to `object` so interop `ConvertArgument(typeof(object))`
routes JS null → C# null via `ToObject()` instead of `AsString()` → `"null"`.
**Result**: 7/7 PASS (was 0/7).

### document-color-03.html — `target`
Same `[LegacyNullToEmptyString]` semantics on `HTMLBodyElement.text` (body's `text`
content attribute). The C# `JsElement.text` property is `string` typed, so JS `null`
was DOMString-converted to `"null"` before reaching the setter.
**Fix**: changed `JsElement.text` to `JsValue` type. The setter distinguishes
`value.IsNull()` (→ `""` for BODY per [TreatNullAs=EmptyString]) from
`value.AsString()` (→ `"null"`/`"undefined"` for the textContent-alias path on
non-BODY elements, which is plain DOMString).
**Result**: 7/7 PASS (was 6/7).

### document-color-04.html — `target` (no change needed)
Uses `setAttribute` directly, not IDL setters. Already passing (6/6).

### document-color-01.html — mixed
- **iframe root-element case**: `target`. `doc.replaceChild(...)` was missing on
  JsDocument (DOM §4.4 Node.replaceChild at the document level).
  **Fix**: added `JsDocument.replaceChild(newNode, oldNode)` with document-level
  hierarchy constraints (one document element, one doctype).
  **Result**: PASS (was FAIL "not a function").
- **createHTMLDocument root-element case**: `engine` (cross-custody).
  Color IDL writes on a `createHTMLDocument()`-created document leak into the main
  document's body attributes. S2 changed `BodyColor`/`SetBodyColor` from static
  methods using `JsEngine.DocumentFacade.RootNode` to instance methods using the
  JsDocument's own `_root` — necessary but not sufficient. The leak path is in the
  shared `DocumentState`/`JsEngine` architecture (S1/S3 custody).
  **Patch request**: PR-S2-2b filed.
- **frameset cases**: `engine` (collateral of the above). These passed before the
  `replaceChild` fix only because the createHTMLDocument subtest failed early
  ("not a function") and never reached `setColorAttributes`. Now that the test
  progresses further, the pre-existing cross-document leak is exposed.

### script-IDL-event-htmlfor.html — `target`
REC ch. 11: `HTMLScriptElement.event`/`htmlFor` are plain `DOMString` (no
`[TreatNullAs=EmptyString]`) — `null` → `"null"`, `undefined` → `"undefined"`.
- `event` was already correct (`scriptEvent` is `string` typed, mapped via JsEngine.cs
  `obsoleteProps` forwarding).
- `htmlFor` was `object?` typed — `ToObject()` collapses both JS null and undefined to
  C# null, so both stored `""`.
  **Fix**: changed `JsElement.htmlFor` to `JsValue` type. Setter uses
  `value.IsNull() ? "null" : value.IsUndefined() ? "undefined" : value.AsString()`.
  Getter wraps returns in `JsValue` (implicit string conversion, `JsValue.FromObject`
  for the OUTPUT JsClassList case, `JsValue.Undefined` for non-covered elements).
**Result**: 5/5 PASS (was 3/5).

### nothing.html — mixed
- `document.clear`/`captureEvents`/`releaseEvents`: `target`. REC ch. 11 no-op methods.
  **Fix**: added to JsDocument.cs. **Result**: 3/3 PASS.
- `window.captureEvents`/`releaseEvents`: `target` but **S3/S4 custody** (window global).
  **Patch request**: PR-S2-2a filed.

### document-all.html — `target` (no change)
Already passing (2/2).

## Summary
| Test | Before | After | Delta |
|------|--------|-------|-------|
| document-applets | 0/1 | 1/1 | +1 |
| document-color-01 | 4/6 | 3/6 | -1 (see rulings) |
| document-color-02 | 0/7 | 7/7 | +7 |
| document-color-03 | 6/7 | 7/7 | +1 |
| document-color-04 | 6/6 | 6/6 | 0 |
| script-IDL-event-htmlfor | 3/5 | 5/5 | +2 |
| nothing.html | 3/5 | 3/5 | 0 (window.* blocked on S3/S4) |
| **Total subtests** | **22/37** | **32/37** | **+10** |

The color-01 net -1 is: iframe case +1 (replaceChild fix), createHTMLDocument case 0
(still failing, different reason), frameset cases -2 (collateral exposure of pre-existing
cross-document leak, PR-S2-2b). Excluding the cross-custody leak, the batch is +12.

## Verification
- Units: Dom 97/97, Attribute 41/41, WebIdl 3/3 — all pass.
- Canary (`^dom/nodes/Document-` + `^dom/nodes/Element-c`): baseline held, 0 regressions.
- createElementNS residual: 104/596 (unchanged from batch 1 — no regression).
- Obsolete cluster: 17/26 tests pass (up from 5/9 in the initial targeted run).

## Files changed
- `Lite/Scripting/Dom/JsDocument.cs`: applets/anchors/embeds/plugins/clear/captureEvents/
  releaseEvents (from previous uncommitted state); `replaceChild` added; `BodyColor`/
  `SetBodyColor` changed from static (JsEngine.RootNode) to instance (_root) methods;
  fgColor/bgColor/linkColor/vlinkColor/alinkColor changed to `object` type.
- `Lite/Scripting/Dom/JsElement.cs`: `text` changed from `string` to `JsValue`;
  `htmlFor` changed from `object?` to `JsValue`.
- `docs/html5-phase/patches/s2-b2-requests.md`: PR-S2-2a (window.captureEvents),
  PR-S2-2b (cross-document color isolation), PR-S2-2c (JsName attribute mechanism).
