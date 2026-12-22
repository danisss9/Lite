# S1 batch 14 rulings — S2 patch request: fork element-factory casing (TAGNAME_CASE) → patch 022

Agent **S1 (Parser & fork)**. Branch `vibe/you-are-s1-parser-fork`, base `7c7ff908` (batch 13
landed). Written **before** any code change, per truth rule §4.6.

Scope: S2's patch request `docs/html5-phase/patches/s2-b1-s1-fork-tagname-casing.md` on
`vibe/createelementns-xml-matrix` (fork HTML element constructors hardcode `TagNames.*`
constants, discarding the caller's spelling; TAGNAME_CASE, 2 subtests). The request asks for
caller-spelling threading through the **HTML** factory; the measurement below shows the request
is half right — the loss class is real but its correct scope is the **SVG/MathML** factories,
while the HTML-namespace half of the request is a living-standard assertion that the 2014 REC
contradicts (post-target, no silent absorption).

Before-measurement (both reports `completed:True`, valid identity, clean tree, no runs in
flight during writes):

- `Lite.Conformance/artifacts/s1-b14-before.json` — 5 `dom/nodes` pages
  (`Document-createElementNS.html`, `Document-createElement.html`, `Element-tagName.html`,
  `Node-nodeName.html`, `DOMImplementation-createHTMLDocument.html`).
- `Lite.Conformance/artifacts/s1-b14-before2.json` — case matrix + tag-name matching pages
  (`case.html` 285 subtests, `Document-/Element-getElementsByTagName.html`,
  `Document-/Element-getElementsByTagNameNS.html`).

## 1. Evidence base

**WPT vendor repo git history** (lock `4fea7806`, local, authoritative):

- `dom/nodes/Document-createElementNS.html` "Upper-case HTML element" tests asserting
  `localName === "SPAN"` (preserved): introduced `aa53d47ae8` **2014-07-30**, unchanged since
  (`git log -S` finds exactly one commit touching the assertion).
- `dom/nodes/Element-tagName.html` SVG test ("tagName should not upper-case for SVG elements
  in HTML documents"; asserts `createElementNS(SVGNS,"SVG").tagName === "SVG"`,
  `"s:SVG" → "s:SVG"`, `"textPath" → "textPath"`): added `bb8e60071b` **2014-10-30**.
- `dom/nodes/case.js` (runner `case.html`, `is_html=true`): full case matrix.
  `test_create_element_ns` asserts `localName` **verbatim for all namespaces**; its name inputs
  are `abc/Abc/ABC/ä/Ä` — all **unknown** tag names, so they exercise the factories'
  *preserving fallback*, not the dictionary-hit path. `test_get_elements_tag_name` expects
  verbatim qualified-name matching for non-HTML namespaces and lowercased matching for
  HTML-ns-in-HTML-doc. History: 2013 origin, `2a84de2b3c` 2014-04-01, `484aa18c33` 2016-04-11
  ("Update for whatwg/dom@7fd852ae910e").
- `dom/nodes/Document-Element-getElementsByTagName.js:103` "HTML element with uppercase
  tagName never matches in HTML Documents": `createElementNS(HTMLNS,"I")` — `i` **is** a known
  tag, so this one *does* hit the HTML dictionary path.

**Spec text** (w3.org and github.com block automated fetch from this machine; citations taken
from search summaries of the dated documents, flagged here as secondhand):

- W3C **DOM4 WD 2014-07-10** (the draft current in the HTML 5.0 REC window) and W3C **DOM4 REC
  2015-11-19**: `createElementNS` contains the step «if namespace is the HTML namespace and the
  context object is an HTML document, set localName to ASCII lowercase».
- Current **WHATWG DOM**: validate-and-extract returns `localName` **verbatim**; no lowercasing
  step anywhere in `createElementNS` (removed after the REC window; browsers never implemented
  the step, which is why WPT has asserted preservation since 2014-07-30).
- Era-invariant rules (identical in the 2014 draft and today): the createElementNS lowercasing
  step and the `tagName`/`nodeName` uppercasing rule are **HTML-namespace-only**; for SVG,
  MathML and foreign namespaces `localName` is the verbatim post-validate-and-extract name and
  `tagName`/`nodeName` is the verbatim qualified name. `getElementsByTagName` matching is
  ASCII-case-insensitive only for HTML-ns elements in HTML documents, exact otherwise.
  `getAttributeNS`/`setAttributeNS` attribute names are exact-match in every era (the HTML
  lowercasing exceptions apply to the non-NS `setAttribute`/`getAttribute` on HTML elements in
  HTML documents only).

**Program precedent** (S2 `rulings-batch-s2-1.md`, the same createElementNS matrix): INVALID_NAME
(36 subtests) and NAMESPACE-a (24) ruled **post-target** because «the WPT file tracks the WHATWG
DOM living standard … the 2014 REC's DOM4 dependency references XML 1.0 5th ed. … Per truth rules
§4.6 «No silent absorption», these stay post-target with this citation. No code change». Truth
rules §4.6: «A later-spec assertion stays post-target with a citation; it never becomes a target
requirement because a pinned test asserts it.»

## 2. Rulings

| # | Case (measured before-state) | Ruling | Citation / mechanism |
|---|---|---|---|
| R1 | `Document-createElementNS.html` "Upper-case HTML element without/with a prefix" — first failing assertion `localName` expected "SPAN" got "span" (2 subtests); later assertions (`instanceof HTMLUnknownElement`) not reached | **post-target**, no code change | 2014-window DOM4 requires localName lowercased ("span") + `HTMLSpanElement` identity for `createElementNS(HTMLNS,"SPAN")` in an HTML document — exactly what the fork's hardcoded-constant constructors produce for known tags (dictionary `OrdinalIgnoreCase`; `TagNames.*` are the lowercase canonical forms). The WPT assertions track the later living standard (verbatim localName + `HTMLUnknownElement`). Same precedent as S2's INVALID_NAME/NAMESPACE-a. The `tagName` assertions in the same subtests ("SPAN"/"HTML:SPAN") are era-invariant targets and already pass on this tree via `84ba24d6` `Combine` uppercasing (HTML-ns + text/html → qualified name ASCII-uppercased). |
| R1b | `Document-/Element-getElementsByTagName.html` "HTML element with uppercase tagName never matches in HTML Documents" — fails at `t.localName === "I"` for `createElementNS(HTMLNS,"I")` (`i` is a known tag → dictionary hit → hardcoded "i"); 2 subtests | **post-target**, no code change | Same class as R1: every assertion in the subtest encodes the modern preserve-verbatim semantics for HTML-ns createElementNS (localName "I"; and the never-match expectations at lines 109–110 depend on that preserved name existing — under the 2014 REC the element's localName is "i" and `getElementsByTagName("i")` legitimately matches it). |
| R2 | `Element-tagName.html` "tagName should not upper-case for SVG elements…" — expected "SVG" got "svg" (line 17; lines 18–21 `s:SVG`/`textPath` not reached); `Node-nodeName.html` element nodeName test SVG case — expected "SVG" got "svg" | **target / engine** → patch 022 | Era-invariant REC rule: lowercasing/uppercasing are HTML-ns-only, so SVG-ns `localName`/`tagName`/`nodeName` are verbatim in **both** eras. `SvgElementFactory`'s dictionary (`OrdinalIgnoreCase`, 6 entries) routes "SVG" to `SvgSvgElement`, whose constructor hardcodes `TagNames.Svg`="svg" — information loss in the authority. Fallback path (`new SvgElement(document, localName, …)`) already preserves; `case.html` proves it (283/285, all unknown-name createElementNS entries pass). |
| R3 | `MathElementFactory` — identical pattern (6 entries: Mn, Mo, Mi, Ms, Mtext, AnnotationXml), no measured WPT failure on this tree | **target / engine** → patch 022 (same patch) | Same era-invariant citation as R2 + identical code pattern. Ruled on REC text; pinned by unit test (both-ways). README evidence notes the basis honestly (no direct WPT page measured for MathML casing). |
| R4 | `getElementsByTagName` interaction: with hardcoded lowercase SVG localNames, a `createElementNS(SVGNS,"Abc")` element was unfindable by its true qualified name and findable by the wrong one | **target**, fixed as a consequence of R2 | `JsElement.TagNameMatches` (`Lite/Scripting/Dom/JsElement.cs:3531`, S2 custody, read-only here) already implements the era-invariant rule: HTML-ns matches `qualified == AsciiLower(search)`, non-HTML namespaces compare `qualified == search` **verbatim**. Once the authority holds the verbatim name (R2), matching becomes spec-correct. `case.js test_get_elements_tag_name` pins this. |
| R5 | `case.html` `createElementNS` localName-verbatim assertions for the **HTML** namespace (name inputs `Abc`/`ABC`) | **post-target** (same citation as R1) — and notably **passing** on this tree | These inputs are unknown tags → factory fallback `HtmlUnknownElement(document, localName)` preserves verbatim, so the modern assertion passes *accidentally*. Recorded so a future HTML-factory change does not cite them as targets. |
| R6 | `case.html` `getAttributeNS Abc` / `getAttributeNS ABC` (null namespace) — `setAttributeNS(null,"Abc","test")` then `getAttributeNS(null,"abc")` expected null, got "test" (2 subtests) | **target / engine, NOT S1 custody** → routed to S2 (primary) + S7 | Root-caused: the fork stores the attribute verbatim (`Element.SetAttribute(ns,name,value)` → `new Attr(prefix, localName, …)`, no lowercasing) and looks up exact (`NamedNodeMap.GetNamedItem` uses `StringExtensions.Is` = `Ordinal`). The duplicate lowercased attribute comes from the projection mirror: `JsElement.setAttributeNS` (S2) writes `Node.Attributes[qualifiedName] = val` for null-ns, and `DomAttributeDictionary`'s setter (S7, `Lite/Models/DomAttributeDictionary.cs`) calls the **non-NS** `element.SetAttribute(name, value)`, which HTML-lowercases (`Element.cs:476`) — creating a second attribute "abc" in the authority that the exact lookup then finds. Each fork step is individually correct; the fix is to stop mirroring NS-aware writes through the non-NS path. Patch request to be filed by S1 to S2/S7 after this batch lands. |
| R7 | Non-casing failures observed in the before runs | **not S1 custody**, recorded for routing | `instanceof` brand checks (HTMLElement/HTMLSpanElement identity) and `Element-tagName.html` ownerDocument "not a function" subtests → S2 (fixed on their unmerged branch). `getElementsByTagNameNS` "Empty string namespace"/"Empty lists" (4 subtests) and HTMLCollection expando/`hasOwnProperty` semantics (6 subtests) → S2 (`JsElement.getElementsByTagNameNS`, `JsCollections`). `DOMImplementation-createHTMLDocument.html` characterSet windows-1252 vs UTF-8 (2) → encoding, S6/S8. `Document-createElement.html` 44 name-validation failures → post-target per S2's INVALID_NAME ruling (2014 XML 1.0 5th ed Name production). |

**Observation recorded, no action (out of batch scope):** for *unknown* HTML-ns names the fork
preserves verbatim (`createElementNS(HTMLNS,"Foo").localName === "Foo"` via the
`HtmlUnknownElement` fallback), where the 2014 DOM4 lowercasing step says "foo". No WPT test on
this tree pins either behavior for unknown HTML-ns names (`Document-createElement.html` "FOO"
passes in all three document contexts via the same fallback). Flagged for a future measured
batch; deliberately **not** changed here (zero-loss discipline: unmeasured changes to the HTML
factory are refused).

## 3. What patch 022 implements (and what it deliberately does not)

**Implements — SVG + MathML factories only; the HTML factory is untouched:**

1. `SvgElementFactory.cs`: `Creator` delegate gains a `String localName` parameter; the 6
   dictionary entries pass it through; `Create` invokes `creator(document, prefix, localName)`.
   Fallback unchanged.
2. The 6 `Svg*Element` constructors gain an optional trailing `String? localName = null` with
   `localName ?? TagNames.X` in the base call (base `SvgElement` already takes `String name`).
3. Same transform for `MathElementFactory.cs` + the 6 `Math*Element` constructors.
4. Consequence fixes (same patch, same rule): `SvgElement.Clone`/`MathElement.Clone` already
   pass the element's own `LocalName` to the factory, so clones of verbatim-cased elements now
   clone verbatim (previously re-hardcoded to the constant).

**Safety (verified before coding):** zero direct `new Svg*Element`/`new Math*Element` call sites
exist outside the two factories, so the optional parameter breaks nothing; every factory caller
routes through `Create(document, localName, prefix, flags)` — the HTML parser's foreign-content
path (`HtmlDocument.CreateSvgElement/CreateMathElement`) passes tokenizer-canonical interned
names, so `localName == TagNames.X` and parsed content is **byte-identical** in behavior;
`Document.CreateElementLocal` is called only from `JsDocument.cs:420` with HTML-ns-or-null, never
SVG/MathML. Only script `createElementNS` with non-canonical casing of a *known* SVG/MathML tag
changes behavior — exactly the R2/R3 target fix.

**Deliberately not implemented:** caller-spelling threading through the **HTML** factory
(S2's request item 1) — ruled post-target in R1/R1b/R5; and `Element.TagName` getter changes
(request item 2) — already landed by `84ba24d6` (`HtmlElement.Combine` uppercases the qualified
name for text/html documents; `Element-tagName.html` HTML subtests pass on this tree).

**Pins** (`Lite.Tests/Html5Batch14CasePreservationTests.cs`, both-ways oracle):
SVG `localName`/`tagName`/`nodeName` verbatim incl. prefix (`s:SVG` → tagName `s:SVG`) and
camelCase (`textPath`); MathML verbatim (`MN` → localName `MN`); clone preserves verbatim casing;
HTML-ns known-tag lowercasing **stands** per the 2014 REC (`createElementNS(HTMLNS,"SPAN")` →
localName `span` — documents the R1 ruling so a later living-standard absorption fails the pin
loudly); parsed `<svg>` content unaffected (localName `svg`).

## 4. Verification — measurement log (post-fix)

| run | report | result |
|---|---|---|
| after-run 1 (the 5 before pages) | `s1-b14-after.json`, completed:True | **2 fail→pass flips** — exactly the R2 targets: `Element-tagName.html` "tagName should not upper-case for SVG elements…" (incl. the previously unreached `s:SVG`/`textPath` assertions) and `Node-nodeName.html` "For Element nodes, nodeName should return the same as tagName" (page now 6/6). **0 pass→fail regressions, 0 changed messages** among still-failing subtests (R1/R1b HTML-ns subtests still fail with identical messages, as ruled). |
| after-run 2 (case matrix + matching pages) | `s1-b14-after2.json`, completed:True | **0 flips, 0 regressions, 0 changed messages** — `case.html` 285 subtests with the same 2 R6 `getAttributeNS` failures; the getElementsByTagName(NS) pages with the same R1b/R7 failures. Failure sets identical before/after, path-for-path. |
| `html5-parse` gate | `html5-parse-gate.json` | **1,891/1,891** — unchanged. |
| `html5-tokenizer` gate | `html5-tokenizer-gate.json` | **7,052/7,053** — unchanged (+1 runner-excluded U+FFFF-sentinel case, as always). |
| canary (`@artifacts/lanes/html5/canary.txt`, 199 paths, vs `A-pass.txt`) | `s1-b14-canary.json`, completed:True | **155/155 reviewed tests passed; baseline 58/58 in-scope passing paths held (0 regressed, 0 missing).** |
| units full | console | **1,320 passed / 0 failed** (1,314 batch-13 baseline + 6 new pins; the P1 post-Es2020Tests stall did not reproduce this run). |
| CSS cross-track gate (`--suite css21`, per S2's scope note and the README's standing rule) | `s1-b14-css21.json` | **52 passed / 0 failed / 0 unexpected-pass.** |
| lane cluster rerun (`@A.terms` vs `A-pass.txt`) | `s1-b14-cluster-partial.json` | **Partial, observational only** — stopped by PID after 35 min under 8-agent contention at 400/~2,053 pages (the same mark batch 12 recorded as inherently incomplete: "incomplete run 400/~2053"). Incremental evidence at stop: **154 banked paths held, 0 regressed**, 435 banked paths not yet run (the heavy scripting-1/syntax/webappapis timeout-burners). Killed mid-flight → `completed:False`, so not gate evidence; the zero-loss claim rests on the canary + gates + after-run diffs above, the same stack batch 13 closed on. |

Identity discipline held: no repo edits while any evidence run was in flight (ruling sheet,
README row, pins and patch request were written only between runs); every report used above
checked for `completed:True` + identity; the one killed run is labeled observational. Reports
are gitignored; the runner wrote them, no hand edits.

`Lite.AngleSharp/README.md` table row **022** landed in the fix commit with the WPT evidence
(Element-tagName.html `bb8e60071b` 2014-10-30; Node-nodeName.html; case.js verbatim-matching
rule; DOM4 HTML-ns-only citation) and the R1 post-target note for the HTML-ns half of S2's
request.
