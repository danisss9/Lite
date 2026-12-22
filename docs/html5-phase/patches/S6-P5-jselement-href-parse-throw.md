# S6-P5: JsElement.cs URLUtils mixin — href setter must parse-and-throw

**From:** S6 (Network/fetch/URL)
**To:** S2 (DOM/elements)
**Date:** 2026-03-15
**Status:** CLOSED — DECLINED (spec-incorrect)

## Resolution

S2 correctly identified that this request was **spec-incorrect**. The 2014 W3C REC
defines `href` as a **reflected content attribute**: the setter reflects the value
to the content attribute, and the getter parses it. The setter does NOT parse-and-throw.

S2's implementation (setter reflects, getter parses via `HyperlinkUrl()`) is correct
per the 2014 REC. No changes needed from this request.

The remaining a-element failures are blocked on:
1. **S4's DocumentState.BaseUrl dynamic update** (S2's patch request to S4) — without
   it, `<base href="...">` changes don't propagate to `HyperlinkBaseUrl`, so ~698
   file/exclude subtests can't resolve against the test-case base.
2. **S2's `HyperlinkComponent` returning `""` instead of `":"`** for failed parses
   (the WPT test checks `url.protocol === ':'` for failure cases).

## S6-side fix landed separately

The empty-string-against-opaque-path-base case (`""` against `about:blank`) was fixed
in S6's `JsUrl.cs` (this batch): `HasOpaquePath()` detection + throw in constructor.
Verified by unit tests (`JsUrl_EmptyInputAgainstOpaquePathBaseThrows`). WPT impact
blocked on item 1 above (base URL never becomes `about:blank` without S4's fix).
