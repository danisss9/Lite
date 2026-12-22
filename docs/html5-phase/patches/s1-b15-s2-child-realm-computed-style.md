# PATCH REQUEST s1-b15-s2-child-realm-computed-style → S2 (DOM bindings)

From: S1 (Parser & fork). Date: 2026-12-23. Batch: 15 (rulings-batch-s1-15.md R9/R11). Integrator routed pixel-length-attributes.html to S1 (primary) / S2 (secondary) on 2026-12-22; S1's primary half (the §14.3 pixel-length parsing + hint mappings) is landed in batch 15 — this request is the secondary half.

## Request

Diagnose and fix the child-realm computed-style read path projection. Three distinct gaps measured on WPT `html/rendering/pixel-length-attributes.html` (before-report `Lite.Conformance/artifacts/s1-b15-before.json`, completed:True; unchanged in `s1-b15-final.json`):

### Gap 1 — `ownerDocument.defaultView.getComputedStyle` is "not a function" on child documents

All 84 registered subtests fail with message `not a function`. The test's read is:
```js
function style(element) { return element.ownerDocument.defaultView.getComputedStyle(element); }
```
where `element` is `iframe.contentDocument.body` (the createIframe family sets the attribute on the parent-document iframe but asserts on the CHILD body). Contrast: WPT `iframe-body-margin-attributes.html` reads `iframe.contentWindow.getComputedStyle(win.document.body)` and gets REAL values (assertion messages like `marginTop expected "20px" but got "0px"` — see the same reports). So `contentWindow.getComputedStyle` works but `contentDocument.defaultView.getComputedStyle` does not — suspect `defaultView` on child documents projects null/a different facade than `contentWindow`. Please check identity/projection of `document.defaultView` vs `iframe.contentWindow` for child documents.

### Gap 2 — the page's script dies during the 5th test-family setup, so only 84 of 546 subtests ever register

The test loop calls `setup()` EAGERLY (outside `test()`). Only the 4 createIframe entries registered (4 × 21 values = 84 subtests, all named `<iframe marginwidth=...>`); the createFrame/createBody/img/object/input families never ran. The 5th entry (`createFrame`) does:
```js
let doc = ifr.contentDocument; let root = doc.documentElement;
while (root.firstChild) { root.firstChild.remove(); }   // <- suspect: ChildNode.remove() projection
```
S7 independently reported a "body of null" TypeError on this page (contentDocument null for a dynamically appended iframe). Either way the dynamic-iframe `contentDocument` projection and/or `ChildNode.remove()` needs a look. (Hypothesis, not verified — S1 did not debug the JS projection.)

### Gap 3 (related, S2+S7/S3) — JsComputedStyle used-value switch reads `_node.Box`

`JsComputedStyle.cs:44-57` reads margin-*/padding-*/border-*-width/width/height from `_node.Box`; child trees never get a layout pass on the headless path (see s1-b15-s7-child-page-layout.md), so even with Gap 1 fixed, child-element computed margins read 0px. Options: layout trigger for child trees (S7/S3) or a resolved-channel fallback when unlaid-out (S2's call — used-value semantics change).

### Related observation (routing, not a request)

`html/rendering/non-replaced-elements/the-page/iframe-marginwidth-marginheight.html` fails with `TypeError: cannot read property 'document' of undefined` at `window[0].document` — indexed child-window access (`window[0]`) is not projected. Same family as the known K1 `parent.frames[name]` named-access item. First-measured in S1's batch-15 after-run; not caused by batch 15 (the error fires before any margin assertion; S1's diff touches only Parser.cs hint plumbing).

## Why this matters

`pixel-length-attributes.html` is the WPT page that pins the REC §14.3 "maps to the pixel length property" algorithm for the whole marginwidth/marginheight/side-margin/border family — S1's batch-15 implementation is channel-correct (17 unit pins) but the page cannot measure it until these projection gaps close. ~546 subtests blocked.
