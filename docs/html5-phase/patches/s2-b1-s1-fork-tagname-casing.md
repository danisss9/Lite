# Patch request: S2 → S1 — fork HTML element factory must preserve caller's spelling

**Date**: 2026-12-22
**From**: S2 (DOM bindings)
**To**: S1 (Parser & fork — `Lite.AngleSharp/**` custody)
**Batch**: S2 batch 1 (dom/nodes createElementNS matrix)

## Ruling (three-lane plan §4.1 format)

**Clause**: DOM4 §4.5 `Document.createElementNS` — «the element's `tagName` is its qualified
name, uppercased if the element is in the HTML namespace and its node document is an HTML
document». HTML 5.0 REC §3.2.2.

**Failing assertion**: `dom/nodes/Document-createElementNS.html` standalone tests:

```js
var element = document.createElementNS(HTMLNS, "SPAN");
assert_equals(element.tagName, "SPAN");   // got "span"
assert_equals(element.localName, "SPAN"); // got "span"

var element = document.createElementNS(HTMLNS, "html:SPAN");
assert_equals(element.tagName, "HTML:SPAN"); // got "span"
```

**Why the shared file must change**: the fork's HTML element constructors hardcode the
interned lowercase tag constant instead of preserving the caller's spelling.
`HtmlSpanElement(Document owner, String? prefix = null) : base(owner, TagNames.Span, prefix)`
(`Lite.AngleSharp/native/src/Html/Dom/HtmlSpanElement.cs`) discards the `localName` argument
the factory received. The same pattern applies to every `Html*Element` constructor that takes
only `(owner, prefix)` and passes a `TagNames.*` constant to `base`.

The authoritative DOM has therefore already lost the caller's casing before the S2 projection
(`JsElement.tagName` → `IElement.TagName` → `NodeName`) reads it. K2 forbids the projection
from reconstructing information the authority discarded — the fix belongs in the fork.

**Evidence**: S2 batch 1 ruling sheet `docs/html5-phase/rulings-batch-s2-1.md` §6;
before/after reports `Lite.Conformance/artifacts/s2-cens-before.json` (306 fail) →
`s2-cens-after4.json` (104 fail, of which these 2 TAGNAME_CASE subtests).

**Requested change**: thread the caller's `localName` (and `prefix`) through the HTML element
factory so `NodeName` reflects the qualified name as passed, with the HTML-document uppercase
rule applied at the `TagName` getter (not by lowercasing at construction). Concretely:

1. `HtmlElementFactory.Create(document, localName, prefix)` already receives the caller's
   spelling — pass it through to the element constructors instead of letting each constructor
   substitute its `TagNames.*` constant.
2. `Element.TagName` (currently `=> NodeName`) should uppercase when
   `NamespaceUri == NamespaceNames.HtmlUri` and `Owner.ContentType` is `text/html`, per DOM4
   §4.5 — this also fixes the parsed-element path uniformly.

**Scope note**: this changes `NodeName`/`TagName` for every HTML element, so S1 should run the
`html5-parse` and `html5-tokenizer` gates plus the CSS canary before landing — the projection
(`DocumentState.ForDomNode`) uppercases `element.TagName` for the LayoutNode tag, so a change
in `TagName` casing propagates into layout tag matching.

**S2 side**: no S2 custody file needs to change for this fix; `JsElement.tagName` already
reads `IElement.TagName` verbatim.
