# S6-P5: JsElement.cs URLUtils mixin — href setter must parse-and-throw

**From:** S6 (Network/fetch/URL)
**To:** S2 (DOM/elements)
**Date:** 2026-03-15
**Status:** OPEN

## Problem

S2's URLUtils mixin in `JsElement.cs` (`HyperlinkUrl()` at ~line 262) catches ALL
exceptions and returns null. The `href` setter just does `setAttribute("href", value)`
without parsing. This causes ~2,100 WPT url/a-element* subtest failures.

## Evidence (post-JsUrl-fix measurement, commit 979b7e4a)

All remaining a-element failures are at the element-mixin level, NOT in JsUrl:

| Test | Failures | Root cause |
|------|----------|------------|
| `url/a-element.html?include=file` | 98/138 | `file://example:1/` accepted (should throw); `file:/example.com/` not resolved against base |
| `url/a-element.html?include=javascript` | 4/14 | `javascript://:443` accepted (should throw); empty string accepted |
| `url/a-element.html?include=mailto` | 5/15 | `<#x>` against `mailto:x@x.com` resolves to page URL instead of `mailto:x@x.com#x` |
| `url/a-element.html?exclude=(file\|javascript\|mailto)` | 603/889 | `http:foo.com` against base returns "" instead of resolving; tab/space stripping not applied |
| `url/a-element-origin.html` | 200/409 | origin computation wrong for non-special schemes; `http:foo.com` origin empty |

## Root cause analysis

The WPT a-element tests set `a.href = "..."` and then read `a.href`, `a.protocol`,
`a.host`, etc. The tests expect:

1. **Setter parses and throws** on invalid URLs (e.g. `file://example:1/`,
   `javascript://:443`, empty string without base)
2. **Getter returns the serialized parsed URL**, not the raw attribute value
3. **Relative URLs resolve against the document base URL** at parse time
4. **Tab/newline/space stripping** per WHATWG URL §4.3

S2's current implementation:
- Setter: `setAttribute("href", value)` — no parsing, no validation, no throwing
- Getter (`HyperlinkUrl()`): catches all exceptions, returns null on failure
- No base-URL resolution at the element level

## Requested change

In `JsElement.cs` URLUtils mixin:

1. **href setter**: Parse the value with `JsUrl`-equivalent logic. If parsing fails,
   throw a `TypeError` (JS side). If it succeeds, store the *serialized* result.
2. **href getter**: Return the serialized parsed URL (resolving relative URLs against
   the document base). Do NOT catch-and-return-null — propagate the parse error.
3. **Other URLUtils properties** (protocol, host, hostname, port, pathname, search,
   hash, origin): Derive from the parsed URL, not from string manipulation of the
   raw attribute.

S6's `JsUrl.cs` (commit 979b7e4a) now has correct WHATWG parsing — tab/newline
stripping, non-special authority parsing, opaque path normalization, base resolution.
S2 should delegate to the same parsing logic rather than reimplementing.

## Acceptance criteria

- `url/a-element.html?include=file` drops from 98 failures to <20
- `url/a-element.html?include=javascript` drops from 4 to 0
- `url/a-element.html?include=mailto` drops from 5 to 0
- `url/a-element-origin.html` drops from 200 to <50
- No regressions in S2's existing element tests
