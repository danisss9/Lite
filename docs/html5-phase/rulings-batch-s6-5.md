# S6 Rulings — Batch 5 (post-Integration Window 2)

**Date:** 2026-03-15
**Agent:** S6 (Network, fetch & URL)
**Branch:** `vibe/you-are-s6-network-fetch-url` @ `30cbe01c`
**Base:** main @ `f4c48af1`

---

## 1. JsUrl empty-input against opaque-path base — `engine` (fixed)

**Ruling:** `engine` — genuine bug in S6 custody.

S2 identified that `""` against `about:blank` should fail JsUrl parsing. Root cause:
the constructor only threw for empty input with NO base, but WHATWG URL §4.4 also
requires failure when the base has an opaque path (cannot-be-a-base-URL).

Fix: `HasOpaquePath()` helper detects non-special scheme + path not starting with
`/` or `//`. Empty input against such a base now throws. Empty input against
hierarchical bases (http:, file:, non-spec:/path) resolves correctly (fragment
stripped).

Verified: `JsUrl_EmptyInputAgainstOpaquePathBaseThrows` (3 cases),
`JsUrl_EmptyInputAgainstHierarchicalBaseResolves` (3 cases). 21/21 JsUrl tests pass.

WPT impact blocked on S4's DocumentState.BaseUrl dynamic update — without it,
`<base href="about:blank">` never propagates to `HyperlinkBaseUrl`.

## 2. S6-P5 (href parse-and-throw) — `declined` (spec-incorrect)

**Ruling:** S2 correctly declined. The 2014 REC defines `href` as a reflected
content attribute — setter reflects, getter parses. The setter does NOT parse-and-throw.
S6-P5 closed.

## 3. Fetch Body mixin promises — `engine` (fixed)

**Ruling:** `engine` — the 2014 Fetch snapshot §5.2 requires `text()`/`json()`/
`arrayBuffer()`/`blob()`/`formData()` to return Promises. The previous synchronous
implementation was spec-non-compliant.

Changes:
- `JsResponse.text()`/`json()` → return `JsValue` (Promise)
- Added `arrayBuffer()`, `blob()`, `formData()` to both JsResponse and JsRequest
- `bodyUsed` tracking with rejection on second read
- `clone()` throws on disturbed body
- Existing test `Response_HeadersIsSameObjectAndCloneIsIndependent` updated to
  assert promise return instead of synchronous string

## 4. JsRequest GET/HEAD-with-body rejection — `engine` (fixed)

**Ruling:** `engine` — Fetch §4.3 prohibits bodies on GET/HEAD requests.
`request-head.any.js` expects `new Request(url, {method: 'HEAD', body: 'x'})` to throw.

## 5. JsHeaders null-byte/token validation — `engine` (fixed)

**Ruling:** `engine` — Fetch §5.1 requires header names to match the token production
and values to exclude null bytes, CR, LF. `header-value-null-byte.any.js` expects
rejection.

## 6. FetchResult enrichment — `engine` (landed, consumption pending S3)

**Ruling:** `engine` — FetchResult now carries `responseType`, `responseUrl`,
`redirected`, and full `headers` array. Patch request S6-P6 filed to S3 for the JS
shim to consume these. ~80+ fetch/api subtests blocked on S3's shim update.

## 7. fetch/api failure classification

| Category | Count | Custody | Action |
|----------|-------|---------|--------|
| Python handler 404s | ~120+ | Integrator (S6-P2) | CorsHandlerEmulation middleware registration |
| JS shim missing type/headers | ~80+ | S3 (S6-P6) | Patch request filed |
| SSL/HTTPS cross-origin | ~20+ | Harness | WPT HTTPS server not provisioned |
| HTTP/2 tests | 7 | Harness | H2 not supported |
| `new Response()` body mixin | 30+ | S6 | **Fixed this batch** |
| MediaSource/integrity/getAll | ~15 | post-target | Not in 2014 REC |
| a-element residuals | ~920 | S4+S2 | Blocked on BaseUrl dynamic update |

## 8. Test totals

- Unit: 104/104 passing (11 suites, zero regressions)
- JsUrlParsingTests: 21/21 (was 19, +2 new for opaque-path fix)
- FetchSurfaceTests: 11/11 (1 test updated for promise return)
