# S2 Batch 4 — Patch Request to S4: Dynamic document base URL from <base> element

## Context

S6-P5 (href getter/protocol fixes) is partially implemented in JsElement.cs. The
href getter now returns the raw attribute value on parse failure (WPT failure-case
behavior), and protocol returns ':' on failure. The `<base>` element's href IDL
attribute now stores the attribute value.

However, ~500 remaining url/a-element subtest failures all stem from one root cause:
**`DocumentState.BaseUrl` is fixed at construction and never updated by `<base>`
elements.**

## Evidence

`Lite/Models/DocumentState.cs:20`: `internal string BaseUrl { get; } = baseUrl;`
— a get-only property set once at construction (JsEngine.cs:331).

WPT url/a-element.html tests do:
```javascript
function setBase(base) {
  document.getElementById("base").href = base;  // sets <base href="...">
}
// Then creates <a> elements and checks URL resolution against that base
```

Since `DocumentState.BaseUrl` never changes, all relative URL resolution uses the
document's address (the test server URL `http://127.0.0.1:PORT/...`) instead of the
`<base>`-specified URL.

## Measured impact (post-S2-href-fix, new main f4c48af1)

| Test | Failures | Root cause |
|------|----------|------------|
| url/a-element.html?include=file | 88/138 | `<base href="file:///tmp/mock/path">` ignored — resolves against http://127.0.0.1 |
| url/a-element.html?include=mailto | 2/15 | `<#x>` against `<mailto:x@x.com>` resolves to page URL |
| url/a-element.html?exclude=(file\|javascript\|mailto) | 410/889 | `<base href="http://example.org/foo/bar">` ignored |
| url/a-element-origin.html | ~200/409 | origin computed against wrong base |

## Requested change

`DocumentState.BaseUrl` must dynamically reflect the first `<base href>` element
in the document (HTML 5.0 §4.2.3 "the document base URL"):

1. When a `<base>` element's href attribute is set/changed, update the document
   base URL (if this is the first `<base>` with href in tree order)
2. When a `<base>` element is inserted/removed, re-evaluate the document base URL
3. `JsEngine.DocumentBaseUrl` (JsEngine.cs:63) should read the dynamic value

The `<base>` href IDL setter in JsElement.cs (S2 custody) now stores the attribute
correctly — the missing piece is the DocumentState update mechanism.

## Also noted for S6 (JsUrl custody)

Empty string `""` against `about:blank` should fail URL parsing (WPT expects
`assert_unreached` when it doesn't fail). Currently S6's JsUrl accepts it.
1 failure each in the javascript and mailto variants.

## Ruling

`target` — HTML 5.0 §4.2.3 normatively defines the document base URL as being
affected by `<base>` elements. The current fixed-at-construction behavior
contradicts the spec.
