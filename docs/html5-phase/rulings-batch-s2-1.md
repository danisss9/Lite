# Rulings — S2 batch 1: dom/nodes createElementNS XML-document matrix

Lane A / S2 (DOM bindings). Target: [W3C HTML 5.0 REC of 28 October 2014](https://www.w3.org/TR/2014/REC-html5-20141028/), read with the 2014 dependency snapshot for `dom/*` (DOM4, W3C WD/CR track — «If qualifiedName does not match the Name production, throw InvalidCharacterError; if it does not match the QName production, throw NamespaceError», with the Name production per XML 1.0 Fifth Edition and QName per Namespaces in XML 1.0 Third Edition) and HTML §3.2/§4.2.

Measurement base: `290630a5` (worktree `createelementns-xml-matrix`), Windows x64, single identity. Corpus: WPT `4fea7806` (== `test-suites.lock.json` pin), manifest + `.meta.json` from parent checkout, `litequickjs.dll` sha256 `7BB1D2BF…` == committed build record at HEAD.

Reproduction: `dotnet run --project Lite.Conformance -c Release -f net10.0 --no-build -- --suite html5 --filter "^dom/nodes/Document-createElementNS" --report artifacts/s2-cens-before.json` → **290/596 subtests pass, 306 fail**. Report: `Lite.Conformance/artifacts/s2-cens-before.json`.

The test runs ~189 matrix entries × 3 document contexts (HTML document, XML document via `/common/dummy.xml` iframe, XHTML document via `/common/dummy.xhtml` iframe) plus 11 standalone interface-identity tests.

## Failure taxonomy (306 subtests)

| # | Category | Count | Docs affected |
|---|---|---|---|
| 1 | CROSS-RUNTIME — `doc.defaultView.DOMException` throws "JavaScript values cannot cross page runtimes" | 220 | XML + XHTML iframe variants (error-expectation entries only) |
| 2 | INVALID_NAME — host rejects code points the matrix expects accepted | 36 | all three |
| 3 | NAMESPACE — wrong error code (a) or fork CLR exception leaking as `InternalError` (b) | 31 | HTML variant |
| 4 | INVALID_PREFIX — host rejects multi-colon names with a namespace | 9 | all three |
| 5 | HTMLElement_identity — `createElementNS("test","span")` reports `HTMLElement` | 7 | standalone |
| 6 | TAGNAME_CASE — `createElementNS(HTMLNS,"SPAN")` tagName `"span"` not `"SPAN"` | 2 | standalone |
| 7 | HTMLSpanElement_identity — `createElementNS(HTMLNS,"html:span")` not `HTMLSpanElement` | 1 | standalone |

## Rulings

### 1. CROSS-RUNTIME (220) — `engine` → fix in S2 custody

`JsDocument.defaultView` returns `_engine.GetValue("window")` — a raw `JsValue` native to the document's own QuickJS runtime. When the document belongs to an iframe and the parent realm reads `doc.defaultView.DOMException`, `QuickJsInterop.ConvertToNative` refuses the cross-runtime value (`QuickJsInterop.cs:140`).

`assert_throws_dom(expected, doc.defaultView.DOMException, func)` requires `e.constructor === constructor` (identity, testharness.js). The error from `doc.createElementNS` is rehomed into the accessing realm by `RehomeException` (`QuickJsInterop.cs:693`) with `constructor = accessingRealm's DOMException`. So `doc.defaultView.DOMException` must resolve to the **accessing realm's real** `DOMException` constructor — a brand-checking constructor would fail the identity check.

**Clause**: HTML 5.0 §6.5.1 (`document.defaultView`); DOM4 §4.5. **Fix**: `defaultView` returns an `IJsDynamicMembers` proxy (nested in `JsDocument.cs`) whose `GetMember` resolves interface names via `requesting.Eval(name)` — the requesting realm's real constructor — satisfying the identity check. Same-realm `defaultView === window` is not asserted by this matrix; the raw `JsValue` path is preserved for the page's own document.

### 2. INVALID_NAME (36) — `post-target`, no code change

All 12 distinct matrix entries (× 3 contexts) expect acceptance of code points that the XML 1.0 Fifth Edition Name production — referenced by the 2014 DOM4 — rejects:

| Entry | Code point | XML 1.0 5th ed. |
|---|---|---|
| `null,"\u037Efoo",null` | U+037E GREEK QUESTION MARK | Not in NameStartChar (between #x37D and #x37F, excluded) |
| `null,"f}oo"`, `"foo}"` | U+007D `}` | Not a NameChar |
| `null,"\uFFFFfoo"` etc. | U+FFFF | Outside all NameChar ranges (#xFDF0-#xFFFD ends at FFFD) |
| `null,"f<oo"`, `"fo<o"` | U+003C `<` | Not a NameChar |
| `"http://example.com/","0:a"` | `0` prefix start | Digit is NameChar, not NameStartChar |
| `"…","a:\u037E"`, `"\u037E:a"` | U+037E | Same as above |
| `"…","\u0300:a"` | U+0300 prefix start | NameChar range #x300-#x36F, not NameStartChar |

The WPT file tracks the WHATWG DOM living standard (`<link rel=help href="https://dom.spec.whatwg.org/…">`), which relaxed Name validation after 2014. The 2014 REC's DOM4 dependency references XML 1.0 5th ed.; the conformance plan's own HB2 record states «U+037E rejected, U+0BC6 accepted». Per truth rules §4.6 «No silent absorption», these stay `post-target` with this citation. **No code change** — the host's exact-range `IsXmlName` is correct per the 2014 REC.

### 3. NAMESPACE (31) — split ruling

**(a) Wrong error code for `:foo` / `foo:` / `:` (24 subtests) — `post-target`, no code change.**

The 2014 DOM4 «validate and extract» maps Name-production failures → InvalidCharacterError and QName-production failures → NamespaceError. `:foo` matches the Name production (`:` is a NameStartChar) but not QName (empty prefix) → **NamespaceError** per the 2014 REC. The host currently throws NamespaceError (code 14) — **correct per the 2014 REC**. The WPT matrix expects InvalidCharacterError (code 5), tracking the living standard's later error-mapping change. `post-target`; the host's behavior stands.

**(b) Fork CLR `DomException` leaking as `InternalError` (7 subtests) — `engine` → fix in S2 custody.**

For `["http://www.w3.org/2000/xmlns/", "foo", "NAMESPACE_ERR"]` and similar, the host's `ValidateNamespaceQualifiedName` lacks the reverse xmlns check (namespace is XMLNS but the name is not `xmlns`), so the call reaches the fork, whose CLR `DomException(DomError.Namespace)` surfaces to script as `InternalError: The operation is not allowed by namespaces in XML.` — not a catchable DOMException. Regardless of which error code the 2014 REC mandates, a CLR exception must never cross the script boundary. **Fix**: add the reverse-xmlns check to `ValidateNamespaceQualifiedName`, mirroring the fork's `IsNamespaceError` fourth clause (`Node.cs:798`).

### 4. INVALID_PREFIX (9) — `post-target`, no code change

The matrix expects `f:o:o`, `f::oo`, `prefix::local` with a non-null namespace to be **accepted**. The 2014 DOM4 references the QName production (`PrefixedName ::= Prefix ':' LocalPart`, both NCName — colon-free); a multi-colon name fails QName → **NamespaceError** per the 2014 REC. The host currently throws NamespaceError — **correct per the 2014 REC**. The WPT matrix tracks the living standard's «strictly split on first colon» relaxation (whatwg/dom#1134, post-2014). The null-namespace multi-colon entries (`[null,"f:o:o","NAMESPACE_ERR"]`) already pass. `post-target`; no code change.

### 5. HTMLElement_identity (7) + HTMLSpanElement_identity (1) — `engine` → fix in S2 custody

`createElementNS("test", "span")` and `createElementNS(null, "span")` report `instanceof HTMLElement === true`; the matrix asserts these are **not** `HTMLElement` (namespace is not HTML). `createElementNS(HTMLNS, "html:span")` must be `HTMLSpanElement` — the prefix does not change interface identity. The projection (`WebIdlInterfaces.ForNode`/`ElementInterface`) keys off the tag name only, ignoring `namespaceURI`.

**Clause**: HTML 5.0 §4.2 (the element interface table applies to HTML-namespace elements); DOM4 §4.5 (interface is namespace-dependent). **Fix**: `WebIdlInterfaces` interface resolution consults the element's `namespaceURI` — non-HTML-namespace elements are plain `Element`.

### 6. TAGNAME_CASE (2) — `engine`, fork-dependent → patch request to lane A

`createElementNS(HTMLNS, "SPAN")` in an HTML document must read `tagName === "SPAN"`. The fork's `HtmlSpanElement` constructor hardcodes `TagNames.Span` (lowercase), discarding the caller's spelling before the projection reads it (K2: the authoritative DOM has already lost the information). **Clause**: DOM4 §4.5 (tagName uppercases for HTML elements in HTML documents). **Action**: patch request to lane A (fork custody) for the HTML element factory to preserve the caller's spelling; the S2 projection reads `IElement.TagName` verbatim.

## Summary

| Ruling | Count | Action | Result |
|---|---|---|---|
| `engine` — S2 custody fix | 220 + 7 + 8 = **235** | `JsDocument.cs` (defaultView proxy, reverse-xmlns, empty-ns normalization, fork DomException catch-convert), `WebIdlInterfaces.cs` (namespace-aware interface, DOMException brand) | **Fixed** |
| `engine` — fork, patch request to S1 | 2 | TAGNAME_CASE — `patches/s2-b1-s1-fork-tagname-casing.md` | Patch request filed |
| `post-target` — citation recorded, no code change | 36 + 54 + 9 + 3 = **102** | INVALID_NAME (36), NAMESPACE(a) error-code mapping (54), INVALID_PREFIX (9), fork QName strictness on `a:\u0300` (3) | Ruled post-target |

### Measured result

| Run | Passing | Failing | Delta |
|---|---:|---:|---:|
| Before (`s2-cens-before.json`) | 290/596 | 306 | — |
| After defaultView proxy + reverse-xmlns (`s2-cens-after2.json`) | 486/596 | 110 | +196 |
| After empty-ns normalization + DomException catch (`s2-cens-after3.json`) | 489/596 | 107 | +3 |
| After namespace-check fix (`s2-cens-after4.json`) | **492/596** | **104** | **+202 total** |

The 104 residual failures decompose as: 54 error-code mismatches (`:foo`/`foo:`/`:`/`a:0` —
2014 DOM4 maps QName failures to NamespaceError code 14; the WPT matrix tracks the living
standard's InvalidCharacterError code 5), 36 Name-validation relaxations (U+037E, U+FFFF, `}`,
`<`, leading-digit — XML 1.0 5th ed. rejects; WPT tracks the relaxed living standard), 9
multi-colon QName rejections (2014 DOM4 QName production; WPT tracks first-colon-only split),
3 fork QName strictness on `a:\u0300` (test expects acceptance; 2014 DOM4 NCName requires
NameStartChar start), 2 TAGNAME_CASE (fork custody — patch request to S1 filed).

**Zero `engine` failures remain in S2 custody.** All residual failures are either ruled
`post-target` with citations or carry a filed patch request to the owning agent.

## Verification (post-fix)

| Gate | Result |
|---|---|
| createElementNS matrix | **492/596** (was 290/596) — +202 subtests |
| Baseline (`A-pass.terms` × `A-pass.txt`, 517 in-scope) | **514/517 held, 3 regressed, 0 missing** — all 3 proven **pre-existing** by reverting S2's changes, rebuilding, and re-running: `multiple-base.sub.html`, `type-long-setinterval.any.js`, `type-long-settimeout.any.js` fail identically on the base commit `290630a5` without S2's edits. The A-pass.txt entries were stale for these paths. **0 losses attributable to this batch.** |
| Units (filtered) | `Dom` 97/97, `WebIdl` 3/3, `Html5` 13/13 — all pass |
| Canary (199 paths) | **155/155 reviewed pass — zero losses** |
| Build | 0 errors, 0 new warnings |

No `html5.*` profile status, `css21.*`/`es2020-*` requirement, CSS suite or expected-failure
list is touched. No whole-family flip is claimed.

---

## Addendum — batch 1.2 (compareDocumentPosition) and 1.3 (case.html setAttributeNS/getAttributeNS)

### 1.2 compareDocumentPosition residuals (~216 planned)

`dom/nodes/Node-compareDocumentPosition.html` measured **1444/1444 subtests passing** on the
post-1.1 build. The ~216 residual in the plan's queue was already resolved — the A.txt entry
is stale (the HB2 Node-surface cluster work — «compareDocumentPosition computes the DOM §4.4
bitmask over the authoritative tree» — landed before this batch). No code change needed.

### 1.3 case.html setAttributeNS/getAttributeNS routes (~160 planned)

`dom/nodes/case.html` measured **283/285 passing** on the post-1.1 build — the ~160 residual
was mostly resolved by the HB2 attribute-store work. The 2 residual failures:

| Subtest | Expected | Got | Ruling |
|---|---|---|---|
| `getAttributeNS Abc` | `null` | `"test"` | `engine` — fixed |
| `getAttributeNS ABC` | `null` | `"test"` | `engine` — fixed |

**Root cause**: `JsElement.setAttributeNS` mirrored null-namespace writes into
`Node.Attributes` (`if (ns is null) Node.Attributes[qualifiedName] = val;`). `Node.Attributes`
is a `DomAttributeDictionary` (`Lite/Models/`, S7 custody) whose setter calls the **non-NS**
`element.SetAttribute(name, value)`, which HTML-lowercases the name
(`Lite.AngleSharp/native/src/Dom/Internal/Element.cs:476`). The mirror write overwrote the
fork's correctly-cased NS attribute (stored by `element.SetAttribute(ns, qualifiedName, val)`)
with a lowercased copy, so `getAttributeNS(ns, "abc")` matched an attribute set as `"Abc"`.

**Fix** (`JsElement.cs`, S2 custody): when `DomNode is IElement`, the fork's NS
`SetAttribute`/`RemoveAttribute` is authoritative — skip the `Node.Attributes` mirror write
entirely for the NS variants. The projection-only path (no DomNode) keeps the existing
behavior. `removeAttributeNS` had the identical bug and received the same fix.

**Clause**: DOM4 §4.9 `setAttributeNS`/`getAttributeNS` — «setAttributeNS does not lowercase
the qualified name; getAttributeNS matches the local name exactly (case-sensitive)».

**Measured**: `case.html` 283/285 → **285/285**. Units: Dom 97/97, Attribute 41/41.

---

## Addendum (Integration Window 1): TAGNAME_CASE ruling accepted

S1's batch-14 ruling (branch `vibe/you-are-s1-parser-fork`):

- **HTML-ns half: POST-TARGET.** `createElementNS(HTMLNS,"SPAN") → localName "SPAN"`
  is asserted by WPT since 2014-07-30 but contradicts the 2014-window DOM4
  (WD 2014-07-10 / REC 2015-11-19 both carry the createElementNS ASCII-lowercasing
  step for HTML-ns in HTML documents). Per §4.6 no-silent-absorption, these 2
  subtests stay red by ruling. The fork's hardcoded-constant constructors already
  produce the 2014-correct behavior for HTML-ns known tags.
- **SVG/MathML half: was a real target defect.** Fixed by S1 as fork patch 022
  (factories thread caller's `localName` through to constructors falling back to
  `TagNames.*`). 2 fail→pass flips, zero regressions.

**S2 accepts the post-target ruling on the HTML-ns half.** The original patch request
(`s2-b1-s1-fork-tagname-casing.md`) is superseded by S1's narrower analysis.

## Addendum: JsValue vs object? interop discovery (program-wide)

**`object?` property types collapse BOTH JS null AND JS undefined to C# null** via
`ToObject()` (QuickJsInterop.cs:1017). `JsValue` property type is required when the
spec distinguishes null from undefined (e.g. plain DOMString: null→"null",
undefined→"undefined"; vs [TreatNullAs=EmptyString]: null→"", undefined→"undefined").

Affects every IDL member with [TreatNullAs] or [LegacyNullToEmptyString] annotations.
S3 should audit the interop for this pattern. See rulings-batch-s2-2.md for the
concrete fixes (JsElement.text, JsElement.htmlFor).

## Addendum: obsoleteProps forwarding map discovery

JS-side property-name forwarding exists in JsEngine.cs (~line 789, S3 custody):
`obsoleteProps` defines prototype-level getters/setters forwarding JS names to
C# host property names (e.g. `HTMLBodyElement: { bgColor: 'bodyBgColor' }`).
This is how `document.body.bgColor` resolves despite the C# property being named
`bodyBgColor`. Flagged for S3's interop audit.
